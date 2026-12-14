using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>What instance floor bosses do to a player (World.Bosses.cs): sleep, silence, area damage, defence loss, execute.</summary>
public sealed partial class ClientSession
{
    /// <summary>Asleep (a boss's Sleep): no blows, no skills until then (Environment.TickCount64).</summary>
    public long BossSleepUntil { get; private set; }

    /// <summary>Silenced (a boss's Silence): no special skills until then (Environment.TickCount64).</summary>
    public long BossSilenceUntil { get; private set; }

    private long _bossDefenceLossUntil;
    private int _bossDefenceLoss;

    public bool Silenced => Environment.TickCount64 < BossSilenceUntil;

    /// <summary>Defence a boss's curse takes away now (Dante's second phase).</summary>
    public int BossDefenceLoss => Environment.TickCount64 < _bossDefenceLossUntil ? _bossDefenceLoss : 0;

    public bool Asleep => Environment.TickCount64 < BossSleepUntil;

    /// <summary>A boss's sleep; Immune buffs resist it. Returns whether the player fell asleep.</summary>
    public bool BossSleep(MonsterDefinition boss, int seconds)
    {
        if (BuffFlag("Immune") || Resists("Backbone"))
        {
            SystemMessage($"You resist {boss.Name}'s sleep.", SystemMessageKind.System);
            return false;
        }
        BossSleepUntil = Environment.TickCount64 + seconds * 1000L;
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
        BossSilenceUntil = Environment.TickCount64 + seconds * 1000L;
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
        _bossDefenceLossUntil = Environment.TickCount64 + seconds * 1000L;
        SystemMessage($"{boss.Name}'s curse takes {amount} defence from you for {seconds} seconds.", SystemMessageKind.System);
    }

    /// <summary>A boss's area attack: damage that skips the hit roll; a knock-out sends the player home as any monster's would.</summary>
    public void TakeBossDamage(MonsterDefinition boss, int amount)
    {
        if (Mover == null || Hp <= 0 || AtSea || Scene != boss.Scene) return;
        int taken = ReduceTaken(amount);
        if (taken <= 0) return;
        WakeOnDamage();
        (float x, float z) = Mover.Now();
        Send(ChatPackets.FloatingText(ProtocolConstants.SelfObjectId, $"-{taken}", 0xff0000, "wound", x, GroundAt(x, z, Height), z), "(boss area damage)");
        ToOthers(ChatPackets.Effect(ObjectId, "wound", x, GroundAt(x, z, Height), z), "(boss area wound)");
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

    /// <summary>Knocked out by a monster: reputation loss, full HP, home port.</summary>
    private void KnockedOutBy(MonsterDefinition monster)
    {
        if (Team?.Members.Any(m => m != this && InPartyRange(m, 25) && m.Hp > 0 && m.WorkStuntLevel("WORK_USKILL_FH") > 0) == true)
        {
            StopAutoAttack();
            SetHp(0);
            _reviveDeadline = Environment.TickCount64 + 20000;
            SystemMessage("A teammate has 20 seconds to revive you.");
            return;
        }
        ReturnAfterDefeat(monster.Name);
    }

    private void ReturnAfterDefeat(string opponent)
    {
        LoseReputation(Rule.Character.DeathReputationLossPercent);
        SetHp(MaxHp);
        SystemMessage("You were knocked out and wake up in your home port.");
        Log.Info(Tag, $"{Name} was knocked out by {opponent}");
        Save();
        ForceLand = false;
        Travel(WorldSettings.StartScene);
    }
}
