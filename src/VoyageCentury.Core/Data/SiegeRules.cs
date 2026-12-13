namespace VoyageCentury.Core.Data;

/// <summary>
/// Guild wars and port sieges (rules.json "Siege"; defaults apply when the section is absent). The 2007 official FAQ only
/// describes the system (guilds declare war, a port is besieged at sea, its barbette and defenders fight back, the winning
/// guild holds the port and its tax); the client supplies the siegeable ports (ini/window/AttackCity.ini), the barbette
/// names (namelist "&lt;Port&gt; Barbette", IDName00005594-6355) and the guild relation states; RESEARCH_REPORT_2007.md 6.2
/// (Sina/17173 guides) the schedule, length and stakes. Every number marked [server] was chosen here. See docs/pvp.md
/// "Guild wars and port sieges".
/// </summary>
public sealed class SiegeRules
{
    public bool Enabled { get; set; } = true;

    /// <summary>Ports that can be besieged [client: ini/window/AttackCity.ini, 11 namelist city keys].</summary>
    public List<string> Ports { get; set; } =
        ["Athens", "Madeira", "Nagasaki", "Cape Town", "Malacca", "Barcelona", "London", "Oslo", "Aden", "Zhigu", "Seoul"];

    /// <summary>Silver taken from the guild fund to declare war on another guild [server].</summary>
    public int WarDeclareFee { get; set; } = 50000;

    /// <summary>How long a declared war lasts before the guilds fall back to hostility [server].</summary>
    public int WarHours { get; set; } = 72;

    /// <summary>Default bid (war reserve) taken from the guild fund when a siege is declared without an amount; a bid may be
    /// MinBid..MaxBid [RESEARCH_GAPS_ANSWERS Q5: bids 10,000 to 2,000,000,000 from the guild fund only, medium; default: server].</summary>
    public int SiegeFee { get; set; } = 200000;
    public long MinBid { get; set; } = 10000;
    public long MaxBid { get; set; } = 2000000000;

    /// <summary>Only the leader of a guild of this level may bid for a siege [RESEARCH_GAPS_ANSWERS Q5: level 5 (3 on the 2005
    /// test server), IGG archive, medium].</summary>
    public int SiegeMinGuildLevel { get; set; } = 5;

    /// <summary>Least time between the declaration and the start of the siege (time to gather the fleet) [server].</summary>
    public int SiegeDelayMinutes { get; set; } = 30;

    /// <summary>Sieges are fought on this weekday at SiegeHour (server local time) [research 6.2: "every Saturday", Sina
    /// 215950 / 17173 zt8, high; hour: server]. Empty = SiegeDelayMinutes after the declaration.</summary>
    public string SiegeDay { get; set; } = "Saturday";
    public int SiegeHour { get; set; } = 20;

    /// <summary>Length of a siege; when it runs out with the barbette standing, the holder keeps the port [research 6.2:
    /// 2 hours, high].</summary>
    public int SiegeMinutes { get; set; } = 120;

    /// <summary>Attackers who take the port plunder this share of the defending guild's fund; the defenders lose this share
    /// of commerce and industry [research 6.2: 50 % / 30 %, high]. Defenders who hold claim the attackers' whole war reserve
    /// (the SiegeFee) [research 6.2, high].</summary>
    public int PlunderPercent { get; set; } = 50;
    public int DefeatCommerceIndustryLossPercent { get; set; } = 30;

    /// <summary>Minutes after a siege before the same port can be besieged again [server].</summary>
    public int SiegeCooldownMinutes { get; set; } = 1440;

    /// <summary>The barbette: a fortified battery in the port's offshore waters, shown with a warship hull [server] (the
    /// client's barbette models objects/4000001-4000012 are scene objects, not used as sea objects).</summary>
    public int BarbetteModel { get; set; } = 2011013;
    public int BarbetteHull { get; set; } = 30000;
    public int BarbetteSailors { get; set; } = 300;
    public int BarbetteCannons { get; set; } = 12;
    public int BarbetteHitPercent { get; set; } = 70;

    /// <summary>Defender ships stationed around the barbette while the siege lasts [server].</summary>
    public int DefenderShips { get; set; } = 3;
    public int DefenderModel { get; set; } = 2011014;
    public int DefenderHull { get; set; } = 4500;
    public int DefenderSail { get; set; } = 1500;
    public int DefenderSailors { get; set; } = 70;
    public int DefenderCannons { get; set; } = 6;

    /// <summary>Distance at which the barbette and defenders open fire on the besiegers [server].</summary>
    public float DefenceRange { get; set; } = 120f;

    /// <summary>Share of every shop purchase in a held port paid into the holding guild's fund (carved out of the price),
    /// credited hourly [RESEARCH_GAPS_ANSWERS Q5: 1 %, IGG archive + the 1.21 trade window's Tax 1% column, medium].</summary>
    public int TaxPercent { get; set; } = 1;
    public int TaxPaySeconds { get; set; } = 3600;

    /// <summary>Reputation for the captain who brings the barbette down [server].</summary>
    public int CaptureReputation { get; set; } = 500;
}
