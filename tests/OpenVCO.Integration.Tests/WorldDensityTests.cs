using VoyageCentury.Core.Data;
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
}
