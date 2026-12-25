using OpenVCO.Protocol;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Persistence;

public sealed class AccountRepository
{
    public const string Unclaimed = "_unclaimed";

    private readonly IAccountBackend _backend;
    private readonly Dictionary<string, AccountRecord> _accounts;
    private readonly object _gate = new();

    public AccountRepository(IAccountBackend backend)
    {
        _backend = backend;
        _accounts = backend.Load();
        Dictionary<string, AccountRecord> migrated = MigrateLegacyKeys(_accounts, out List<string> report);
        foreach (string line in report) Log.Info("Accounts", line);
        bool changed = migrated.Count != _accounts.Count
            || migrated.Any(pair => !_accounts.TryGetValue(pair.Key, out AccountRecord? old) || !ReferenceEquals(old, pair.Value));
        if (changed)
        {
            try
            {
                backend.Backup("pre-namekeys");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Log.Error("Accounts", $"Backup before the key migration failed, accounts left as they were: {exception.Message}");
                return;
            }
            _accounts = migrated;
            SaveLocked();
        }
        MigrateShipHulls(backend);
    }

    /// <summary>Owned ships onto the current hulls (ShipHullMigration), once, with a backup of the store first.</summary>
    private void MigrateShipHulls(IAccountBackend backend)
    {
        if (!_accounts.Values.SelectMany(account => account.Characters ?? []).Any(character => character.ShipHullsVersion < ShipHullMigration.Current))
            return;
        try
        {
            backend.Backup("pre-shiphulls");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error("Accounts", $"Backup before the ship hull migration failed, ships left on their old hulls: {exception.Message}");
            return;
        }
        int moved = ShipHullMigration.Apply(_accounts.Values);
        Log.Info("Accounts", $"Ship hulls brought up to step {ShipHullMigration.Current} for {moved} characters");
        SaveLocked();
    }

    /// <summary>Clothes and arms the players owned before the crafting prices, marked once as full-price pieces
    /// (OwnedFullPrice), with a backup of the store first. The marks and the step go into one file, written whole or not at
    /// all: a start that breaks off leaves the old store and the next start does it. Needs the item catalogue loaded.</summary>
    public void MarkOwnedFullPrice(Func<string, bool> isBot)
    {
        lock (_gate)
        {
            if (!_accounts.Values.Any(OwnedFullPrice.Due)) return;
            try
            {
                _backend.Backup("pre-fullprice");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Log.Error("Accounts", $"Backup before marking owned clothes and arms failed, left for the next start: {exception.Message}");
                return;
            }
            int marked = OwnedFullPrice.Apply(_accounts, isBot);
            Log.Info("Accounts", $"{marked} clothes and arms owned before the crafting prices keep their full shop price");
            SaveLocked();
        }
    }

    /// <summary>
    /// Re-keys pre-2026-12-06 accounts (hex of the encrypted identity bytes) by account name
    /// (&lt;see cref="AccountIdentity"/&gt;, docs/protocol.md section 4). Keys that decode to the same name are merged when
    /// that is unambiguous: empty records are dropped, and the characters of the others are joined when their names
    /// differ and they fit the character slots. Otherwise the record with the most characters takes the name and the
    /// rest keep their old keys (reported). Keys that do not decode (names of 16+ characters) move at their next login.
    /// </summary>
    public static Dictionary<string, AccountRecord> MigrateLegacyKeys(Dictionary<string, AccountRecord> accounts, out List<string> report)
    {
        report = new List<string>();
        var result = new Dictionary<string, AccountRecord>();
        var groups = new Dictionary<string, List<(string Key, AccountRecord Record)>>();
        int renamed = 0;
        foreach ((string key, AccountRecord record) in accounts)
        {
            if (AccountIdentity.TryNameFromLegacyKey(key, out string name) && name.Length > 0)
            {
                if (!groups.TryGetValue(name, out var list)) groups[name] = list = new List<(string, AccountRecord)>();
                list.Add((key, record));
            }
            else
            {
                result[key] = record;
            }
        }
        foreach ((string name, var members) in groups)
        {
            if (result.TryGetValue(name, out AccountRecord? existing)) members.Insert(0, (name, existing));
            var filled = members.Where(member => member.Record.Characters.Count > 0)
                .OrderByDescending(member => member.Record.Characters.Count).ToList();
            List<CharacterRecord> joined = filled.SelectMany(member => member.Record.Characters).ToList();
            bool distinct = joined.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == joined.Count;
            if (filled.Count <= 1 || (distinct && joined.Count <= ProtocolConstants.CharacterSlots))
            {
                result[name] = filled.Count == 0 ? members[0].Record : filled.Count == 1 ? filled[0].Record : new AccountRecord { Characters = joined };
                if (members.Count > 1)
                    report.Add($"Account '{name}' <- {string.Join(", ", members.Where(m => m.Key != name).Select(m => $"{m.Key} ({m.Record.Characters.Count})"))}: {joined.Count} character(s)");
                else renamed++;
                continue;
            }
            result[name] = filled[0].Record;
            foreach (var member in filled.Skip(1)) result[member.Key] = member.Record;
            report.Add($"Account '{name}' is ambiguous ({joined.Count} characters in {filled.Count} records, {ProtocolConstants.CharacterSlots} slots): "
                + $"kept {string.Join("/", filled[0].Record.Characters.Select(c => c.Name))}; left under old keys: "
                + string.Join(", ", filled.Skip(1).Select(m => $"{m.Key} ({string.Join("/", m.Record.Characters.Select(c => c.Name))})")));
        }
        if (renamed > 0) report.Add($"{renamed} account(s) re-keyed by name");
        return result;
    }

