using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The holiday snow [server]: while the Christmas event runs (EventDirectory, calendar or GM /event force christmas), snow
/// falls in Athens Port (1024002) and nowhere else. The scene state there carries SceneSnow 1 (properties.json tail; the
/// OpenVCO client draws the 0.70 wySnow particles only on that flag), and standing in it gives the Snowflake state (VIP003,
/// Buffs.ini: no effect rows, 3600 s as the Snowflake article DJ003007 says). The 0.70 data has no rule for re-applying it:
/// it is given when missing, never reset while it runs, and runs its full time after the player leaves.
/// docs/buffs.md "events", docs/sea-and-sky.md "Holiday snow".
/// </summary>
public sealed partial class ClientSession
{
    public const int HolidaySnowScene = 1024002;
    public const string HolidaySnowEvent = "christmas";
    public const string SnowflakeBuff = "VIP003";

    /// <summary>Whether snow falls in this scene now: Athens Port (the open scene, not an instance copy) while Christmas runs.</summary>
    public static bool HolidaySnowFalls(ServerContext context, int scene, int copy = 0)
        => scene == HolidaySnowScene && copy == 0 && EventDirectory.Of(context).Active(HolidaySnowEvent);

    /// <summary>This player stands in the holiday snow.</summary>
    public bool InHolidaySnow => InWorld && HolidaySnowFalls(Context, Scene, Copy);

    /// <summary>Every second: the Snowflake state for a player in the snow who lacks it.</summary>
    private void TickHolidaySnow()
    {
        if (InHolidaySnow && !HasBuff(SnowflakeBuff)) ApplyBuff(SnowflakeBuff, EventBuffSeconds, "Athens Port snow");
    }

    /// <summary>The event started or ended: the players in Athens Port get the new scene state (snow on or off) at once.</summary>
    internal static void HolidaySnowChanged(ServerContext context)
    {
        foreach (ClientSession session in context.World.InScene(HolidaySnowScene, 0).ToList())
            session.SendSceneState(context.World.Time);
    }
}
