using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>What instance floor bosses do to a player (World.Bosses.cs): sleep, silence, area damage, defence loss, execute.</summary>
public sealed partial class ClientSession
{
    /// <summary>Asleep (a boss's Sleep): no blows, no skills until then (GameClock.TickCount64).</summary>
    public long BossSleepUntil { get; private set; }

    /// <summary>Silenced (a boss's Silence): no special skills until then (GameClock.TickCount64).</summary>
    public long BossSilenceUntil { get; private set; }

    private long _bossDefenceLossUntil;
    private int _bossDefenceLoss;

    public bool Silenced => GameClock.TickCount64 < BossSilenceUntil;

    /// <summary>Defence a boss's curse takes away now (Dante's second phase).</summary>
    public int BossDefenceLoss => GameClock.TickCount64 < _bossDefenceLossUntil ? _bossDefenceLoss : 0;

    public bool Asleep => GameClock.TickCount64 < BossSleepUntil;

    /// <summary>A boss's sleep; Immune buffs resist it. Returns whether the player fell asleep.</summary>
    public bool BossSleep(MonsterDefinition boss, int seconds)
    {
        if (BuffFlag("Immune") || Resists("Backbone"))
        {
            SystemMessage($"You resist {boss.Name}'s sleep.", SystemMessageKind.System);
            return false;
        }
        BossSleepUntil = GameClock.TickCount64 + seconds * 1000L;
        SystemMessage($"{boss.Name} puts you to sleep for {seconds} seconds: a blow will wake you.", SystemMessageKind.System);
        return true;
    }

    /// <summary>Damage wakes a sleeper (a boss's sleep).</summary>
    private void WakeOnDamage()
    {
        if (!Asleep) return;
        BossSleepUntil = 0;
        SystemMessage("You wake up!", SystemMessageKind.System);
    }

    /// <summary>
    /// A resist roll against a boss's control or curse with one of the 0.70 sheet attributes: Willpower (property Backbone)
    /// "increases the chances of resisting skills like coma, dizziness", Physique "the chance to resist continued damage and
    /// attribute reduction" (Suspend.ini attribute texts [client]); the chance, attribute / 4 % capped at 50 %, is [server].
    /// </summary>
    private bool Resists(string attribute) => CombatRules.Chance(Math.Min(50, Math.Max(0, Properties.Int(attribute)) / 4));

    public void BossSilence(MonsterDefinition boss, int seconds)
    {
        if (BuffFlag("Immune") || Resists("Backbone")) return;
        BossSilenceUntil = GameClock.TickCount64 + seconds * 1000L;
        SystemMessage($"{boss.Name} silences you for {seconds} seconds: no special skills.", SystemMessageKind.System);
    }

    public void BossWeakenDefence(MonsterDefinition boss, int amount, int seconds)
    {
        if (Resists("Physique"))
        {
            SystemMessage($"You shrug off {boss.Name}'s curse.", SystemMessageKind.System);
            return;
        }
        _bossDefenceLoss = amount;
        _bossDefenceLossUntil = GameClock.TickCount64 + seconds * 1000L;
        SystemMessage($"{boss.Name}'s curse takes {amount} defence from you for {seconds} seconds.", SystemMessageKind.System);
    }

    /// <summary>A boss's area attack: damage that skips the hit roll; a knock-out follows the normal land death rules.</summary>
    public void TakeBossDamage(MonsterDefinition boss, int amount)
    {
        if (Mover == null || Hp <= 0 || AtSea || Scene != boss.Scene) return;
        int taken = ReduceTaken(amount);
        if (taken <= 0) return;
        WakeOnDamage();
        (float x, float z) = Mover.Now();
        Send(ChatPackets.FloatingText(ProtocolConstants.SelfObjectId, $"-{taken}", 0xff0000, "wound", x, GroundAt(x, z, Height), z), "(boss area damage)");
        ToOthers(ChatPackets.Effect(ObjectId, "wound", x, GroundAt(x, z, Height), z), "(boss area wound)");
        if (taken > 0) MarkInCombat();
        if (Hp - taken > 0)
        {
            SetHp(Hp - taken);
            return;
        }
        KnockedOutBy(boss);
    }

