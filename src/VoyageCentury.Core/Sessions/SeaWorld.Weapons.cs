using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// A sea battle accident ("abnormality") on a ship: the special ammunition's states (client buffs BF2051 Chaos, BF2052
/// Ignite, BF2053 Leak, BF2054 Damage Square Sail, BF2055 Damage Rudder, BF2056 Smoke), a fire thrower's burn and a smoke
/// thrower's cloud. Per-second amounts are the buff texts' numbers x stacks, scaled to the ship (hull / 5000, at least 5 %)
/// [server: the texts give numbers for big player ships, a level-1 pirate has 380 hull].
/// </summary>
public sealed class SeaAccident
{
    public const string Chaos = "BF2051";
    public const string Ignite = "BF2052";
    public const string Leak = "BF2053";
    public const string SquareSail = "BF2054";
    public const string Rudder = "BF2055";
    public const string Smoke = "BF2056";
    /// <summary>A fire thrower's burn (Amount = hull a second).</summary>
    public const string Fire = "Fire";
    /// <summary>A smoke thrower's cloud (Amount = hit rating taken off).</summary>
    public const string SmokeCloud = "SmokeCloud";
    /// <summary>A Mechanical Hook's catch (Amount = speed percent taken off).</summary>
    public const string Hooked = "Hooked";

    /// <summary>Most stacks of one accident on a ship [server].</summary>
    public const int MaxStacks = 5;

    /// <summary>Seconds an ammunition accident lasts (the client buffs carry no duration) [server].</summary>
    public const int Seconds = 10;

    public string Key { get; init; } = "";
    public int Stacks { get; set; } = 1;
    public long Until { get; set; }
    public int Amount { get; set; }
    public ClientSession? By { get; set; }

    /// <summary>Hull, sail and sailors a second of one stack of an ammunition accident (buff texts) [client text].</summary>
    public static (int Hull, int Sail, int Sailors) PerSecond(string key) => key switch
    {
        Chaos => (0, 0, 3),     // "Kills 1 sailor and wounds another 2 sailors per second"
        Ignite => (50, 50, 2),  // "hull and Sail durability by 50 and also kills 1 sailor and wounds 1 more"
        Leak => (100, 0, 0),    // "Decreases hull durability by 100 per second"
        _ => (0, 0, 0),
    };

    /// <summary>The ship size scale of the per-second numbers [server].</summary>
    public static float Scale(int hullMax) => Math.Clamp(hullMax / 5000f, 0.05f, 1f);
}

/// <summary>A mine floating in a sea scene (laid by a player from his bag, or by a fleeing raider) [server rules, docs/sea-combat.md].</summary>
public sealed class SeaMine
{
    public int Id { get; init; }
    public int Scene { get; init; }
    /// <summary>Copy of the scene (sea battlefields); 0 = the scene itself.</summary>
    public int Copy { get; init; }
    public float X { get; set; }
    public float Z { get; set; }
    /// <summary>Blast radius: every hostile ship this close takes the damage when it goes off.</summary>
    public float Radius { get; init; }
    /// <summary>A contact mine goes off when a hostile ship comes this close (0 for timed mines).</summary>
    public float TriggerRadius { get; init; }
    /// <summary>A concealed (Half-submerge) mine shows to other ships only this close; 0 = to every ship.</summary>
    public float ShowRange { get; init; }
    /// <summary>Captains told about a concealed mine (MineLaid) so far.</summary>
    public HashSet<ClientSession> Shown { get; } = [];
    public int Damage { get; init; }
    public MineDefinition Kind { get; init; } = new();
    public long ArmAt { get; init; }
    /// <summary>When a timed mine goes off (0 for a contact mine).</summary>
    public long ExplodeAt { get; set; }
    public long ExpireAt { get; init; }
    public ClientSession? Owner { get; init; }
    public SeaNpcState? NpcOwner { get; init; }
    public SeaNpcState? StuckTo { get; set; }
    public ClientSession? StuckToPlayer { get; set; }
    public bool Delayed { get; set; }
    public string OwnerName => Owner?.Name ?? NpcOwner?.Definition.Name ?? "a mine";
}

