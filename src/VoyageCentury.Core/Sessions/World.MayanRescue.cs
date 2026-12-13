using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Mayan 3F prisoner rescue (research secC #9 [high], 52pk 2008-04: "System announces Prisoner executions in clockwise
/// order; killing each Executioner before he executes his Prisoner spawns up to 4 chests + 2 bonus bosses + Maya King").
/// When a party first stands on the floor the clock starts: the executioners (Boss marker "maya-3f-executioner") are taken
/// clockwise round their centre, each in turn raising his axe for ExecutionSeconds; one dead by then has his prisoner
/// rescued (a rescue chest for every player of the copy), otherwise the prisoner dies. When all four turns are over, the
/// bonus bosses rise (the first with 2 rescues, the second with all 4) and the Mayan King (SummonedBy "maya-3f-rescue")
/// comes out. The turn length and the thresholds are [server]. docs/instances-colonies-arenas.md "Mayan 3F".
/// </summary>
public sealed partial class World
{
    public const int MayanRescueFloor = 1602103;
    public const string ExecutionerMarker = "maya-3f-executioner";
    public const string RescueSummonKey = "maya-3f-rescue";

    /// <summary>Seconds each executioner gives his prisoner (tests shorten it).</summary>
    public static int ExecutionSeconds { get; set; } = 90;

    public sealed class RescueState
    {
        public List<MonsterDefinition> Order { get; init; } = [];
        public int Turn { get; set; }
        public long Deadline { get; set; }
        public int Rescued { get; set; }
        public bool Done { get; set; }
        public List<string> Directions { get; init; } = [];
    }

    private readonly Dictionary<int, RescueState> _rescues = [];

    public RescueState? Rescue(int copy) => _rescues.GetValueOrDefault(copy);

    private void TickMayanRescue()
    {
        foreach (int copy in _sessions.Where(s => s.InWorld && s.Scene == MayanRescueFloor && s.Copy != 0).Select(s => s.Copy).Distinct().ToList())
        {
            if (!_rescues.TryGetValue(copy, out RescueState? rescue)) rescue = StartRescue(copy);
            if (rescue == null || rescue.Done) continue;
            AdvanceRescue(copy, rescue);
        }
    }

    private RescueState? StartRescue(int copy)
    {
        List<MonsterDefinition> guards = _context.Data.Monsters.Values.Where(m => m.Scene == MayanRescueFloor && m.Boss == ExecutionerMarker).ToList();
        if (guards.Count == 0) return null;
        float cx = guards.Average(m => m.X), cz = guards.Average(m => m.Z);
        // Clockwise seen from above (+z north, +x east): the compass bearing grows clockwise.
        double Bearing(MonsterDefinition m) => (Math.Atan2(m.X - cx, m.Z - cz) * 180 / Math.PI + 360) % 360;
        List<MonsterDefinition> order = guards.OrderBy(Bearing).ToList();
        string[] points = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];
        var rescue = new RescueState
        {
            Order = order, Deadline = Environment.TickCount64 + ExecutionSeconds * 1000L,
            Directions = order.Select(m => points[(int)Math.Round(Bearing(m) / 45) % 8]).ToList(),
        };
        _rescues[copy] = rescue;
        Announce(copy, $"The executioners raise their axes! They kill their prisoners one by one, clockwise. The {rescue.Directions[0]} prisoner dies in {ExecutionSeconds} seconds!");
        Log.Info("Boss", $"Mayan rescue starts (copy {copy}, {order.Count} executioners)");
        return rescue;
    }

    private void AdvanceRescue(int copy, RescueState rescue)
    {
        long now = Environment.TickCount64;
        while (!rescue.Done)
        {
            MonsterDefinition guard = rescue.Order[rescue.Turn];
            bool dead = Monster(guard, copy).Dead;
            if (!dead && now < rescue.Deadline) return;
            string where = rescue.Directions[rescue.Turn];
            if (dead)
            {
                rescue.Rescued++;
                Announce(copy, $"The {where} prisoner is saved! A rescue chest is yours ({rescue.Rescued} rescued).");
                foreach (ClientSession player in InScene(MayanRescueFloor, copy).ToList()) player.OpenRescueChest();
            }
            else Announce(copy, $"The {where} executioner's axe falls: his prisoner is dead.");
            rescue.Turn++;
            if (rescue.Turn >= rescue.Order.Count)
            {
                FinishRescue(copy, rescue);
                return;
            }
            rescue.Deadline = now + ExecutionSeconds * 1000L;
            Announce(copy, $"The {rescue.Directions[rescue.Turn]} executioner raises his axe: {ExecutionSeconds} seconds!");
        }
    }

    private void FinishRescue(int copy, RescueState rescue)
    {
        rescue.Done = true;
        List<MonsterDefinition> risen = _context.Data.Monsters.Values.Where(m => m.Scene == MayanRescueFloor && m.SummonedBy == RescueSummonKey).OrderBy(m => m.Id).ToList();
        MonsterDefinition? king = risen.FirstOrDefault(m => m.Boss.Length > 0);
        List<MonsterDefinition> bonus = risen.Where(m => m != king).ToList();
        int bonusCount = rescue.Rescued >= rescue.Order.Count ? 2 : rescue.Rescued >= 2 ? 1 : 0;
        ClientSession? target = InScene(MayanRescueFloor, copy).FirstOrDefault();
        foreach (MonsterDefinition boss in bonus.Take(bonusCount).Concat(king != null ? [king] : []))
        {
            MonsterState state = Monster(boss, copy);
            if (!state.Dead) continue;
            state.Hp = boss.Hp;
            state.Dead = false;
            state.X = boss.X;
            state.Z = boss.Z;
            state.Target = target;
            ClearCorpse(boss, copy);
            foreach (ClientSession session in InScene(MayanRescueFloor, copy)) session.SendMonster(boss, "(rescue boss)");
        }
        Announce(copy, $"{rescue.Rescued} of {rescue.Order.Count} prisoners saved." + (bonusCount > 0 ? $" {bonusCount} of the king's champions come for revenge" : "")
            + (king != null ? $" and {king.Name} leaves his tomb!" : "!"));
    }

    private void Announce(int copy, string text)
    {
        foreach (ClientSession player in InScene(MayanRescueFloor, copy)) player.SystemMessage(text, SystemMessageKind.System);
    }
}