    /// <summary>A Mayan 3F rescue chest (World.MayanRescue): a roll of the maya-3f-chest loot table.</summary>
    public void OpenRescueChest()
        => DropLoot(new MonsterDefinition { Name = "Rescue Chest", Loot = "maya-3f-chest", Scene = Scene });

    internal bool Fallen { get; private set; }
    internal bool AwaitingReturn => Fallen || SeaSunk;

    private void KnockedOutBy(MonsterDefinition monster)
    {
        if (Fallen) return;
        if (Overland.At(this)?.Trip.Free != true) LoseReputation(Rule.Character.DeathReputationLossPercent);
        FallInPlace(monster.Name, byPlayer: false);
    }

    /// <summary>Lies down where he stands, out of any action (AwaitingReturn), until StandUp.</summary>
    private void FallDown()
    {
        StopAutoAttack();
        StopAutoGather();
        CloseMenu();
        CancelTradeAndStall();
        if (Resting) StopResting();
        StopAtDefeat();
        Fallen = true;
        SetHp(0);
        SetProperty("Dead", 1, visibleToOthers: true);
    }

    private void FallInPlace(string opponent, bool byPlayer)
    {
        FallDown();
        if (Overland.At(this) != null)
        {
            // his companions may still win and help him up; when all lie there the expedition is over (OverlandDirectory.Tick)
            SystemMessage($"You were knocked out by {opponent}.");
            Log.Info(Tag, $"{Name} fell to {opponent} on an expedition");
            Save();
            return;
        }
        bool help = !byPlayer && Team?.Members.Any(m => m != this && InPartyRange(m, 25) && m.Hp > 0 && m.WorkStuntLevel("WORK_USKILL_FH") > 0) == true;
        _reviveDeadline = help ? GameClock.TickCount64 + 20000 : 0;
        string defeat = byPlayer ? $"You were killed by {opponent}." : $"You were knocked out by {opponent}.";
        SystemMessage(defeat + (help ? " A teammate has 20 seconds to revive you." : "")
            + " Click Return to Homeland beside the minimap to go back to your last port.");
        Log.Info(Tag, $"{Name} fell to {opponent}");
        Save();
        // Headless bots have no HUD. A player always chooses when to leave.
        if (IsBot) Sea.Later(help ? 20 : 4, () =>
        {
            if (InWorld && Fallen) TeleportBackAfterDefeat();
        });
    }

    private void StopAtDefeat()
    {
        ++_linkSerial; // cancel a pending zone transition as well as the current route
        if (Mover == null) return;
        var (x, z) = Mover.Now();
        TeleportTo(x, z);
    }

    internal void StandUp(int hp)
    {
        Fallen = false;
        _guardArrest = false;
        _reviveDeadline = 0;
        CalmUntil = GameClock.TickCount64 + 1000L * Rule.Combat.Follow.CalmSeconds;
        SetHp(hp);
        SetProperty("Dead", 0, visibleToOthers: true);
    }

    public bool TeleportBackAfterDefeat()
    {
        if (!InWorld || !Fallen) return false;
        if (Overland.Of(this) is { } expedition)
        {
            OverlandLost(expedition);
            return true;
        }
        // overpowered by the guards: the only way from here is the prison
        if (Imprisoned)
        {
            GoToPrison();
            return true;
        }
        var (port, at) = PortLanding();
        StandUp(MaxHp); // Port HP is unverified. Retain the existing full recovery.
        ForceLand = false;
        if (at != null) GoTo(port, at[0], at[1], at[2]);
        else Travel(port);
        SystemMessage("You wake up in the last port you visited.");
        Save();
        return true;
    }
}
