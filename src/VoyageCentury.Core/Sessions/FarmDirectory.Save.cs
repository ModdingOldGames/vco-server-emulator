using System.Text.Json;
using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>A sown crop in crops.json: what, whose, where, and how long it had grown when the file was written.</summary>
public sealed class SavedCrop
{
    public string Seed { get; set; } = "";
    public string Owner { get; set; } = "";
    /// <summary>The agricultural district (resources.json node id).</summary>
    public string Field { get; set; } = "";
    public int Scene { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public long GrownSeconds { get; set; }
    /// <summary>Seconds of running server it has waited, ripe, for its absent owner.</summary>
    public long WaitedSeconds { get; set; }
}

public sealed class CropStore
{
    /// <summary>When the file was written (unix seconds); the time since then counts as growing time.</summary>
    public long SavedAt { get; set; }
    public List<SavedCrop> Crops { get; set; } = [];
    /// <summary>Crops that withered while their owner was away and that he was not told of yet: owner -> crop article -> count.</summary>
    public Dictionary<string, Dictionary<string, int>> Withered { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// The crops outlive the server (crops.json beside the guilds file; players' report 2026-12-24, FARM-01: they were gone after a
/// restart). The original's servers always ran: "You can harvest your crops in real time twenty minutes later" (17173 guide 14),
/// whether the planter was in the game or not. So a crop ripens by real time, also while the server is off. The rest is ours
/// (owner's decision 2026-12-26): once ripe it waits for its owner. Protection and withering run only while he is in the game
/// (<see cref="WaitForOwners"/>), so he comes back to ripe plants with the full time to harvest them, and nobody else takes them
/// meanwhile. After WorldSettings.AbandonedCropDays of running server without him it goes. Playerbots' crops are not saved (hundreds of bots would fill the file; they sow again) and never wait.
/// The file is written together with the characters (AccountRepository.Join): a crash costs neither a seed nor gives a harvest twice.
/// </summary>
public sealed partial class FarmDirectory
{
    /// <summary>Changes nobody else saves (a plant withered) are written after this time at the latest.</summary>
    public const int SaveSeconds = 5;
    /// <summary>The clock of ripe plants whose owner is in the game is written this often: a crash gives them a minute more at most.</summary>
    public const int ClockSaveSeconds = 60;
    /// <summary>How long ripe plants have waited for absent owners is written this often.</summary>
    public const int WaitSaveSeconds = 3600;

    private readonly string _path;
    private readonly Dictionary<string, Dictionary<string, int>> _withered = new(StringComparer.OrdinalIgnoreCase);
    private readonly Persistence.AccountRepository.Companion _file;
    private long _savedAt;
    private long _lastTick;

    private void Load()
    {
        CropStore store;
        try
        {
            if (Persistence.AtomicFile.Read(_path) is not { } saved) return;
            store = JsonSerializer.Deserialize<CropStore>(saved, EmulatorSettings.Json) ?? new CropStore();
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Error("Farm", $"Load failed: {exception.Message}");
            // the next save must not write over a file that could not be read
            try { File.Copy(_path, _path + ".unreadable", overwrite: true); }
            catch (Exception copy) when (copy is IOException or UnauthorizedAccessException) { Log.Error("Farm", copy.Message); }
            return;
        }
        foreach ((string owner, Dictionary<string, int> crops) in store.Withered) _withered[owner] = new(crops);
        // a system clock set back must not make the crops younger
        long away = Math.Max(0, GameClock.UnixSeconds - store.SavedAt), now = Now;
        IReadOnlyList<ResourceNode> fields = GameplayData.For(_context.Settings).Nodes.Where(node => node.Skill == ClientSession.PlantingSkill).ToList();
        int withered = 0;
        foreach (SavedCrop saved in store.Crops)
        {
            if (Crops070.BySeed(saved.Seed) is not { } kind)
            {
                Log.Warn("Farm", $"{saved.Owner}'s crop of the unknown seed {saved.Seed} is left out");
                continue;
            }
            ResourceNode? field = fields.FirstOrDefault(node => node.Id == saved.Field)
                ?? fields.Where(node => node.Scene == saved.Scene).MinBy(node => (node.X - saved.X) * (node.X - saved.X) + (node.Z - saved.Z) * (node.Z - saved.Z));
            // it ripens while the server is off, and then waits for its owner
            long grown = Math.Max(saved.GrownSeconds, Math.Min(GrowSeconds, saved.GrownSeconds + away));
            if (field == null || grown >= GrowSeconds + ProtectSeconds + WitherSeconds || _crops.Count >= CropIdCount)
            {
                NoteWithered(saved.Owner, kind.Crop);
                withered++;
                continue;
            }
            var crop = new PlantedCrop
            {
                Id = FirstCropId + _next++, Kind = kind, Field = field, Scene = saved.Scene, X = saved.X, Y = saved.Y, Z = saved.Z,
                Owner = saved.Owner, Saved = true, SownAt = now - grown * 1000L, Waited = saved.WaitedSeconds * 1000L,
            };
            crop.Shown = Stage(crop, now);
            _crops[crop.Id] = crop;
        }
        if (withered > 0) _file.Touch();
        if (store.Crops.Count > 0) Log.Info("Farm", $"{_crops.Count} crop(s) grew on for {away} s, {withered} lost");
    }

    private void NoteWithered(string owner, string crop)
    {
        if (!_withered.TryGetValue(owner, out Dictionary<string, int>? crops)) _withered[owner] = crops = [];
        crops[crop] = crops.GetValueOrDefault(crop) + 1;
        _file.Touch();
    }

    /// <summary>Owners in the world with withered plants they were not told of yet, and since when (under _gate).</summary>
    private readonly Dictionary<string, long> _witheredSince = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A field sown plant by plant withers plant by plant: the owner hears of it once, when none of his plants follows
    /// within this time, at the latest after WitheredMostSeconds (Soldier96 2026-12-26: one line per plant).</summary>
    private const int WitheredLullSeconds = 20, WitheredMostSeconds = 120;

    /// <summary>One line per kind of crop, with the number, to the owners who are here.</summary>
    private void TellWitheredHere(List<PlantedCrop> before, long now)
    {
        var told = new List<(ClientSession Owner, Dictionary<string, int> Crops)>();
        lock (_gate)
            foreach ((string name, long since) in _witheredSince.ToList())
            {
                bool more = now - since < WitheredMostSeconds * 1000L && before.Any(crop => crop.Owner.Equals(name, StringComparison.OrdinalIgnoreCase)
                    && _crops.ContainsKey(crop.Id) && crop.SownAt + (GrowSeconds + ProtectSeconds + WitherSeconds) * 1000L <= now + WitheredLullSeconds * 1000L);
                ClientSession? owner = _context.World.FindPlayer(name);
                if (owner != null && more) continue;
                _witheredSince.Remove(name);
                // gone meanwhile: the note stays for his return
                if (owner != null && _withered.Remove(name, out Dictionary<string, int>? crops)) told.Add((owner, crops));
            }
        foreach ((ClientSession owner, Dictionary<string, int> crops) in told)
        {
            Touch();
            foreach ((string crop, int count) in crops)
            {
                string kind = _context.Data.Strings.GetValueOrDefault(crop, crop);
                owner.SystemMessage(count == 1 ? $"Your {kind} withered: nobody harvested it."
                    : $"{count} of your plants withered, nobody harvested them in time: {kind}.", SystemMessageKind.Prompt);
            }
        }
    }

    /// <summary>What withered while this player was away, once.</summary>
    public void TellWithered(ClientSession session)
    {
        Dictionary<string, int>? crops;
        lock (_gate)
        {
            if (!_withered.Remove(session.Name, out crops)) return;
            _file.Touch();
        }
        foreach ((string crop, int count) in crops)
            session.SystemMessage($"While you were away {count} of your plants withered, nobody harvested them in time: {_context.Data.Strings.GetValueOrDefault(crop, crop)}.", SystemMessageKind.Prompt);
    }

    /// <summary>Writes the players' crops now (the server stops, tests), with the characters.</summary>
    public void Flush()
    {
        Touch();
        _context.Accounts.Flush();
    }

    /// <summary>The crops go to the disk with the next write of the characters.</summary>
    public void Touch()
    {
        lock (_gate)
            if (_file.Due || _crops.Values.Any(crop => crop.Saved)) _file.Touch();
    }

    private string Text()
    {
        lock (_gate)
        {
            _savedAt = Now;
            var store = new CropStore { SavedAt = GameClock.UnixSeconds, Withered = _withered };
            foreach (PlantedCrop crop in _crops.Values)
                if (crop.Saved)
                    store.Crops.Add(new SavedCrop
                    {
                        Seed = crop.Kind.Seed, Owner = crop.Owner, Field = crop.Field.Id, Scene = crop.Scene, X = crop.X, Y = crop.Y, Z = crop.Z,
                        GrownSeconds = Math.Max(0, (_savedAt - crop.SownAt) / 1000), WaitedSeconds = crop.Waited / 1000,
                    });
            return JsonSerializer.Serialize(store, EmulatorSettings.Json);
        }
    }
}
