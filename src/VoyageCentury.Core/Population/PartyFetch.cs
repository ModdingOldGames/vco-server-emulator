using OpenVCO.Bots;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>How a bot comes to the captain of its party from another scene (docs/bots.md "Party summon"): the same for the population's full
/// bots and for the server's fixed playerbots.</summary>
public static class PartyFetch
{
    /// <summary>
    /// The party "summon" order: brings the bot to its party leader now, into the leader's scene and instance copy, on walkable ground behind the
    /// leader (a slot per party member), or at sea aft of the leader's ship (PartyFormation). Returns what happened: "placed", "near" (already
    /// within 12 m of the leader in the same scene), or why not ("not in a party", "gone", "prison", "cannot enter"). Under the world lock.
    /// </summary>
    public static string Now(World world, string botName)
    {
        ClientSession? session = world.FindPlayer(botName);
        if (session is not { InWorld: true, IsBot: true, Mover: not null }) return "gone";
        if (session.Team?.Leader is not { InWorld: true, Mover: not null } leader || leader == session) return "not in a party";
        if (leader.Imprisoned || session.Imprisoned) return "prison";
        if (leader.Scene == session.Scene && leader.Copy == session.Copy && leader.AtSea == session.AtSea)
        {
            (float lx, float lz) = leader.Mover.Now();
            (float bx, float bz) = session.Mover.Now();
            float near = leader.OnOcean ? 5f : 12f;
            if ((lx - bx) * (lx - bx) + (lz - bz) * (lz - bz) <= near * near) return "near";
        }
        if (!BotPopulation.PlaceNear(session, leader)) return "cannot enter";
        Log.Info("Population", $"{botName} is summoned to {leader.Name} in scene {leader.Scene}");
        return "placed";
    }

    /// <summary>A party bot that could not reach its leader's scene by itself within so many seconds is brought there. A fight she
    /// was left behind in does not start the wait anew: among the skeletons of a maze it never ended (Soldier96, 2026-12-26). With
    /// every ship on her own (OceanMode 1) she keeps to herself while he is at sea, and comes ashore after him. Returns the tick since which
    /// she has been apart from him, 0 = she is not, or has just been fetched.</summary>
    public static long Late(ClientSession session, long since, long tick, int seconds)
    {
        ClientSession leader = session.Team!.Leader;
        if (leader == session || leader.Imprisoned || session.Imprisoned || session.PartyHold || session.Hp <= 0 || session.SeaSunk ||
            (session.Team.OceanMode == 1 && leader.AtSea) ||
            leader.Scene == session.Scene && leader.Copy == session.Copy && leader.AtSea == session.AtSea || leader.Mover == null) return 0;
        if (since == 0) since = tick;
        if (tick - since < seconds * 1000L) return since;
        session.StopAutoAttack();
        bool there = BotPopulation.PlaceNear(session, leader);
        Log.Info("Population", $"{session.Name} {(there ? "catches up with" : "cannot get to")} {leader.Name} in scene {leader.Scene}");
        return 0;
    }
}

/// <summary>
/// The server's fixed playerbots (PlayerBots.Count: Marco, Helena, Diego, Ines) in a player's party: summoned and fetched like the population's
/// bots (<see cref="PartyFetch"/>), and only while they are in it. Before 2026-12-30 they answered "Coming to you." and had to walk, over
/// the sea if need be. Out of the party they are put back where they were before it and go on with their own work.
/// </summary>
public sealed class PlayerBotParties(ServerContext context)
{
    /// <summary>So long a bot stays after the party has ended: a captain who invites it again at once finds it beside him.</summary>
    public const int StaySeconds = 10;
    /// <summary>A fight delays the way back no longer than this.</summary>
    private const int FightSeconds = 45;

    private sealed class Member
    {
        public (int Scene, float X, float Z, bool AtSea)? Own;
        public bool With;
        public long Apart, Since;
    }

    private readonly Dictionary<string, Member> _members = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>One of them has entered the world (BotRunner, before its brain's first tick).</summary>
    public void Attach(BotContext bot)
    {
        string name = bot.See.Name;
        lock (context.World.Sync) _members.TryAdd(name, new Member());
        bot.SummonToLeader = () => { lock (context.World.Sync) return PartyFetch.Now(context.World, name); };
        bot.LocatePlayer = player => { lock (context.World.Sync) return context.World.FindPlayer(player) is { InWorld: true } session ? session.Scene : null; };
    }

    /// <summary>Once a second.</summary>
    public void Tick()
    {
        lock (context.World.Sync)
        {
            long now = OpenVCO.Protocol.GameClock.TickCount64;
            foreach ((string name, Member member) in _members)
            {
                if (context.World.FindPlayer(name) is not { InWorld: true, Mover: not null } session) continue;
                if (session.Team?.Members.Any(m => m.InWorld && !m.IsBot) == true)
                {
                    (member.With, member.Since) = (true, 0);
                    member.Apart = PartyFetch.Late(session, member.Apart, now, context.Settings.Population.FollowSummonSeconds);
                    continue;
                }
                member.Apart = 0;
                if (!member.With)
                {
                    // its own place: nothing but the open world, for a copy or a sea battle is gone when it comes back
                    if (session.Copy == 0 && !session.InSeaCopyBattle && !session.Imprisoned && session.Hp > 0) member.Own = (session.Scene, session.Mover.Now().X, session.Mover.Now().Z, session.AtSea);
                    continue;
                }
                if (member.Since == 0) member.Since = now;
                if (now - member.Since < StaySeconds * 1000L || (session.AutoAttackTarget != 0 && now - member.Since < FightSeconds * 1000L)) continue;
                if (Back(session, member)) member.With = false;
            }
        }
    }

    /// <summary>The server stops: whoever is still away with a party is saved at its own place, not in the captain's dungeon.</summary>
    public void BringBack()
    {
        lock (context.World.Sync)
            foreach ((string name, Member member) in _members)
                if (member.With && context.World.FindPlayer(name) is { InWorld: true, Mover: not null } session && Back(session, member)) member.With = false;
    }

    /// <summary>False: not now (dead, in prison, on an expedition or in a battle that has not let it go yet).</summary>
    private bool Back(ClientSession session, Member member)
    {
        if (member.Own is not { } own) return true;
        if (session.Hp <= 0 || session.SeaSunk || session.Imprisoned) return false;
        if (session.Copy == 0 && session.Scene == own.Scene && session.AtSea == own.AtSea) return true; // it walks
        if (InstanceDirectory.Of(context).Copy(session.Copy)?.Managed == true && !session.InSeaCopyBattle) return false;
        session.StopAutoAttack();
        if (session.InSeaCopyBattle)
        {
            session.LeaveBattlefield();
            if (session.InSeaCopyBattle) return false;
        }
        session.ForceLand = !own.AtSea;
        session.Travel(own.Scene);
        if (session.Scene != own.Scene) return false;
        session.TeleportTo(own.X, own.Z);
        Log.Info("PlayerBots", $"{session.Name} goes back to scene {own.Scene}");
        return true;
    }
}
