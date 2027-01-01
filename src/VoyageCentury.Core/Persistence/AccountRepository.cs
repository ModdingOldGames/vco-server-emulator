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
        if (_accounts.Values.Any(account => account.SaveVersion > AccountRecord.CurrentSave)) throw new NewerSaveException();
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
        MarkSaves(backend);
    }

    /// <summary>The records carry the number of this program from now on (AccountRecord.SaveVersion). Programs from before the number
    /// do not look at it, so a copy of the store is kept for whoever goes back to one.</summary>
    private void MarkSaves(IAccountBackend backend)
    {
        List<AccountRecord> older = _accounts.Values.Where(account => account.SaveVersion < AccountRecord.CurrentSave).ToList();
        if (older.Count == 0) return;
        try
        {
            // one copy for each step: a world that came from 0.3.2 has its first one already, and 0.4.0 needs one of its own
            backend.BackupOnce(older.Any(account => account.SaveVersion == 0) ? "pre-shipgear" : "pre-save" + AccountRecord.CurrentSave);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error("Accounts", $"Backup before the new save number failed, the next start tries again: {exception.Message}");
            return;
        }
        foreach (AccountRecord account in older) account.SaveVersion = AccountRecord.CurrentSave;
        SaveLocked();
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

    /// <summary>Made pieces without a bonus get the point every made piece has now, once (OwnedMadePieces), with a backup of the store
    /// first and written whole or not at all, as below. Has to run before MarkOwnedFullPrice. Needs the item catalogue loaded.</summary>
    public void ImproveMadePieces(Func<string, bool> isBot, Data.RecipeBook book, int least)
    {
        lock (_gate)
        {
            if (!_accounts.Values.Any(OwnedMadePieces.Due)) return;
            try
            {
                _backend.Backup("pre-finework");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Log.Error("Accounts", $"Backup before the point for made pieces failed, left for the next start: {exception.Message}");
                return;
            }
            int improved = OwnedMadePieces.Apply(_accounts, isBot, book, least);
            Log.Info("Accounts", $"{improved} made weapons, outfits and hats without a bonus got +{least}");
            SaveLocked();
        }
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

    /// <summary>The drawings and recipes that teach nothing, bought back once (DrawingRefund), and the recipes of the drawings that
    /// teach something again, kept by whoever could make them (ConnectedDrawings), with a backup of the store first and written
    /// whole or not at all, as above.</summary>
    public void SettleDrawings(Func<string, bool> isBot, int silverCap, Func<CharacterRecord, string, int>? skillLevel = null, Data.RecipeBook? book = null)
    {
        lock (_gate)
        {
            if (!_accounts.Values.Any(DrawingRefund.Due)) return;
            try
            {
                _backend.Backup("pre-drawingrefund");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Log.Error("Accounts", $"Backup before the step for drawings failed, left for the next start: {exception.Message}");
                return;
            }
            int kept = 0;
            int taken = DrawingRefund.Apply(_accounts, isBot, silverCap, character => { if (skillLevel != null && book != null) kept += ConnectedDrawings.Keep(character, skillLevel, book); });
            Log.Info("Accounts", $"{taken} drawings and recipes without a use bought back at their full shop price; {kept} drawings given to those who could already make their articles");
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
                Save();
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
    /// Shortest time between two writes of the account file (zero = no waiting, the default). A Save inside the interval marks
    /// the store dirty and one delayed write follows, so a busy server with many characters (the population, docs/bots.md)
    /// does not rewrite the whole file on every kill.
    /// </summary>
    public TimeSpan MinSaveInterval { get; set; } = TimeSpan.Zero;

    /// <summary>
    /// Runs a write under the lock that guards the records. With it every Save is written by another thread as soon as the
    /// lock is free, so never in the middle of what the caller is doing: a file cannot show an article that has left the bag
    /// and is not in the auction house yet. Null (tools and tests without a running world): Save writes at once.
    /// </summary>
    public Action<Action>? Synchronize { get; set; }

    /// <summary>Another save file of the same moment as the characters: it is always written together with them.</summary>
    public sealed class Companion
    {
        private readonly AccountRepository _owner;

        internal Companion(AccountRepository owner, string path, Func<string> text)
        {
            _owner = owner;
            Path = path;
            Text = text;
        }

        internal string Path { get; }
        internal Func<string> Text { get; }
        private volatile bool _due;
        /// <summary>Changed since the last write.</summary>
        public bool Due { get => _due; internal set => _due = value; }

        /// <summary>Something changed: it goes to the disk with the next write of the characters. Takes no lock.</summary>
        public void Touch() => _due = true;

        /// <summary>Something changed: write it soon, together with the characters.</summary>
        public void Save()
        {
            Touch();
            _owner.Save();
        }
    }

    private readonly List<Companion> _companions = [];

    /// <summary>Joins a save file to the characters' (auction house, guilds, colonies). Joining the same path again replaces it.</summary>
    public Companion Join(string path, Func<string> text)
    {
        lock (_gate)
        {
            var joined = new Companion(this, path, text);
            int old = _companions.FindIndex(c => c.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
            if (old < 0) _companions.Add(joined);
            else
            {
                joined.Due = _companions[old].Due;
                _companions[old] = joined;
            }
            return joined;
        }
    }

    /// <summary>After a failed write the next try follows so soon.</summary>
    private const int RetryMilliseconds = 1000;
    private const int FailureLogMilliseconds = 60_000;

    private long _lastWrite = long.MinValue / 2;
    private bool _pending, _scheduled;
    private int _failures;
    private long _failureTold;
    private long _failingSince = -1;

    /// <summary>Real milliseconds (Environment.TickCount64) at the first of the failed writes since the last good one; null while
    /// saving works. The players are warned when it lasts (SaveWarning).</summary>
    public long? FailingSince { get { lock (_gate) return _failingSince < 0 ? null : _failingSince; } }

    /// <summary>Tests: every write throws this until it is null again (a full disk).</summary>
    public Exception? FailWritesForTest { get; set; }

    public void Save()
    {
        Snapshot? now = null;
        // called from inside this store (a new account): the disk is written by another thread, never under our own gate
        bool nested = Monitor.IsEntered(_gate);
        lock (_gate)
        {
            _pending = true;
            if (_scheduled) return;
            long wait = Math.Max(0, (long)MinSaveInterval.TotalMilliseconds - (GameClock.TickCount64 - _lastWrite));
            if (Synchronize == null && wait == 0 && !(nested && _backend is ITextAccountBackend))
            {
                if (_backend is ITextAccountBackend) now = CaptureLocked();
                else WriteLocked();
            }
            else Schedule((int)wait);
        }
        if (now != null) Write(now);
    }

    private void Schedule(int milliseconds)
    {
        if (_scheduled) return;
        _scheduled = true;
        _ = Task.Run(async () =>
        {
            if (milliseconds > 0) await Task.Delay(milliseconds).ConfigureAwait(false);
            if (_backend is ITextAccountBackend)
            {
                // the copy is made under the world lock, the disk is written after it is free again
                Snapshot? snapshot = null;
                if (Synchronize is { } synchronize) synchronize(() => snapshot = CapturePending());
                else snapshot = CapturePending();
                if (snapshot != null) Write(snapshot);
            }
            else if (Synchronize is { } locked) locked(FlushPending);
            else FlushPending();
        });
    }

    private void FlushPending()
    {
        lock (_gate)
        {
            _scheduled = false;
            if (_pending) WriteLocked();
        }
    }

    private Snapshot? CapturePending()
    {
        lock (_gate)
        {
            _scheduled = false;
            return _pending ? CaptureLocked() : null;
        }
    }

    /// <summary>Writes the account file now (explicit saves) and waits until it is on the disk; false when it failed and will be
    /// tried again.</summary>
    public bool Flush()
    {
        if (_backend is ITextAccountBackend) return Write(Capture());
        lock (_gate) return WriteLocked();
    }

    /// <summary>The last write of a server that stops: tried several times, for there is no later one.</summary>
    public bool FlushLast()
    {
        for (int attempt = 1; ; attempt++)
        {
            if (Flush()) return true;
            if (attempt == 10) return false;
            Thread.Sleep(300);
        }
    }

    /// <summary>
    /// The characters and the files that belong to them as one complete text of this moment, made by the caller under the lock
    /// that guards the records (world lock): an article that left one bag and is in the other, silver paid and received, are
    /// both in it or both not. <see cref="Write"/> puts it on the disk later, without that lock. Backends without texts
    /// (tests) get a snapshot that writes them under the caller's lock.
    /// </summary>
    public Snapshot Capture()
    {
        lock (_gate) return CaptureLocked();
    }

    private Snapshot CaptureLocked()
    {
        _pending = false;
        List<Companion> due = _companions.Where(companion => companion.Due).ToList();
        // before the texts are made: what changes from here on is due again
        foreach (Companion companion in due) companion.Due = false;
        long number = ++_captured;
        if (_backend is not ITextAccountBackend text) return new Snapshot(number, null, [], due);
        return new Snapshot(number, text.Text(_accounts), due.Select(companion => (companion.Path, companion.Text())).ToList(), due);
    }

    /// <summary>Puts a snapshot on the disk. A snapshot older than one already written is not written (its content is in the
    /// newer one): the files never go back in time. False when the write failed; then everything in it is due again and the
    /// next try follows by itself.</summary>
    public bool Write(Snapshot snapshot)
    {
        if (snapshot.Accounts == null)
        {
            lock (_gate)
            {
                foreach (Companion companion in snapshot.Due) companion.Due = true;
                return WriteLocked();
            }
        }
        lock (_writeGate)
        {
            if (snapshot.Number <= _written)
            {
                // a newer moment is on the disk already; the files this one carried may not be in it (they were not due then):
                // they are due again and go with the next write, as texts of that moment, never these older ones
                if (snapshot.Due.Count > 0)
                    lock (_gate)
                    {
                        foreach (Companion companion in snapshot.Due) companion.Due = true;
                        _pending = true;
                        Schedule(0);
                    }
                return true;
            }
            try
            {
                if (FailWritesForTest is { } fail) throw fail;
                ((ITextAccountBackend)_backend).Write(snapshot.Accounts, snapshot.Others);
            }
            catch (Exception exception)
            {
                lock (_gate)
                {
                    foreach (Companion companion in snapshot.Due) companion.Due = true;
                    _pending = true;
                    Failed(exception);
                    Schedule(RetryMilliseconds);
                }
                return false;
            }
            _written = snapshot.Number;
            lock (_gate)
            {
                _writes++;
                _lastWrite = GameClock.TickCount64;
                if (_failures > 0) Log.Info("Accounts", $"Saved again after {_failures} failed tries");
                _failures = 0;
                _failingSince = -1;
            }
            return true;
        }
    }

    /// <summary>The characters and their companion files of one moment (<see cref="Capture"/>).</summary>
    public sealed class Snapshot
    {
        internal Snapshot(long number, string? accounts, List<(string Path, string Text)> others, List<Companion> due)
            => (Number, Accounts, Others, Due) = (number, accounts, others, due);

        internal long Number { get; }
        internal string? Accounts { get; }
        internal List<(string Path, string Text)> Others { get; }
        internal List<Companion> Due { get; }
    }

    private readonly object _writeGate = new();
    private long _captured, _written;

    private bool WriteLocked()
    {
        _pending = true;
        bool saved = SaveLocked();
        _lastWrite = GameClock.TickCount64;
        _pending = !saved;
        if (!saved) Schedule(RetryMilliseconds);
        return saved;
    }

    /// <summary>How often the account file was written: a change made before <see cref="Captures"/> rose past the number read
    /// at the change is on the disk once Writes is greater than that number.</summary>
    public long Writes { get { lock (_gate) return _backend is ITextAccountBackend ? Interlocked.Read(ref _written) : _writes; } }

    /// <summary>The number to remember at a change: the change is on the disk when <see cref="Writes"/> is greater.</summary>
    public long Captures { get { lock (_gate) return _backend is ITextAccountBackend ? _captured : _writes; } }

    private long _writes;

    private bool SaveLocked()
    {
        List<Companion> due = _companions.Where(companion => companion.Due).ToList();
        try
        {
            // before the texts are made: what changes from here on is due again
            foreach (Companion companion in due) companion.Due = false;
            if (FailWritesForTest is { } fail) throw fail;
            _backend.Save(_accounts, due.Select(companion => (companion.Path, companion.Text())).ToList());
            _writes++;
            if (_failures > 0) Log.Info("Accounts", $"Saved again after {_failures} failed tries");
            _failures = 0;
            _failingSince = -1;
            return true;
        }
        // whatever went wrong, the save stays due
        catch (Exception exception)
        {
            foreach (Companion companion in due) companion.Due = true;
            Failed(exception);
            return false;
        }
    }

    private void Failed(Exception exception)
    {
        long now = Environment.TickCount64;
        if (_failures == 0) _failingSince = now;
        if (_failures++ == 0 || now - _failureTold >= FailureLogMilliseconds)
        {
            _failureTold = now;
            Log.Error("Accounts", $"Save failed, it is tried again every second: {exception.Message}");
        }
    }
}