    public int AccountCount
    {
        get { lock (_gate) return _accounts.Count; }
    }

    public List<CharacterRecord> Characters(string account)
    {
        lock (_gate)
        {
            if (!_accounts.TryGetValue(account, out AccountRecord? record))
            {
                string legacy = AccountIdentity.LegacyKey(account);
                if (legacy.Length > 0 && _accounts.Remove(legacy, out AccountRecord? old))
                {
                    record = old;
                    Log.Info("Accounts", $"Account '{account}' <- {legacy} (old key, moved at login)");
                }
                else if (_accounts.Remove(Unclaimed, out AccountRecord? unclaimed)) record = unclaimed;
                else record = new AccountRecord();
                _accounts[account] = record;
                SaveLocked();
            }
            return record.Characters;
        }
    }

    /// <summary>The account's shared storage (the box all its characters open at a banker).</summary>
    public Dictionary<int, ItemStack> SharedStorage(string account)
    {
        Characters(account);
        lock (_gate)
        {
            AccountRecord record = _accounts[account];
            return record.SharedStorage ??= [];
        }
    }

    /// <summary>The key of the account a character belongs to, null when there is none.</summary>
    public string? AccountOf(string character)
    {
        lock (_gate)
            return _accounts.FirstOrDefault(account => account.Value.Characters.Any(c => c.Name.Equals(character, StringComparison.OrdinalIgnoreCase))).Key;
    }

    public CharacterRecord? FindCharacter(string name)
    {
        lock (_gate)
        {
            return _accounts.Values.SelectMany(account => account.Characters)
                .FirstOrDefault(character => character.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Removes the accounts whose key matches (ephemeral population characters); returns how many.</summary>
    public int RemoveAccounts(Func<string, bool> match)
    {
        int removed;
        lock (_gate)
        {
            List<string> keys = _accounts.Keys.Where(match).ToList();
            foreach (string key in keys) _accounts.Remove(key);
            removed = keys.Count;
        }
        if (removed > 0) Save();
        return removed;
    }

    /// <summary>Every character of every account (a snapshot list; the arena ranking reads it).</summary>
    public List<CharacterRecord> AllCharacters()
    {
        lock (_gate) return _accounts.Values.SelectMany(account => account.Characters).ToList();
    }

    /// <summary>
    /// Shortest time between two writes of the account file (zero = every Save writes, the default). A Save inside the
    /// interval marks the store dirty and one delayed write follows, run through <see cref="Synchronize"/> (the world lock),
    /// so a busy server with many characters (the population, docs/bots.md) does not rewrite the whole file on every kill.
    /// </summary>
    public TimeSpan MinSaveInterval { get; set; } = TimeSpan.Zero;

    /// <summary>Runs the delayed write under the lock that guards the records (null: no lock).</summary>
    public Action<Action>? Synchronize { get; set; }

    private long _lastWrite = long.MinValue / 2;
    private bool _pending;

    public void Save()
    {
        int delay;
        lock (_gate)
        {
            long now = GameClock.TickCount64;
            long interval = (long)MinSaveInterval.TotalMilliseconds;
            if (interval <= 0 || now - _lastWrite >= interval)
            {
                _pending = false;
                SaveLocked();
                _lastWrite = now;
                return;
            }
            if (_pending) return;
            _pending = true;
            delay = (int)Math.Max(1, interval - (now - _lastWrite));
        }
        _ = Task.Run(async () =>
        {
            await Task.Delay(delay).ConfigureAwait(false);
            if (Synchronize != null) Synchronize(FlushPending);
            else FlushPending();
        });
    }

    private void FlushPending()
    {
        lock (_gate)
        {
            if (!_pending) return;
            Flush();
        }
    }

    /// <summary>Writes the account file now (shutdown, explicit saves).</summary>
    public void Flush()
    {
        lock (_gate)
        {
            _pending = false;
            SaveLocked();
            _lastWrite = GameClock.TickCount64;
        }
    }

    /// <summary>How often the account file was written: a change made before the number rose is on the disk.</summary>
    public long Writes { get { lock (_gate) return _writes; } }

    private long _writes;

    private void SaveLocked()
    {
        try
        {
            _backend.Save(_accounts);
            _writes++;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error("Accounts", $"Save failed: {exception.Message}");
        }
    }
}
