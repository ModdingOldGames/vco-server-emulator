namespace OpenVCO.ContentGen;

/// <summary>
/// Drop chances measured on BBO live that replace a guess of ours (docs/bbo-ingest-1229.md, bbo-live/bbo_land_drops_1229.csv,
/// checkpoint 20261229T0550Z). Only where no period source gives a rate and the sample is good; documented rates stay.
/// </summary>
public sealed partial class Generator
{
    /// <summary>
    /// Spun Gold of the three spiders of level 50: the drop lists name it without a rate, and the rule "the monster's own part 60 %"
    /// (BuildResearchLoot) took it for the first of the list. BBO live: 20 of 308 parcels, 6.5 % (4.2-9.8). The Black
    /// Spider's documented 30 % stays (BBO 10 of 32).
    /// </summary>
    private static readonly (string Monster, string Item, int Percent)[] BboLandDrops1229 =
    {
        ("Dead Skin Spider", "IDName00000252", 7), ("Giant Tarantula", "IDName00000252", 7), ("Poisonous Tarantula", "IDName00000252", 7),
    };

    private void ApplyBboLandDrops1229()
    {
        foreach ((string monster, string item, int percent) in BboLandDrops1229)
        {
            LootOut drop = _lootTables["research:" + monster].Single(d => d.Item == item);
            _notes.Add($"BBO live land drops: {monster} {NameOf(item)} {drop.ChancePercent} % -> {percent} %");
            drop.ChancePercent = percent;
        }
    }
}
