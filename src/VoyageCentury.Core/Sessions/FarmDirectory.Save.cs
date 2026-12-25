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
/// whether the planter was in the game or not. So the time the server was off counts too: a crop goes on to ripen, loses its
/// protection and withers as if it had run. What withered while the owner was away he is told when he comes back. Playerbots'
/// crops are not saved (hundreds of bots would fill the file; they sow again).
/// </summary>
public sealed partial class FarmDirectory
{
    /// <summary>Changes are written at most this often (and when the server stops), so a crash costs a few seconds at most.</summary>
    public const int SaveSeconds = 5;

    private readonly string _path;
    private readonly Dictionary<string, Dictionary<string, int>> _withered = new(StringComparer.OrdinalIgnoreCase);
    private bool _dirty;
    private long _savedAt;

    private void Load()
    {
        CropStore store;
        try
        {
            if (!File.Exists(_path)) return;
            store = JsonSerializer.Deserialize<CropStore>(File.ReadAllText(_path), EmulatorSettings.Json) ?? new CropStore();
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
            long grown = saved.GrownSeconds + away;
            if (field == null || grown >= GrowSeconds + ProtectSeconds + WitherSeconds || _crops.Count >= CropIdCount)
            {
                NoteWithered(saved.Owner, kind.Crop);
                withered++;
                continue;
            }
            var crop = new PlantedCrop
            {
                Id = FirstCropId + _next++, Kind = kind, Field = field, Scene = saved.Scene, X = saved.X, Y = saved.Y, Z = saved.Z,
                Owner = saved.Owner, Saved = true, SownAt = now - grown * 1000L,
            };
            crop.Shown = Stage(crop, now);
            _crops[crop.Id] = crop;
        }
        _dirty = withered > 0;
        if (store.Crops.Count > 0) Log.Info("Farm", $"{_crops.Count} crop(s) grew on for {away} s, {withered} withered");
    }

    private void NoteWithered(string owner, string crop)
    {
        if (!_withered.TryGetValue(owner, out Dictionary<string, int>? crops)) _withered[owner] = crops = [];
        crops[crop] = crops.GetValueOrDefault(crop) + 1;
        _dirty = true;
    }

    /// <summary>What withered while this player was away, once.</summary>
    public void TellWithered(ClientSession session)
    {
        Dictionary<string, int>? crops;
        lock (_gate)
        {
            if (!_withered.Remove(session.Name, out crops)) return;
            _dirty = true;
        }
        foreach ((string crop, int count) in crops)
            session.SystemMessage($"While you were away {count} of your plants withered, nobody harvested them in time: {_context.Data.Strings.GetValueOrDefault(crop, crop)}.", SystemMessageKind.Prompt);
    }

    /// <summary>Writes the players' crops when something changed since the last time.</summary>
    public void Flush()
    {
        string json;
        lock (_gate)
        {
            if (!_dirty) return;
            _dirty = false;
            _savedAt = Now;
            var store = new CropStore { SavedAt = GameClock.UnixSeconds, Withered = _withered };
            foreach (PlantedCrop crop in _crops.Values)
                if (crop.Saved)
                    store.Crops.Add(new SavedCrop
                    {
                        Seed = crop.Kind.Seed, Owner = crop.Owner, Field = crop.Field.Id, Scene = crop.Scene, X = crop.X, Y = crop.Y, Z = crop.Z,
                        GrownSeconds = Math.Max(0, (_savedAt - crop.SownAt) / 1000),
                    });
            json = JsonSerializer.Serialize(store, EmulatorSettings.Json);
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path + ".tmp", json);
            File.Move(_path + ".tmp", _path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error("Farm", $"Save failed: {exception.Message}");
            lock (_gate) _dirty = true;
        }
    }
}