public sealed partial class SeaWorld
{
    private readonly List<SeaMine> _mines = [];
    private int _nextMineId = 1;
    private long _accidentTickAt;

    /// <summary>Seconds between two mines a fleeing raider drops (rank 3 and up, not bosses) [server].</summary>
    public const int FleeingMineSeconds = 15;

    public IReadOnlyList<SeaMine> Mines => _mines;

    public IEnumerable<SeaMine> MinesIn(int scene, int copy = 0) => _mines.Where(mine => mine.Scene == scene && mine.Copy == copy);

    private void Tell(int scene, int copy, int objectId, string kind, params object[] args)
    {
        foreach (ClientSession session in Sailors(scene, copy)) session.SeaEvent(objectId, kind, args);
    }

    /// <summary>Lays a mine and tells the scene (SeaEvent MineLaid).</summary>
    /// <summary>Lays a mine in a scene outside its copies.</summary>
    public SeaMine LayMine(int scene, float x, float z, MineDefinition kind, int damage, float radius, ClientSession? owner, SeaNpcState? npcOwner)
        => LayMine(scene, 0, x, z, kind, damage, radius, owner, npcOwner);

    public SeaMine LayMine(int scene, int copy, float x, float z, MineDefinition kind, int damage, float radius, ClientSession? owner, SeaNpcState? npcOwner)
    {
        long now = Now;
        var mine = new SeaMine
        {
            Id = _nextMineId++,
            Scene = scene,
            Copy = copy,
            X = x,
            Z = z,
            Radius = radius,
            TriggerRadius = kind.Contact ? (kind.TriggerRadius > 0 ? kind.TriggerRadius : radius * SeaWeapons.TriggerPercent / 100f) : 0f,
            ShowRange = owner != null ? kind.ShowRange : 0f,
            Damage = damage,
            Kind = kind,
            ArmAt = now + SeaWeapons.ArmSeconds * 1000L,
            ExplodeAt = kind.Contact ? 0 : now + Math.Max(1, kind.FuseSeconds) * 1000L,
            ExpireAt = now + (kind.Contact ? SeaWeapons.ContactMineSeconds : Math.Max(1, kind.FuseSeconds) + 120) * 1000L,
            Owner = owner,
            NpcOwner = npcOwner,
        };
        if (kind.Sticky)
        {
            // A sticky mine fastens to the nearest hostile ship within its adherence limit and goes with her.
            float adhere = kind.AdhereRange > 0 ? kind.AdhereRange : radius * SeaWeapons.AdherePercent / 100f;
            (SeaNpcState? ship, ClientSession? player, float _) = MineTargets(mine).OrderBy(t => t.Distance).FirstOrDefault(t => t.Distance <= adhere);
            mine.StuckTo = ship;
            mine.StuckToPlayer = player;
        }
        _mines.Add(mine);
        EnsureTicking();
        if (mine.ShowRange <= 0) Tell(scene, copy, 0, "MineLaid", MineLaidArgs(mine));
        else ShowConcealed(mine);
        return mine;
    }

    /// <summary>SeaEvent MineLaid &lt;id&gt; &lt;x&gt; &lt;z&gt; &lt;radius&gt; &lt;fuse&gt; &lt;series&gt; &lt;byNpc&gt; [&lt;trigger&gt;]: the client rings the trigger radius of a
    /// contact mine, the blast radius of a timed one.</summary>
    private static object[] MineLaidArgs(SeaMine mine)
        => [mine.Id, mine.X, mine.Z, mine.TriggerRadius > 0 ? mine.TriggerRadius : mine.Radius, mine.Kind.Contact ? 0 : mine.Kind.FuseSeconds,
            mine.Kind.Series, mine.NpcOwner != null ? 1 : 0, mine.Radius];

    /// <summary>A concealed mine shows to its layer (and his team) at once, to any other captain once he comes within its
    /// discovery radius.</summary>
    private void ShowConcealed(SeaMine mine)
    {
        foreach (ClientSession sailor in Sailors(mine.Scene, mine.Copy))
        {
            if (mine.Shown.Contains(sailor) || sailor.Mover == null) continue;
            bool own = sailor == mine.Owner || (mine.Owner?.Team != null && sailor.Team == mine.Owner.Team);
            (float px, float pz) = sailor.Mover.Now();
            if (!own && Distance(mine.X, mine.Z, px, pz) > mine.ShowRange) continue;
            mine.Shown.Add(sailor);
            sailor.SeaEvent(0, "MineLaid", MineLaidArgs(mine));
        }
    }

