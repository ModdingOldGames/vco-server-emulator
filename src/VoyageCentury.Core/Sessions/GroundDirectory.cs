using System.Runtime.CompilerServices;
using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>An article a captain put down.</summary>
public sealed class GroundItem
{
    /// <summary>Its number for good (random, never used twice): the characters' records name it.</summary>
    public long Number { get; set; }
    /// <summary>The copy itself: wear, crafted bonus, a whistle's pet, what a treasure map shows.</summary>
    public ItemStack Stack { get; set; } = new();
    public int Scene { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    /// <summary>Tenths of a degree.</summary>
    public int Heading { get; set; }
    public int Model { get; set; }
    public string Dropper { get; set; } = "";
    /// <summary>Seconds it has been lying there; counts only while the server runs.</summary>
    public int Age { get; set; }
    /// <summary>Taken by this captain, whose record may not be on the disk yet ("" = still lying there).</summary>
    public string TakenBy { get; set; } = "";

    /// <summary>Object id in the scene while the server runs.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public int Id { get; internal set; }
    internal long TakenAtWrite;
}

/// <summary>
/// The articles lying on the ground of the shared world, one owner at a time (docs/ground-items.md) [design]. Everything here runs
/// under the world lock, so of two captains who click at once the first gets it.
/// Saved in ground-items.json beside the account file. No crash may double or lose an article, though the account file is written
/// later than this one: an article is put into this file before it leaves the bag, its number goes into the dropper's record
/// together with the shorter bag, and a taken article stays in this file until the taker's record is on the disk. Loading
/// compares the two sides (&lt;see cref="Settle"/&gt;).
/// </summary>
public sealed class GroundDirectory
{
    /// <summary>Object ids 860000-869999 (bounty targets 870000 up).</summary>
    public const int FirstId = 860_000, IdCount = 10_000;

    private static readonly ConditionalWeakTable<ServerContext, GroundDirectory> Directories = new();
    private readonly ServerContext _context;
    private readonly string _path;
    private readonly Dictionary<int, GroundItem> _lying = [];
    private readonly List<GroundItem> _taken = [];
    private int _next, _sinceSave;
    private bool _failed;

    private GroundDirectory(ServerContext context)
    {
        _context = context;
        _path = Path.Combine(Path.GetDirectoryName(context.Settings.Resolve(context.Settings.GuildsFile)) ?? ".", "ground-items.json");
        List<GroundItem> saved = [];
        try
        {
            if (AtomicFile.Read(_path) is { } text) saved = JsonSerializer.Deserialize<List<GroundItem>>(text, EmulatorSettings.Json) ?? [];
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Error("Ground", $"Load failed: {exception.Message}");
            Persistence.AtomicFile.Keep(_path);
            return;
        }
        List<GroundItem> kept = Settle(saved, context.Accounts.FindCharacter);
        foreach (GroundItem item in kept) Lay(item);
        var numbers = kept.Select(item => item.Number).ToHashSet();
        foreach (CharacterRecord record in context.Accounts.AllCharacters())
        {
            record.GroundTaken.Clear();
            record.GroundDropped.RemoveAll(number => !numbers.Contains(number));
        }
        if (saved.Count > 0) Log.Info("Ground", $"{kept.Count} of {saved.Count} saved articles lie on the ground");
        if (saved.Count != kept.Count) Save();
    }

    public static GroundDirectory Of(ServerContext context) => Directories.GetValue(context, key => new GroundDirectory(key));

    public GroundItemRules Rules => GroundItemRules.For(_context.Settings);

    /// <summary>
    /// What really lies on the ground after a restart. Taken, and the taker's record has it: his. Otherwise he never got it. Not in
    /// the dropper's record: his bag was saved with the article still in it.
    /// </summary>
    public static List<GroundItem> Settle(List<GroundItem> saved, Func<string, CharacterRecord?> find)
    {
        var kept = new List<GroundItem>();
        foreach (GroundItem item in saved)
        {
            if (item.TakenBy.Length > 0 && find(item.TakenBy)?.GroundTaken.Contains(item.Number) == true) continue;
            item.TakenBy = "";
            if (find(item.Dropper)?.GroundDropped.Contains(item.Number) == true) kept.Add(item);
        }
        return kept;
    }

    public static bool IsGroundId(int id) => id >= FirstId && id < FirstId + IdCount;

    public GroundItem? Find(int id) => _lying.GetValueOrDefault(id);

    public List<GroundItem> InScene(int scene) => _lying.Values.Where(item => item.Scene == scene).ToList();

    public int CountOf(string dropper) => _lying.Values.Count(item => item.Dropper == dropper);

    /// <summary>Seconds this captain still has to wait before he may take it (0: he may).</summary>
    public int WaitFor(GroundItem item, string captain) => item.Dropper == captain ? 0 : Math.Max(0, Rules.OwnerSeconds - item.Age);

    private bool Lay(GroundItem item)
    {
        for (int i = 0; i < IdCount; i++)
        {
            int id = FirstId + _next++ % IdCount;
            if (_lying.TryAdd(id, item))
            {
                item.Id = id;
                return true;
            }
        }
        return false;
    }

