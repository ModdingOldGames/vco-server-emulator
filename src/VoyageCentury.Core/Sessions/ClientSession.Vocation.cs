using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The vocation (0.70 "profession") level with its own experience (docs/systems-070.md "Vocation level",
/// docs/research-vocation-070.md): Character.VocationExp in all, the level read off GameRules.Vocation. The 0.70 client
/// shows it as WorkLevel (HUD portrait number, character sheet "Level", over the head) and WorkExp / WorkExpMax (the HUD
/// bar track_mainskillload) [client RE]. It gates quests, instances, the Honor Arena and the sailor bar quiz, gives the
/// route points (research070 Professions) and +10 HP / +5 SP a level once a profession is chosen.
/// </summary>
public sealed partial class ClientSession
{
    private VocationRules VocationRule => Context.Data.Rules.Vocation;

    /// <summary>Vocation experience earned since the last floater ("+N Vocation EXP", flushed with the EXP floater).</summary>
    private long _floatVocation;

    /// <summary>Vocation experience of kills, summed into one number: it floats after this lull, or at the latest after the longer
    /// time (Soldier96 2026-12-26 AUDIO-05: a box and a sound for every kill were too much) [OpenVCO].</summary>
    private const int KillSumLullMs = 3000;
    private const int KillSumMostMs = 15000;
    private long _killVocation, _killVocationFirst, _killVocationLast;

    /// <summary>All vocation experience (counted from the skills for a record from before the vocation system).</summary>
    public long VocationExperience
    {
        get
        {
            EnsureVocation();
            return Character.VocationExp;
        }
    }

    public int VocationLevel => VocationRule.LevelOf(VocationExperience);

    /// <summary>A record without vocation experience (-1) gets its skills' experience (VocationRules.Migrated).</summary>
    public void EnsureVocation()
    {
        if (Character.VocationExp >= 0) return;
        Character.VocationExp = VocationRule.Migrated(
            SkillKeys().Select(key => (SkillLevel(key), (long)Character.SkillExperience.GetValueOrDefault(key))), Rule.Skills);
        Log.Info(Tag, $"{Character.Name}: vocation experience counted from the skills: {Character.VocationExp} (level {VocationRule.LevelOf(Character.VocationExp)})");
    }

    /// <summary>The share of skill experience a skill took that counts toward the vocation (no line, no floater).</summary>
    private void ShareSkillExperience(string skill, long taken)
    {
        if (_fightExperience) return;
        long share = VocationRule.SkillShare(skill, Character.PaidRoute, taken);
        if (share > 0) GainVocationExperience(share, announce: false);
    }

    /// <summary>
    /// Adds vocation experience. announce: a direct grant (quest "Profession Exp", articles, the quiz) prints
    /// "[Upgrade] You have gained N Vocation experience." and floats "+N Vocation EXP" (BBO wording [BBO chat]).
    /// kill: the experience of a kill: the line is a plain chat line (no notice box, no sound) and the number waits for the sum.
    /// Each new level prints its route point lines, "Your Vocation level has been improved to N." and, with a profession,
    /// "[maximum HP]+10" / "Upper limit of SP +5" (BBO chat order) [BBO].
    /// </summary>
    public void GainVocationExperience(long amount, bool announce = true, bool kill = false)
    {
        if (amount <= 0) return;
        EnsureVocation();
        int before = VocationRule.LevelOf(Character.VocationExp);
        long cap = VocationRule.TotalAt(VocationRule.MaxLevel);
        if (before >= VocationRule.MaxLevel) return;
        Character.VocationExp = Math.Min(cap, Character.VocationExp + amount);
        int after = VocationRule.LevelOf(Character.VocationExp);
        if (announce)
        {
            SystemMessage($"You have gained {amount} Vocation experience.", kill ? SystemMessageKind.Information : SystemMessageKind.Upgrade);
            if (kill)
            {
                _killVocationLast = GameClock.TickCount64;
                if (_killVocation == 0) _killVocationFirst = _killVocationLast;
                _killVocation += amount;
            }
            else _floatVocation += amount;
        }
        if (after > before) SumKillVocation(now: true);
        if (after > before) VocationLevelsGained(before, after);
        else SendVocationProperties();
        // the number floats at once, also without a level (a level-up flushes it before its effect)
        if (announce && !kill && InWorld) FlushVocationFloater();
    }

    /// <summary>Hands the kills' sum to the floater once the fighting paused (or now, at a level-up).</summary>
    private void SumKillVocation(bool now = false)
    {
        if (_killVocation == 0) return;
        long time = GameClock.TickCount64;
        if (!now && time - _killVocationLast < KillSumLullMs && time - _killVocationFirst < KillSumMostMs) return;
        _floatVocation += _killVocation;
        _killVocation = 0;
    }

    /// <summary>GM / tests: sets the vocation level (the start of that level), with the level-up lines when it rises.</summary>
    public void SetVocationLevel(int level)
    {
        EnsureVocation();
        level = Math.Clamp(level, 1, VocationRule.MaxLevel);
        int before = VocationLevel;
        Character.VocationExp = VocationRule.TotalAt(level);
        if (level > before) VocationLevelsGained(before, level);
        else
        {
            RefreshStats();
            RefreshWorkProperties();
            SendVocationProperties();
        }
    }

    private void VocationLevelsGained(int before, int after)
    {
        ProfessionRule? profession = Context.Data.Research070.Profession(Character.WorkRoute);
        bool points = false;
        for (int level = before + 1; level <= after; level++)
        {
            if (profession != null)
            {
                // route points: "[Upgrade] Increases land battle by 1" [BBO chat]; the sea and production lines follow its
                // wording [estimate]
                foreach ((string pool, string words) in new[] { ("Land", "land battle"), ("Sea", "sea battle"), ("Make", "production") })
                    if (profession.Points(pool, level) > profession.Points(pool, level - 1))
                    {
                        points = true;
                        SystemMessage($"Increases {words} by 1", SystemMessageKind.Upgrade);
                    }
            }
            SystemMessage($"Your Vocation level has been improved to {level}.", SystemMessageKind.Upgrade);
            if (profession != null)
            {
                SystemMessage($"[maximum HP]+{profession.HpPerLevel}", SystemMessageKind.Prompt);
                SystemMessage($"Upper limit of SP +{profession.SpPerLevel}", SystemMessageKind.Prompt);
            }
        }
        // where to spend it: the window's key was found only by trial (Soldier96 2026-12-26 UI-12); chat only, once a level-up
        if (points && !IsBot && WorkPools.Sum(WorkPoints) is > 0 and int free)
            SystemMessage(free == 1 ? "You have a new profession point: Ctrl+S" : $"You have {free} profession points to spend: Ctrl+S", SystemMessageKind.Information);
        Log.Info(Tag, $"{Name} reaches vocation level {after}");
        FlushExperienceFloater();
        if (InWorld) ShowLevelUp();
        RefreshStats();
        RefreshWorkProperties();
        SendVocationProperties();
        NoteBagLevel(after);
        Save();
    }

    /// <summary>WorkLevel / WorkExp / WorkExpMax of the HUD and the character sheet (also set by ComputeStats).</summary>
    private void SendVocationProperties()
    {
        (int level, long into, long next) = VocationRule.Progress(Character.VocationExp);
        foreach ((string name, int value) in new[] { ("WorkLevel", level), ("WorkExp", (int)Math.Min(int.MaxValue, into)), ("WorkExpMax", (int)Math.Min(int.MaxValue, next)) })
        {
            if (Properties.Int(name, -1) == value) continue;
            // others read WorkLevel too (the level over the head, game option TopWorkLevel [client RE])
            if (InWorld) SetProperty(name, value, visibleToOthers: name == "WorkLevel");
            else Properties[name] = value;
        }
    }

    private void FlushVocationFloater()
    {
        if (_floatVocation <= 0) return;
        long amount = _floatVocation;
        _floatVocation = 0;
        // the EXP floater's colour and lane (WorldLabels: texts with "EXP" ride the gain lane)
        if (!IsBot) Send(ChatPackets.FloatingText(ProtocolConstants.SelfObjectId, $"+{amount} Vocation EXP", 0xfdfd66), "(vocation experience number)");
    }
}