    /// <summary>Hostile ships within reach of a mine: a player's mine hits NPC ships and players he may attack; a raider's hits players.</summary>
    private IEnumerable<(SeaNpcState? Ship, ClientSession? Player, float Distance)> MineTargets(SeaMine mine)
    {
        if (mine.Owner != null)
        {
            foreach (SeaNpcState ship in InScene(mine.Scene, mine.Copy).Where(s => !s.Dead && !s.Gone).ToList())
            {
                (float sx, float sz) = ship.Position;
                yield return (ship, null, Distance(mine.X, mine.Z, sx, sz));
            }
        }
        foreach (ClientSession player in Sailors(mine.Scene, mine.Copy))
        {
            if (player == mine.Owner || player.SeaSunk || player.Mover == null) continue;
            if (mine.Owner != null && !mine.Owner.MayAttackPlayer(player, out _)) continue;
            (float px, float pz) = player.Mover.Now();
            yield return (null, player, Distance(mine.X, mine.Z, px, pz));
        }
    }

    private void TickWeapons(Dictionary<int, List<ClientSession>> byScene, long now)
    {
        if (_mines.Count > 0) TickMines(now);
        if (now < _accidentTickAt) return;
        _accidentTickAt = now + 1000;
        foreach (SeaNpcState ship in _ships.Values.Where(s => s.Accidents.Count > 0).ToList()) TickAccidents(ship, now);
    }

    private void TickMines(long now)
    {
        foreach (SeaMine mine in _mines.ToList())
        {
            if (mine.StuckTo is { } host)
            {
                if (host.Dead || host.Gone) mine.StuckTo = null;
                else (mine.X, mine.Z) = host.Position;
            }
            else if (mine.StuckToPlayer is { Mover: not null } carrier && carrier.Scene == mine.Scene && carrier.Copy == mine.Copy && carrier.AtSea)
            {
                (mine.X, mine.Z) = carrier.Mover.Now();
            }
            if (now >= mine.ExpireAt)
            {
                _mines.Remove(mine);
                Tell(mine.Scene, mine.Copy, 0, "MineGone", mine.Id);
                continue;
            }
            if (mine.ShowRange > 0) ShowConcealed(mine);
            if (now < mine.ArmAt) continue;
            if (mine.ExplodeAt > 0)
            {
                if (now < mine.ExplodeAt) continue;
                // Explosion Delay (work stunt, buff BF2016 "Mine Delay"): the layer's timed mines wait 60 s more, once.
                if (!mine.Delayed && mine.Owner is { InWorld: true } layer && layer.HasBuff(MineDelayBuff))
                {
                    mine.Delayed = true;
                    mine.ExplodeAt = now + 60_000;
                    continue;
                }
                Explode(mine);
                continue;
            }
            if (MineTargets(mine).Any(t => t.Distance <= mine.TriggerRadius)) Explode(mine);
        }
    }

    public const string MineDelayBuff = "BF2016";

    /// <summary>Sets a mine off: every hostile ship within its radius takes its damage (SeaEvent MineBlast).</summary>
    public void Explode(SeaMine mine)
    {
        _mines.Remove(mine);
        Tell(mine.Scene, mine.Copy, 0, "MineBlast", mine.Id, mine.X, mine.Z, mine.Radius);
        foreach ((SeaNpcState? ship, ClientSession? player, float distance) in MineTargets(mine).ToList())
        {
            if (distance > mine.Radius) continue;
            if (ship != null && mine.Owner != null) mine.Owner.MineHitsShip(ship, mine);
            else player?.TakeMine(mine);
        }
        Log.Debug("Sea", $"mine {mine.Id} ({mine.Kind.Series} {mine.Kind.Level}) of {mine.OwnerName} goes off at ({mine.X:F1}, {mine.Z:F1})");
    }