    /// <summary>Lays the article down and saves the ground; false when there is no room. The caller then takes it out of the bag.</summary>
    public bool Put(GroundItem item, CharacterRecord dropper)
    {
        if (!Lay(item)) return false;
        if (!Save())
        {
            _lying.Remove(item.Id);
            return false;
        }
        dropper.GroundDropped.Add(item.Number);
        foreach (ClientSession session in Watching(item.Scene)) ShowTo(item, session);
        return true;
    }

    /// <summary>The article is in the taker's bag now.</summary>
    public void Take(GroundItem item, CharacterRecord taker)
    {
        if (!_lying.Remove(item.Id)) return;
        item.TakenBy = taker.Name;
        item.TakenAtWrite = _context.Accounts.Writes;
        taker.GroundTaken.Add(item.Number);
        _taken.Add(item);
        Save();
        Hide(item);
    }

    private IEnumerable<ClientSession> Watching(int scene) => _context.World.InScene(scene).Where(session => session.Copy == 0 && !session.AtSea);

    private void Hide(GroundItem item)
    {
        byte[] gone = ScenePackets.RemoveObject(item.Id);
        foreach (ClientSession session in Watching(item.Scene)) session.Send(gone, "(article gone from the ground)");
    }

    private PropertyBag Properties(GroundItem item)
    {
        var bag = new PropertyBag
        {
            ["Name"] = _context.Data.NameOf(item.Stack.Name),
            ["Model"] = item.Model,
            ["SelectState"] = ClientSession.PickUpSelectState,
            ["ActionSet"] = 0,
            ["CollideRadius"] = 0.4f,
            ["Amount"] = item.Stack.Amount,
            // whose it still is; "" once anyone may take it
            ["StallPlayerName"] = item.Age < Rules.OwnerSeconds ? item.Dropper : "",
        };
        if (ItemCatalog.Text(item.Stack.Name, "GoodsType") == "Hat") bag["CapColor"] = ItemCatalog.Number(item.Stack.Name, "WearColor");
        return bag;
    }

    public void ShowTo(GroundItem item, ClientSession session)
    {
        const string note = "(article on the ground)";
        session.Send(ScenePackets.CreateObject(item.Id, ObjectKind.Goods, item.Model), note);
        session.Send(ScenePackets.ObjectProperties(item.Id, Properties(item)), note);
        session.Send(ScenePackets.PlaceObject(item.Id, item.X, item.Y, item.Z, orient: item.Heading), note);
        session.Send(ScenePackets.ShowObject(item.Id), note);
    }

    /// <summary>Once a second (World.Tick).</summary>
    public void Tick()
    {
        bool changed = SettleTaken();
        if (_lying.Count == 0)
        {
            if (changed || _failed) Save();
            return;
        }
        GroundItemRules rules = Rules;
        foreach (GroundItem item in _lying.Values.ToList())
        {
            item.Age++;
            if (item.Age == rules.OwnerSeconds)
            {
                byte[] free = ScenePackets.ObjectProperties(item.Id, new PropertyBag { ["StallPlayerName"] = "" });
                foreach (ClientSession session in Watching(item.Scene)) session.Send(free, "(anyone may take it)");
            }
            if (item.Age == rules.LifeSeconds - rules.WarnSeconds)
                _context.World.FindPlayer(item.Dropper)?.SystemMessage($"Your {_context.Data.NameOf(item.Stack.Name)} still lies on the ground. It will be gone soon.", SystemMessageKind.Prompt);
            if (item.Age < rules.LifeSeconds) continue;
            _lying.Remove(item.Id);
            Forget(item);
            Hide(item);
            changed = true;
            Log.Info("Ground", $"{item.Dropper}'s {item.Stack.Amount} x {item.Stack.Name} is gone from {item.Scene}");
        }
        // now and then for the age alone: a crash gives an article a minute more at the most
        if (changed || _failed || ++_sinceSave >= 60) Save();
    }

    /// <summary>The server stops: the ground goes to the disk once more.</summary>
    public void Flush()
    {
        if (_lying.Count + _taken.Count > 0 || _failed) Save();
    }

    /// <summary>GM and tests: everything lying about gets older by so many seconds.</summary>
    public void Advance(int seconds)
    {
        for (int i = 0; i < seconds; i++) Tick();
    }

    /// <summary>Drops the taken articles whose takers are on the disk.</summary>
    private bool SettleTaken()
    {
        long writes = _context.Accounts.Writes;
        return _taken.RemoveAll(item =>
        {
            if (writes <= item.TakenAtWrite) return false;
            Forget(item);
            return true;
        }) > 0;
    }

    /// <summary>The numbers go out of the records; they may stay on the disk a while, for nothing asks for them any more.</summary>
    private void Forget(GroundItem item)
    {
        _context.Accounts.FindCharacter(item.Dropper)?.GroundDropped.Remove(item.Number);
        if (item.TakenBy.Length > 0) _context.Accounts.FindCharacter(item.TakenBy)?.GroundTaken.Remove(item.Number);
    }

    private bool Save()
    {
        _sinceSave = 0;
        try
        {
            AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(_lying.Values.Concat(_taken).ToList(), EmulatorSettings.Json));
            _failed = false;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error("Ground", $"Save failed: {exception.Message}");
            _failed = true;
            return false;
        }
    }
}
