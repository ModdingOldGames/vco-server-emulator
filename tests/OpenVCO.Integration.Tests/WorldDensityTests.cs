using OpenVCO.Client;
using OpenVCO.Client.World;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// WORLD-02 (2026-12-18): "the crete island still feels empty... it had lots of pirate mobs there". 0.70 ebooktask.ini
/// [EB030501] lists Crete Inland's pirates (Sharp Shooter, Swordsman, Saberer, King) without counts; ContentGen gave each kind one
/// pack of 4, and its placement read the minimap's corner (window/map centerx/centerz) as the centre, so every pack stood in the
/// south-west corner. Now two clearings of 6 per pirate kind [estimate], spread over the island.
/// The Crete Bandit Camp is the Crete Pirates' own camp (Babarosa II, Mellace): EB030501 lists no monster there, so none is added.
/// </summary>
[Collection("server")]
public sealed class WorldDensityTests
{
    private const int CreteInland = 1505999;
    private readonly ServerFixture _fixture;

    public WorldDensityTests(ServerFixture fixture) => _fixture = fixture;

    [Client070InstallFact]
    public void Crete_Inland_has_pirates_all_over_the_island()
    {
        var pirates = _fixture.Server!.Context.Data.Monsters.Values
            .Where(m => m.Scene == CreteInland && m.Name.StartsWith("Pirate ", StringComparison.Ordinal) && m.Name != "Pirate King").ToList();
        Assert.True(pirates.Count >= 36, $"Crete Inland has {pirates.Count} pirates");
        foreach (string kind in new[] { "Pirate Swordsman", "Pirate Saberer", "Pirate Sharp Shooter" })
            Assert.True(pirates.Count(p => p.Name == kind) >= 12, $"{kind}: {pirates.Count(p => p.Name == kind)}");
        // spread: the packs cover the island (393 m across), not one corner
        float spanX = pirates.Max(p => p.X) - pirates.Min(p => p.X), spanZ = pirates.Max(p => p.Z) - pirates.Min(p => p.Z);
        Assert.True(spanX >= 100 && spanZ >= 150, $"pirates span {spanX:0} x {spanZ:0} m");
    }

    // WORLD-03: "i do see the animals in suburbs but they seem stationary". A monster nobody fights walks short legs (walk
    // action 12, so the client plays its walking clip) and never strays more than the wander radius from its spawn, nor off the
    // monsters' walk grid. Bosses and scarecrows hold their spot.
    [Client070InstallFact]
    public async Task Suburb_animals_wander_near_their_spawn_at_a_walk()
    {
        const int IstanbulSuburb = 1026999;
        var server = _fixture.Server!;
        CombatRuleSet rules = server.Context.Data.Rules.Combat;
        (int min, int max, int chance) = (rules.MonsterWanderPauseMinSeconds, rules.MonsterWanderPauseMaxSeconds, rules.MonsterWanderChancePercent);
        var client = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "wanderwatch", Password = "pw" });
        var walks = new List<(int Id, int Action)>();
        client.EntityMoved += e => { if (e.Category == EntityCategory.Monster) lock (walks) walks.Add((e.Id, e.Action)); };
        try
        {
            (rules.MonsterWanderPauseMinSeconds, rules.MonsterWanderPauseMaxSeconds, rules.MonsterWanderChancePercent) = (1, 1, 100);
            await client.JoinAsync("WanderWatch");
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
            var animals = server.Context.Data.Monsters.Values.Where(m => m.Scene == IstanbulSuburb && !m.Aggressive && m.Boss.Length == 0).ToList();
            Assert.NotEmpty(animals);
            MonsterDefinition hare = animals.First(m => !m.Name.Contains("Scarecrow"));
            lock (server.Context.World.Sync)
                server.Context.World.FindPlayer("WanderWatch")!.EnterScene(IstanbulSuburb, new System.Numerics.Vector3(hare.X + 30, 0, hare.Z));
            await client.PumpUntilAsync(() => { lock (walks) return walks.Count(w => w.Action == 12) >= 3; }, TimeSpan.FromSeconds(15));
            lock (walks) Assert.True(walks.Count(w => w.Action == 12) >= 3, $"{walks.Count} monster moves, {walks.Count(w => w.Action == 12)} at a walk");
            lock (server.Context.World.Sync)
                foreach (MonsterDefinition m in server.Context.Data.Monsters.Values.Where(m => m.Scene == IstanbulSuburb))
                {
                    MonsterState state = server.Context.World.Monster(m);
                    if (state.Target != null || state.Dead) continue;
                    float off = MathF.Sqrt((state.X - m.X) * (state.X - m.X) + (state.Z - m.Z) * (state.Z - m.Z));
                    Assert.True(off <= rules.MonsterWanderRadius + 0.5f, $"{m.Name} {m.Id} strayed {off:0.0} m from its spawn");
                    if (m.Name.Contains("Scarecrow")) Assert.True(off < 0.01f, $"scarecrow {m.Id} walked");
                }
        }
        finally
        {
            (rules.MonsterWanderPauseMinSeconds, rules.MonsterWanderPauseMaxSeconds, rules.MonsterWanderChancePercent) = (min, max, chance);
            client.Dispose();
        }
    }

    // FX-01: the yellow glow (SpecialEffect.ini uplevel0, spec85 "人物升级特效") marks a character (vocation) level only; a
    // skill level keeps its line and button flash but no glow.
    [Client070InstallFact]
    public async Task The_level_up_glow_marks_the_character_level_only()
    {
        var server = _fixture.Server!;
        var client = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "glowwatch", Password = "pw" });
        var scripts = new List<string>();
        client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        try
        {
            await client.JoinAsync("GlowWatch");
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
            bool Glowed() { lock (scripts) return scripts.Any(s => s.Contains("uplevel", StringComparison.Ordinal)); }
            // a character level first (vocation EXP from a quest): the glow
            lock (server.Context.World.Sync) server.Context.World.FindPlayer("GlowWatch")!.GainVocationExperience(2_000_000);
            Assert.True(await client.PumpUntilAsync(Glowed, TimeSpan.FromSeconds(5)), "the character level showed no glow");
            await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
            lock (scripts) scripts.Clear();
            // then a skill level whose vocation share stays below the next character level: no glow
            lock (server.Context.World.Sync)
            {
                ClientSession s = server.Context.World.FindPlayer("GlowWatch")!;
                int before = s.VocationLevel, skill = s.SkillLevel("SKILL_SPEECHCRAFT");
                s.GainSkillExperience("SKILL_SPEECHCRAFT", s.SkillExperienceMax("SKILL_SPEECHCRAFT") + 1);
                Assert.True(s.SkillLevel("SKILL_SPEECHCRAFT") > skill, "no skill level");
                Assert.Equal(before, s.VocationLevel);
            }
            await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1.5));
            Assert.False(Glowed(), "a skill level showed the character glow");
        }
        finally
        {
            client.Dispose();
        }
    }
}