    /// <summary>A fleeing raider of rank 3 and up drops a contact mine of her level behind her every so often [server].</summary>
    private void FleeingMine(SeaNpcState ship, ClientSession from, long now)
    {
        SeaNpcDefinition definition = ship.Definition;
        if (definition.Boss || definition.Rank < 3 || now < ship.NextMineAt || SeaWeapons.Mines.Count == 0) return;
        ship.NextMineAt = now + FleeingMineSeconds * 1000L;
        int level = Math.Clamp(definition.Level, 1, 10);
        MineDefinition? kind = SeaWeapons.Mines.Values.FirstOrDefault(m => m.Contact && m.Level == level);
        if (kind == null) return;
        (float x, float z) = ship.Position;
        LayMine(definition.Scene, definition.Copy, x, z, kind, kind.Damage, kind.Radius, null, ship);
        from.SeaAlert($"The {definition.Name} drops a mine in her wake!");
    }

    /// <summary>Adds (or deepens) an accident on an NPC ship and tells the scene (SeaEvent Accident).</summary>
    public void AddAccident(SeaNpcState ship, string key, int stacks, int seconds, ClientSession? by, int amount = 0)
    {
        long now = Now;
        if (ship.Accidents.TryGetValue(key, out SeaAccident? accident) && accident.Until > now)
        {
            accident.Stacks = Math.Min(SeaAccident.MaxStacks, accident.Stacks + Math.Max(1, stacks));
            accident.Until = Math.Max(accident.Until, now + seconds * 1000L);
            accident.Amount = Math.Max(accident.Amount, amount);
            accident.By = by ?? accident.By;
        }
        else
        {
            ship.Accidents[key] = accident = new SeaAccident
            {
                Key = key, Stacks = Math.Clamp(stacks, 1, SeaAccident.MaxStacks), Until = now + seconds * 1000L, Amount = amount, By = by,
            };
        }
        Tell(ship.Definition.Scene, ship.Definition.Copy, ship.Definition.Id, "Accident", key, accident.Stacks, seconds);
    }

    private void TickAccidents(SeaNpcState ship, long now)
    {
        if (ship.Dead || ship.Gone)
        {
            ship.Accidents.Clear();
            return;
        }
        int hull = 0, sail = 0, sailors = 0;
        ClientSession? by = null;
        float scale = SeaAccident.Scale(ship.Definition.Hull);
        foreach (SeaAccident accident in ship.Accidents.Values.ToList())
        {
            if (accident.Until <= now)
            {
                ship.Accidents.Remove(accident.Key);
                continue;
            }
            if (accident.Key == SeaAccident.Fire)
            {
                hull += accident.Amount;
                by ??= accident.By;
                continue;
            }
            (int h, int s, int c) = SeaAccident.PerSecond(accident.Key);
            if (h + s + c == 0) continue;
            hull += h == 0 ? 0 : Math.Max(1, (int)Math.Round(h * accident.Stacks * scale));
            sail += s == 0 ? 0 : Math.Max(1, (int)Math.Round(s * accident.Stacks * scale));
            sailors += c == 0 ? 0 : Math.Max(1, (int)Math.Round(c * accident.Stacks * scale));
            by ??= accident.By;
        }
        if (hull + sail + sailors == 0) return;
        if (by is { InWorld: true, AtSea: true } && by.Scene == ship.Definition.Scene && by.Copy == ship.Definition.Copy)
        {
            by.DamageSeaNpc(ship, hull, sail, sailors, $"-{hull}");
            return;
        }
        // The one who set her ablaze has gone: the damage still runs, nobody earns the sinking.
        (hull, sailors) = KeepAfloat(ship, hull, sailors, null);
        ship.Hull -= hull;
        ship.Sail = Math.Max(0, ship.Sail - sail);
        ship.Sailors = Math.Max(0, ship.Sailors - sailors);
        if (ship.Hull <= 0 || ship.Sailors <= 0) Sink(ship);
        else SendRatios(ship);
    }

    /// <summary>NPC ships within a radius of a point (a splash, a potshot), alive and in the scene.</summary>
    public List<SeaNpcState> ShipsNear(int scene, int copy, float x, float z, float radius, SeaNpcState? except = null)
        => InScene(scene, copy).Where(s => s != except && !s.Dead && !s.Gone && Distance(x, z, s.X, s.Z) <= radius).ToList();
}
