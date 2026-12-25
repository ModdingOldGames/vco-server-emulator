using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The NPC ship roster (SeaWorld.Roster / SpoilsOf) that the Captain's Handbook "Sea enemies" is built from: every spawner's
/// ships are in it, each with a hull, and what it says a sunk ship gives follows the loot tables the sinking uses.
/// </summary>
[Collection("server")]
public sealed class SeaRosterTests
{
    private readonly ServerFixture _fixture;

    public SeaRosterTests(ServerFixture fixture) => _fixture = fixture;

    private ServerContext Context => _fixture.Server!.Context;

    private SeaWorld Sea => SeaWorld.Of(Context);

    [Fact]
    public void EverySpawnerIsInTheRoster()
    {
        IReadOnlyList<SeaRosterEntry> roster;
        lock (Context.World.Sync) roster = Sea.Roster();
        SeaCombatData combat = Sea.Combat;
        Assert.All(roster, e => Assert.True(e.Ship.Hull > 0 && e.Strongest.Hull >= e.Ship.Hull, $"{e.Group} {e.Ship.Name}: hull {e.Ship.Hull} to {e.Strongest.Hull}"));

        foreach (SeaBattlefield field in combat.Battlefields.Where(f => f.Flagship != null))
            Assert.Contains(roster, e => e.Group == "Battlefield" && e.Where == field.Name + ", flagship");
        foreach (WorldShipSpawn spawn in combat.WorldSpawns.Where(s => s.Name.Length > 0 && (s.Points.Count > 0 || s.RoutePorts.Count > 0)
                     && !Sea.ReplacedByBattlefield(s) && !Sea.ReplacedByTraffic(s)))
            Assert.Contains(roster, e => e.Group == "World map" && e.Ship.Name.Contains(spawn.Name, StringComparison.Ordinal));
        foreach (SeaRegion region in combat.Regions)
            Assert.Contains(roster, e => e.Group == "Encounter" && e.Where.StartsWith(region.Name, StringComparison.Ordinal));
        if (combat.Traffic.Enabled)
            Assert.True(roster.Count(e => e.Group == "Traffic") >= combat.Traffic.Classes.Sum(c => c.Role == SeaWorld.RoleSmuggler ? c.Bases.Count : c.Tiers.Count),
                "a traffic tier or smuggler base is missing");
        Assert.Contains(roster, e => e.Group == "Bounty");
        Assert.Contains(roster, e => e.Group == "Sea instance" && e.Ship.Boss);
    }

    [Fact]
    public void SpoilsFollowTheLootTables()
    {
        IReadOnlyList<SeaRosterEntry> roster;
        lock (Context.World.Sync) roster = Sea.Roster();
        SeaCombatData combat = Sea.Combat;
        foreach (SeaRosterEntry entry in roster)
        {
            IReadOnlyList<SeaSpoil> spoils = Sea.SpoilsOf(entry.Ship);
            Assert.All(spoils, s => Assert.InRange(s.ChancePercent, 0, 100));
            Assert.All(spoils, s => Assert.True(s.Min >= 1 && s.Max >= s.Min, $"{entry.Ship.Name}: amount {s.Min}-{s.Max}"));
            // the drawing lists roll one after another and stop at the first that gives: together at most one drawing
            Assert.InRange(spoils.Where(s => s.Kind == "drawing" || s.Kind == "rank drawing" && !SeaWorld.IsTraffic(entry.Ship)).Sum(s => s.ChancePercent), 0, 100.0001);
            if (entry.Ship.Loot.Length > 0 && combat.Loot.TryGetValue(entry.Ship.Loot, out List<SeaLootDrop>? table))
                foreach (SeaLootDrop drop in table.Where(d => d.Item.Length > 0))
                    Assert.Contains(spoils, s => s.Kind == "loot" && s.Items.SequenceEqual([drop.Item]) && Math.Abs(s.ChancePercent - Math.Clamp(drop.ChancePercent, 0, 100)) < 0.001);
            if (SeaWorld.IsTraffic(entry.Ship) && entry.Ship.CargoAmount > 0)
                Assert.Contains(spoils, s => s.Kind == "goods" && s.Max == entry.Ship.CargoAmount);
        }
    }
}
