using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Player versus player: the PK switch, land attacks, duels, notoriety, guards and prison, bounties, ship-to-ship fire.
/// Rules: Data/PvpRules.cs (official 2007 FAQ + marked server rules); docs/pvp.md.
/// </summary>
public sealed partial class ClientSession
{
    public const string DuelCommand = "Duel";
    public const string DuelAnswerCommand = "DuelAnswer";

    private ClientSession? _duelWith;
    private ClientSession? _duelAskedBy;
    private long _duelAskedUntil;
    private long _duelUntil;
    private long _pvpNoticeAt;
    private int _pvpNoticeCopy;
    private int _protectionSent = -1;

    private PvpRules Pvp => Rule.Pvp;

    public bool PkEnabled => Character.PkEnabled;

    public int Notoriety => Character.Notoriety;

    public bool IsPirate => Character.Notoriety >= Math.Max(1, Pvp.PirateAtNotoriety);

    public bool Protected => TotalSkillLevel < Pvp.ProtectedBelowLevel;

    public ClientSession? DuelPartner => _duelWith is { InWorld: true } partner && partner._duelWith == this ? partner : null;

    /// <summary>Serving a prison term: online seconds left (or a legacy deadline not yet converted, TickPrison).</summary>
    public bool Imprisoned => Character.PrisonSecondsLeft > 0 || Character.PrisonUntil > GameClock.UnixSeconds;

    /// <summary>Online seconds of the term still to serve.</summary>
    public long PrisonSecondsLeft => Character.PrisonSecondsLeft > 0 ? Character.PrisonSecondsLeft : Math.Max(0, Character.PrisonUntil - GameClock.UnixSeconds);

    private void ApplyPvpProperties()
    {
        Properties["Notoriety"] = Character.Notoriety;
        if (PropertyTable.Has("PKEnable")) Properties["PKEnable"] = Character.PkEnabled ? 1 : 0;
        // LandProtect / SeaProtect are the client's timed item buffs (Protective Card: land monsters do not attack first;
        // Protective Flag: NPC pirates do not rob), not the PvP newbie shield [RESEARCH_GAPS_ANSWERS Q4, client
        // OBJSTATE.INI / Suspend.ini]: the newbie shield has no state icon of its own.
        _protectionSent = Protected ? 1 : 0;
    }

    // ---------------------------------------------------------------- PK switch, status, bounty

    public void SetPk(bool on)
    {
        if (on && Imprisoned)
        {
            SystemMessage("Prisoners cannot fight.");
            return;
        }
        if (on && Protected)
        {
            SystemMessage($"Captains below total skill level {Pvp.ProtectedBelowLevel} are protected and cannot turn PK on.");
            return;
        }
        Character.PkEnabled = on;
        if (PropertyTable.Has("PKEnable")) SetProperty("PKEnable", on ? 1 : 0, visibleToOthers: true);
        SystemMessage(on ? "PK switch on: you can attack other players outside cities and ports." : "PK switch off.", SystemMessageKind.Prompt);
        Save();
    }

    public void ReportPvpStatus()
    {
        // whole sentences, joined: each has its own translation
        var lines = new List<string>
        {
            PkEnabled ? "Your PK switch is on." : "Your PK switch is off.",
            PkOpenHere ? "PK is allowed here." : "PK is forbidden here.",
            $"Notoriety {Notoriety}, player kills {Character.PlayerKills}, deaths {Character.PlayerDeaths}, reward on your head {Character.Bounty:N0}.",
        };
        if (IsPirate) lines.Add("You are wanted as a pirate.");
        if (Imprisoned) lines.Add($"You are in prison, minutes left online: {(PrisonSecondsLeft + 59) / 60}.");
        if (Protected) lines.Add("Your low level protects you from other players.");
        SystemMessage(string.Join(" ", lines));
    }

    public void OfferBounty(string name, int amount)
    {
        ClientSession? target = Context.World.FindPlayer(name);
        if (target == null || target == this)
        {
            SystemMessage($"{name} is not online.");
            return;
        }
        if (amount < Pvp.MinimumBounty)
        {
            SystemMessage($"A reward must be at least {Pvp.MinimumBounty:N0} silver coins.");
            return;
        }
        if (amount > Money)
        {
            SystemMessage("Not enough money.");
            return;
        }
        SetMoney(Money - amount);
        target.Character.Bounty = (int)Math.Min(int.MaxValue, (long)target.Character.Bounty + amount);
        Save();
        target.Save();
        SystemMessage($"You offered {amount:N0} silver coins for {target.Name}. The reward stands until {target.Name} dies.");
        target.SystemMessage($"{Name} offered {amount:N0} silver coins for your head. Total reward: {target.Character.Bounty:N0}.", SystemMessageKind.System);
        Log.Info(Tag, $"{Name} offers a reward of {amount} for {target.Name}");
    }

    /// <summary>GM/test helper: puts an article into the bag.</summary>
    public bool GiveItem(string name, int amount)
        => HasRoomFor(name, Math.Clamp(amount, 1, 999)) && ReceiveIntoBag(name, Context.Data.PhotoOf(name), Math.Clamp(amount, 1, 999), "(given)");

    /// <summary>The same for a copy with points of its own; false when the bag is full.</summary>
    public bool GiveCopy(ItemStack copy)
        => HasRoomFor(copy.Name, copy.Amount, copy) && ReceiveIntoBag(copy.Name, Context.Data.PhotoOf(copy.Name), copy.Amount, "(given)", copy);

    // ---------------------------------------------------------------- may I attack?

    /// <summary>PK is allowed in this scene: outside cities and ports, and in the open-sea copy of 1900001 that a fight begun on
    /// the High Seas moves into (SeaWorld.OpenSea, Soldier96 rc8 SEA-03); the 1900 group is otherwise the safe Sea Battlefields
    /// host (PvpRules.SafeGroups).</summary>
    public bool PkOpenHere => Pvp.OpenFor(Scene) || Sea.InOpenSeaBattle(this);

    /// <summary>Checks the PvP rules for an attack on another player; the reason goes to the attacker when refused.</summary>
    public bool MayAttackPlayer(ClientSession target, out string reason)
    {
        reason = "";
        if (target == this || !target.InWorld || target.Scene != Scene) return Refuse(out reason, "");
        if (Imprisoned || target.Imprisoned) return Refuse(out reason, "Nobody fights in prison.");
        if (DuelPartner == target && !AtSea) return true;
        if (ArenaDirectory.Of(Context).Opponents(this, target)) return target.Hp > 0 && !(AtSea && target.SeaSunk);
        if (ArenaDirectory.Of(Context).PrepLeft(this, target) is > 0 and int wait) return Refuse(out reason, $"The fight has not begun yet: {wait} s to go.");
        // A colony siege: besiegers and owners fight in the colony's scenes, safe town or not [server].
        if (ColonyDirectory.Of(Context).SiegeBetween(this, target) != null) return target.Hp > 0;
        // before the PK switch: "turn it on" is no advice against a team mate (Soldier96 2026-12-26)
        if (Team != null && target.Team == Team) return Refuse(out reason, "You cannot attack a member of your team.");
        // Guild war: members of warring guilds may attack each other without the PK switch (still not in safe scenes).
        bool war = AtWarWith(target);
        if (Pvp.RequirePkSwitch && !PkEnabled && !war) return Refuse(out reason, "Turn on your PK switch to attack players.");
        if (!PkOpenHere) return Refuse(out reason, "PK is forbidden here. You can only attack players outside cities and ports.");
        if (Protected) return Refuse(out reason, $"You are below total skill level {Pvp.ProtectedBelowLevel} and protected: you cannot attack players.");
        if (target.Protected) return Refuse(out reason, $"{target.Name} is below total skill level {Pvp.ProtectedBelowLevel} and protected.");
        if (target.Hp <= 0 || (AtSea && target.SeaSunk)) return Refuse(out reason, "");
        return true;
    }

    /// <summary>Whether this player's guild is at war with the target's (docs/pvp.md "Guild wars and port sieges").</summary>
    public bool AtWarWith(ClientSession target)
        => GuildDirectory.AtWar(Context, Name, target.Name) || ColonyDirectory.Of(Context).SiegeBetween(this, target) != null;

    private static bool Refuse(out string reason, string text)
    {
        reason = text;
        return false;
    }

    /// <summary>A click on a player: attacks when the attacker's PK switch is on, when it is a force attack (Ctrl+click
    /// sends a non-zero option byte: BBO 203 GameProj reads GetAsyncKeyState(Ctrl) and passes 1 into the 0x08 it builds, same
    /// engine as 0.70 [BBO RE, BBO-REA-Stats/combat-instances COMBAT.md]) or when they are duelling. Returns false when the click is no attack.</summary>
    public bool OnPlayerAttackClick(ClientSession target, int modifier)
    {
        bool arena = ArenaDirectory.Of(Context).Opponents(this, target);
        bool intent = PkEnabled || modifier != 0 || DuelPartner == target || AtWarWith(target) || arena || ArenaDirectory.Of(Context).PrepLeft(this, target) > 0;
        if (!intent) return false;
        if (!MayAttackPlayer(target, out string reason))
        {
            if (reason.Length > 0) SystemMessage(reason, SystemMessageKind.Prompt);
            return true;
        }
        // world map: sail after the other captain; the attack begins (and counts) offshore once close (ClientSession.OceanPursuit)
        if (OnOcean)
        {
            if (OceanPursuitPlayer != target) PursuePlayer(target);
            return true;
        }
        if (DuelPartner != target && !AtWarWith(target) && !arena) OnAttackInitiated(target);
        if (AtSea) StartPlayerSeaFire(target);
        else StartPlayerAutoAttack(target);
        return true;
    }

    /// <summary>
    /// An attack on an ordinary (Blue, notoriety 0) player: a Blue attacker turns Pink (notoriety 1), and attacking a victim
    /// of lower reputation costs 5 % of the difference; attacks on Pink or Red players cost nothing [17173 zt2-1, 2005 CN,
    /// high]. Duels and guild wars are exempt.
    /// </summary>
    private void OnAttackInitiated(ClientSession target)
    {
        if (target.Notoriety > 0) return;
        if (Character.Notoriety < Pvp.PinkNotoriety)
        {
            Character.Notoriety = Pvp.PinkNotoriety;
            Character.NotorietyClock = 0;
            SetProperty("Notoriety", Character.Notoriety, visibleToOthers: true);
            SystemMessage($"You attacked an innocent captain: your name turns pink. Resipiscence (Command window) turns it blue after {ResipiscenceText} standing still; guards arrest you meanwhile.", SystemMessageKind.Prompt);
        }
        long gap = (long)Character.Reputation - target.Character.Reputation;
        if (gap > 0)
        {
            int cost = (int)Math.Min(int.MaxValue, gap * Math.Max(0, Pvp.AttackReputationPercent) / 100);
            if (cost > 0)
            {
                SetReputation(Character.Reputation - cost);
                SystemMessage($"Attacking a captain of lesser renown costs you {cost} reputation.");
            }
        }
        Save();
    }

    /// <summary>A Pink name is cleared by a donation to a church priest (not a murderer's Red name) [17173 zt2-1; fee: server].</summary>
    public void Confess()
    {
        if (Character.Notoriety <= 0)
        {
            SystemMessage("You have nothing to confess.");
            return;
        }
        if (Character.Notoriety > Pvp.PinkNotoriety)
        {
            SystemMessage("The priest cannot absolve a murderer: only the prison clears your name.");
            return;
        }
        (float x, float z) = Mover?.Now() ?? (0f, 0f);
        bool priest = Context.Data.Npcs.Values.Any(npc => npc.Scene == Scene
            && (npc.Name.Contains("Priest", StringComparison.OrdinalIgnoreCase) || npc.Name.Contains("Missionary", StringComparison.OrdinalIgnoreCase) || npc.Name.Contains("Cleric", StringComparison.OrdinalIgnoreCase))
            && MathF.Sqrt((npc.X - x) * (npc.X - x) + (npc.Z - z) * (npc.Z - z)) <= 12f);
        if (!priest)
        {
            SystemMessage("Confess to a priest of the church.");
            return;
        }
        if (Money < Pvp.ConfessionFee)
        {
            SystemMessage($"The church asks a donation of {Pvp.ConfessionFee:N0} silver coins.");
            return;
        }
        SetMoney(Money - Pvp.ConfessionFee);
        EndResipiscence();
        Character.Notoriety = 0;
        Character.NotorietyClock = 0;
        SetProperty("Notoriety", 0, visibleToOthers: true);
        SystemMessage("The priest absolves you: your name is clean again.", SystemMessageKind.System);
        Save();
    }

    // ---------------------------------------------------------------- land

    private void StrikePlayer(ClientSession target)
    {
        if (Mover == null || target.Mover == null || Hp <= 0) return;
        long now = GameClock.TickCount64;
        if (now < _nextAttackAt || Stunned) return;
        (float x, float z) = Mover.Now();
        (float tx, float tz) = target.Mover.Now();
        float distance = MathF.Sqrt((tx - x) * (tx - x) + (tz - z) * (tz - z));
        if (TryOffHandShot(target, distance) || TryOffHandCut(target, distance)) return;
        string fight = FightingSkill();
        float reach = fight == "SKILL_SHOT" ? Pvp.ShootingReach + GunReachBonus : Pvp.MeleeReach;
        if (distance > reach)
        {
            float step = (distance - reach * 0.6f) / MathF.Max(0.01f, distance);
            MoveTo(x + (tx - x) * step, z + (tz - z) * step);
            return;
        }
        CombatRuleSet rules = Rule.Combat;
        _nextAttackAt = now + StanceDelay(rules.AttackMilliseconds.GetValueOrDefault(fight, 700));
        CountMainBlow();
        PlayAction(Context.Data.Actions.Attack, "(attack swing)", attack: true);
        if (!CombatRules.Hits(rules, Properties.Int("HitRatio"), target.Properties.Int("DodgeRatio")))
        {
            Send(ChatPackets.FloatingText(target.ObjectId, "Miss", 0xffffff), "(pvp miss)");
            target.Send(ChatPackets.FloatingText(ProtocolConstants.SelfObjectId, "Miss", 0xffffff), "(pvp miss)");
            return;
        }
        UseItemSkills(struck: false);
        WearWeapon();
        int dealt = BlowDamage(target.Properties.Int("DF"), player: true);
        dealt = WithDamageBonus(dealt);
        if (RollCritical(target.BuffEffect("CritResistPercent"))) dealt = Math.Max(1, dealt * rules.CriticalDamagePercent / 100);
        dealt += ProcsOnPlayer(target, dealt);
        LandPlayerBlow(target, dealt);
    }

    /// <summary>A blow of either hand that hit a player: his defence, its experience, the wound.</summary>
    private void LandPlayerBlow(ClientSession target, int dealt)
    {
        // the defender's Block or parry halves a landed blow as against a monster's (DefendBlow)
        dealt = target.DefendBlow(dealt, out bool parried);
        dealt = target.ReduceTaken(dealt);
        // a monster pays its blows and as much again for the kill, a captain his blows only: his whole health counts as both
        long perHp = (long)Math.Max(1, target.TotalSkillLevel / 10) * Rule.Skills.CombatExperiencePerDamage;
        GainFightExperience(Math.Min(dealt, target.Hp) * perHp, target.MaxHp * perHp / 2.0);
        if (dealt <= 0) return;
        MarkInCombat();
        target.TakePlayerHit(this, dealt, parried);
    }

    public void TakePlayerHit(ClientSession attacker, int dealt, bool parried = false)
    {
        if (Mover == null || Hp <= 0) return;
        ArenaDirectory.Of(Context).Damage(attacker, this, Math.Min(dealt, Hp));
        MarkAttacked();
        MarkInCombat();
        attacker.MarkInCombat();
        WearArmour();
        (float x, float z) = Mover.Now();
        string hit = parried ? "ward" : "wound";
        Send(ChatPackets.FloatingText(ProtocolConstants.SelfObjectId, $"-{dealt}", 0xff0000, hit, x, GroundAt(x, z, Height), z), "(pvp damage)");
        ToOthersHit(ChatPackets.FloatingText(ObjectId, $"-{dealt}", 0xff0000, hit, x, GroundAt(x, z, Height), z), ChatPackets.Effect(ObjectId, hit, x, GroundAt(x, z, Height), z), attacker, "(pvp damage)");
        if (PvpNoticeDue(attacker))
            SystemMessage(DuelPartner == attacker ? $"{attacker.Name} strikes at you in the duel." : $"{attacker.Name} attacks you!", SystemMessageKind.System);
        if (Hp - dealt > 0)
        {
            SetHp(Hp - dealt);
            return;
        }
        if (ArenaDirectory.Of(Context).KnockOut(attacker, this)) return;
        if (DuelPartner == attacker)
        {
            SetHp(1);
            EndDuel(attacker, $"{attacker.Name} wins the duel against {Name}.");
            return;
        }
        attacker.OnPlayerKilled(this, atSea: false);
        DieByPlayer(attacker);
    }

    /// <summary>Seconds before a player's attack is announced to the struck player again.</summary>
    public static int PvpNoticeSeconds { get; set; } = 10;

    /// <summary>Whether to name the attacker now: again after a while, but in an arena only once per visit (both came to fight).</summary>
    private bool PvpNoticeDue(ClientSession attacker)
    {
        if (Copy != 0 && ArenaDirectory.Of(Context).Opponents(attacker, this))
        {
            if (_pvpNoticeCopy == Copy) return false;
            _pvpNoticeCopy = Copy;
            return true;
        }
        long now = GameClock.TickCount64;
        if (now - _pvpNoticeAt < PvpNoticeSeconds * 1000L) return false;
        _pvpNoticeAt = now;
        return true;
    }

    private void DieByPlayer(ClientSession killer)
    {
        Character.PlayerDeaths++;
        if (Pvp.DropArticleOnDeath && !KeepsItemsOnDeath) DropArticleTo(killer);
        else if (KeepsItemsOnDeath) SystemMessage("Your Guardian Spell keeps your articles safe.");
        // Reputation: the killer's OnPlayerKilled already took 3 % + 5 % of the rest (research 6.1).
        FallInPlace(killer.Name, byPlayer: true);
    }

    private void DropArticleTo(ClientSession killer)
    {
        var loose = PersonalTabs.SelectMany(view => OwnSlots(view)!.Where(pair => !TradeGoods(pair.Value.Name)
            && (view == ViewId.BagItems || IsMaterial(pair.Value.Name))
            && (pair.Value.Pet == null || pair.Value.Pet != ActivePet)).Select(pair => (view, pair.Key, pair.Value))).ToList();
        if (loose.Count == 0) return;
        (int view, int slot, ItemStack item) = loose[Random.Shared.Next(loose.Count)];
        if (!killer.HasRoomFor(item.Name, item.Amount, item)) return;
        int amount = item.Amount;
        ItemStack dropped = WithReadings(item.Clone());
        TakeFrom(view, slot, amount, "(dropped on death)");
        killer.ReceiveIntoBag(item.Name, item.Photo, amount, "(picked up from the fallen)", dropped);
        killer.AnnounceGain(item.Name, amount);
        SystemMessage($"You dropped {amount} {Context.Data.NameOf(item.Name)}.");
        killer.SystemMessage($"{Name} dropped {amount} {Context.Data.NameOf(item.Name)}; you pick it up.");
    }

    /// <summary>Consequences for the killer of another player (land or sea), outside duels.</summary>
    public void OnPlayerKilled(ClientSession victim, bool atSea)
    {
        ColonyDirectory.Of(Context).SiegeKill(this, victim);
        if (AtWarWith(victim))
        {
            // A kill in a guild war is no murder: no notoriety, and the bounty still pays [server].
            if (victim.Character.Bounty > 0)
            {
                int prize = victim.Character.Bounty;
                victim.Character.Bounty = 0;
                SetMoney(Money + prize);
                SystemMessage($"You collect the reward of {prize:N0} silver coins on {victim.Name}.");
            }
            Character.PlayerKills++;
            SystemMessage($"You defeated {victim.Name} of the enemy guild {GuildDirectory.Of(Context, victim.Name)?.Name}.", SystemMessageKind.System);
            Save();
            Log.Info(Tag, $"{Name} killed {victim.Name} in a guild war{(atSea ? " at sea" : "")}");
            return;
        }
        bool ordinary = victim.Notoriety <= 0;
        if (victim.Character.Bounty > 0)
        {
            int reward = victim.Character.Bounty;
            victim.Character.Bounty = 0;
            SetMoney(Money + reward);
            SystemMessage($"You collect the reward of {reward:N0} silver coins on {victim.Name}.");
        }
        // Reputation [17173 zt2-1, high]: 3 % of the victim's reputation is destroyed, then 5 % of the rest goes to the killer.
        long victimRep = victim.Character.Reputation;
        long destroyed = victimRep * Math.Clamp(Pvp.KillReputationDestroyedPercent, 0, 100) / 100;
        long transferred = (victimRep - destroyed) * Math.Clamp(Pvp.KillReputationTransferPercent, 0, 100) / 100;
        if (destroyed + transferred > 0)
        {
            victim.SetReputation(victimRep - destroyed - transferred);
            victim.SystemMessage($"Your reputation falls by {destroyed + transferred}.");
        }
        if (transferred > 0) GainReputation((int)Math.Min(int.MaxValue, transferred));
        if (ordinary)
        {
            Character.PlayerKills++;
            // Amity with the victim's nation falls by the victim's noble rank (17173 zt2-1, research sec6 [high]).
            if (victim.Character.Rank > 0) ChangeNationAmity(victim.Nation, -victim.Character.Rank);
            // Blue or Pink kills Blue: Red (notoriety 2); a Red killer gains +1 per Blue victim [17173 zt2-1, high].
            Character.Notoriety = Character.Notoriety >= Pvp.RedNotoriety
                ? Character.Notoriety + Math.Max(1, Pvp.NotorietyPerMurder)
                : Pvp.RedNotoriety;
            Character.NotorietyClock = 0;
            SetProperty("Notoriety", Character.Notoriety, visibleToOthers: true);
            SystemMessage(IsPirate
                ? $"You murdered {victim.Name}. Your notoriety is {Character.Notoriety}: you are wanted as a pirate, and the guards of every port will arrest you."
                : $"You murdered {victim.Name}. Your notoriety rises to {Character.Notoriety}; the guards of the ports will arrest you.", SystemMessageKind.System);
        }
        else
        {
            // Killing a Pink or Red player: no notoriety; the reputation transfer above is the bounty hunter's due.
            SystemMessage($"You brought the notorious {victim.Name} to justice.");
        }
        Save();
        Log.Info(Tag, $"{Name} killed {victim.Name}{(atSea ? " at sea" : "")}{(ordinary ? " (murder)" : " (notorious victim)")}");
    }

    // ---------------------------------------------------------------- guards and prison

    /// <summary>Called on entering a scene: guards of cities and ports arrest notorious captains.</summary>
    private void CheckGuards(int scene)
    {
        if (Imprisoned)
        {
            if (scene != Pvp.PrisonScene) Sea.Later(0.5, () => { if (InWorld && Scene == scene && Imprisoned) GoToPrison(); });
            // the arrest's own line went by behind the loading picture: say it again where he can read it
            else Sea.Later(2.0, () =>
            {
                if (!InWorld || Scene != scene || !Imprisoned) return;
                RecallPetForPrison(); // imprisoned before the arrest did it: a pet still out at the login
                SystemMessage($"You are in prison, minutes left online: {(PrisonSecondsLeft + 59) / 60}.", SystemMessageKind.System);
            });
            return;
        }
        // nobody is held without a term: a player walks out by the Iron Door, a bot is let out
        if (scene == Pvp.PrisonScene)
        {
            Sea.Later(1.0, () => { if (IsBot && InWorld && Scene == scene && !Imprisoned) LeavePrison(); });
            return;
        }
        // an enemy of the port's nation (negative amity) is arrested too (ClientSession.SeaTraffic)
        if (CheckNationGuards(scene)) return;
        if (Character.Notoriety <= 0 || !Pvp.Guarded(scene, IsPirate)) return;
        // where town guards stand they take the marked captain themselves: they set on him in sight, pursue him and arrest him
        // with the shot that would knock him out (World.TickMonsters, ClientSession.Guards; docs/research/town-guards.md)
        if (CityGuards.TownGuardsIn(Context.Data, scene))
        {
            SystemMessage("Guards keep this town: with your name marked they will set on you on sight and throw you into prison.", SystemMessageKind.System);
            return;
        }
        Sea.Later(1.0, () =>
        {
            if (!InWorld || Scene != scene || Character.Notoriety <= 0) return;
            Arrest(IsPirate ? "The guards recognise the wanted pirate" : "The guards recognise you as a murderer");
        });
    }

    /// <summary>Sets the term and takes the captain to prison: at once, or (lying: beaten down by a guard) when he is ready.</summary>
    public void Arrest(string why, bool lying = false)
    {
        int minutes = PvpRules.PrisonMinutes(Pvp, PvpRules.Murders(Pvp, Character.Notoriety));
        // served in online time (TickPrison): the term's seconds, not a deadline that runs on while logged out
        Character.PrisonSecondsLeft = minutes * 60L;
        Character.PrisonUntil = 0;
        _prisonTickAt = GameClock.TickCount64;
        _prisonMilliseconds = 0;
        EndResipiscence();
        Character.Notoriety = 0;
        Character.NotorietyClock = 0;
        Character.PkEnabled = false;
        if (PropertyTable.Has("PKEnable")) SetProperty("PKEnable", 0, visibleToOthers: true);
        // one who lies there keeps his colour to look at until he is led off (GoToPrison)
        if (!lying) SetProperty("Notoriety", 0, visibleToOthers: true);
        EndDuelQuietly();
        RecallPetForPrison();
        string sentence = $"You have been arrested. {why} and throw you into prison for {minutes} minutes. Only time you spend online counts.";
        SystemMessage(sentence, SystemMessageKind.System);
        Log.Info(Tag, $"{Name} is imprisoned for {minutes} minutes");
        Save();
        if (lying) LieArrested(sentence);
        else GoToPrison();
    }

    private void GoToPrison()
    {
        if (Fallen) StandUp(MaxHp);
        SetProperty("Notoriety", Character.Notoriety, visibleToOthers: true);
        _prisonTickAt = GameClock.TickCount64; // the time he lay there is not served
        if (!Context.Data.Scenes.Exists(Pvp.PrisonScene)) return;
        ForceLand = true;
        Travel(Pvp.PrisonScene);
    }

    public void Release(string why)
    {
        Character.PrisonUntil = 0;
        Character.PrisonSecondsLeft = 0;
        // a pardon (GM /release) of a knocked-out captain stands him up too: travelling on with Fallen set left him lying in
        // the corpse pose at the release point (Soldier96 2026-12-18)
        if (Fallen) StandUp(MaxHp);
        SetProperty("Notoriety", Character.Notoriety, visibleToOthers: true);
        Save();
        SystemMessage(why, SystemMessageKind.System);
        if (Scene != Pvp.PrisonScene) return;
        LeavePrison();
        // the bots that waited outside come back to their captain at once
        if (!IsBot && Team is { } team && team.Leader == this)
            foreach (ClientSession mate in team.Members.Where(m => m.IsBot && m.InWorld && !m.PartyHold && m.Hp > 0 && m.AutoAttackTarget == 0).ToArray())
                Population.BotPopulation.PlaceNear(mate, this);
    }

    private void LeavePrison()
    {
        if (!Context.Data.Scenes.Exists(Pvp.ReleaseScene)) return;
        ForceLand = false;
        Travel(Pvp.ReleaseScene);
    }

    private bool PrisonLocked()
    {
        if (!Imprisoned) return false;
        SystemMessage($"The iron door is locked. Your term ends in {(PrisonSecondsLeft + 59) / 60} minute(s) online.", SystemMessageKind.Prompt);
        return true;
    }

    private void TickPvp()
    {
        TickPrison();
        TickResipiscence();
        if (Character.Notoriety > 0 && !Imprisoned && Pvp.NotorietyDecayMinutes > 0 && ++Character.NotorietyClock >= Pvp.NotorietyDecayMinutes * 60)
        {
            Character.NotorietyClock = 0;
            Character.Notoriety--;
            SetProperty("Notoriety", Character.Notoriety, visibleToOthers: true);
            SystemMessage($"Time passes and people forget: your notoriety falls to {Character.Notoriety}.");
        }
        int guard = Protected ? 1 : 0;
        if (guard != _protectionSent)
        {
            _protectionSent = guard;
            if (guard == 0) SystemMessage("You are no longer protected as a newcomer: other players can attack you outside cities and ports.");
        }
        TickDuel();
    }

    private long _prisonTickAt;
    private long _prisonMilliseconds;

    /// <summary>
    /// Serves the prison term in online time: every tick the prisoner is logged in takes the game time since the last one off
    /// PrisonSecondsLeft (at most a minute at once, so a stalled server does not free anybody); logged out, nothing ticks
    /// [BBO 203 help line 78 "online hours"; adopted]. A legacy absolute deadline (PrisonUntil) becomes what was left of it.
    /// A term longer than PrisonMinutesMax (from before the cap) is brought down to it.
    /// </summary>
    private void TickPrison()
    {
        long now = GameClock.TickCount64;
        long elapsed = _prisonTickAt == 0 ? 0 : Math.Clamp(now - _prisonTickAt, 0, 60_000);
        _prisonTickAt = now;
        if (Character.PrisonUntil > 0)
        {
            Character.PrisonSecondsLeft = Math.Max(Character.PrisonSecondsLeft, Character.PrisonUntil - GameClock.UnixSeconds);
            Character.PrisonUntil = 0;
            if (Character.PrisonSecondsLeft <= 0)
            {
                Release("Your term is over. The guard opens the iron door and lets you out.");
                return;
            }
        }
        if (Character.PrisonSecondsLeft <= 0) return;
        if (Pvp.PrisonMinutesMax > 0 && Character.PrisonSecondsLeft > Pvp.PrisonMinutesMax * 60L)
        {
            Character.PrisonSecondsLeft = Pvp.PrisonMinutesMax * 60L;
            SystemMessage($"You are in prison, minutes left online: {Pvp.PrisonMinutesMax}.", SystemMessageKind.System);
            Save();
        }
        _prisonMilliseconds += elapsed;
        long seconds = _prisonMilliseconds / 1000;
        _prisonMilliseconds -= seconds * 1000;
        Character.PrisonSecondsLeft = Math.Max(0, Character.PrisonSecondsLeft - seconds);
        if (Character.PrisonSecondsLeft == 0) Release("Your term is over. The guard opens the iron door and lets you out.");
    }

    // ---------------------------------------------------------------- Resipiscence (pink to blue)

    private long _repentUntil;
    private int _repentScene;
    private float _repentX, _repentZ;

    /// <summary>Resipiscence is running (StartResipiscence).</summary>
    public bool Repenting => _repentUntil != 0;

    private string ResipiscenceText => Pvp.ResipiscenceSeconds % 60 == 0
        ? $"{Pvp.ResipiscenceSeconds / 60} minute{(Pvp.ResipiscenceSeconds == 60 ? "" : "s")}"
        : $"{Pvp.ResipiscenceSeconds} seconds";

    /// <summary>
    /// The Command window's Resipiscence (0.70 fun.ini fun31, command "Resipiscence"): a Pink captain who keeps still and is
    /// not attacked for ResipiscenceSeconds (3 minutes) is Blue again; moving or being attacked stops it. Only a Pink name:
    /// a Red one is paid for in prison or fades with time [client: Suspend.ini [Resipiscence1]]. The state ResipiscenceT
    /// (0.70 OBJSTATE.INI, "Left time: $3{ResipiscenceT}") carries the seconds left.
    /// </summary>
    public void StartResipiscence()
    {
        if (Repenting)
        {
            SystemMessage($"Resipiscence: {(_repentUntil - GameClock.TickCount64 + 999) / 1000} s to go. Keep still.", SystemMessageKind.Prompt);
            return;
        }
        if (Character.Notoriety <= 0)
        {
            SystemMessage("Your name is blue: there is nothing to repent.");
            return;
        }
        if (Character.Notoriety > Pvp.PinkNotoriety)
        {
            SystemMessage("Resipiscence only turns a pink name blue. A red name is paid for in prison, or fades with time.");
            return;
        }
        if (Imprisoned || Hp <= 0 || Fallen || Mover == null)
        {
            SystemMessage("You cannot repent now.");
            return;
        }
        StopAutoAttack();
        StopAutoGather();
        int seconds = Math.Max(1, Pvp.ResipiscenceSeconds);
        (_repentX, _repentZ) = Mover.Now();
        _repentScene = Scene;
        _repentUntil = GameClock.TickCount64 + seconds * 1000L;
        SetKnownProperty("ResipiscenceT", seconds);
        SystemMessage($"Resipiscence: keep still for {ResipiscenceText} and your pink name turns blue. Moving or being attacked stops it.", SystemMessageKind.Prompt);
        Log.Info(Tag, $"{Name} begins Resipiscence");
    }

    /// <summary>Stops a running Resipiscence (a move, an attack, a scene change); why goes to the player when not empty.</summary>
    public void InterruptResipiscence(string why)
    {
        if (!Repenting) return;
        EndResipiscence();
        if (why.Length > 0) SystemMessage($"Resipiscence is interrupted: {why}.", SystemMessageKind.Prompt);
    }

    private void EndResipiscence()
    {
        if (!Repenting) return;
        _repentUntil = 0;
        SetKnownProperty("ResipiscenceT", 0);
    }

    private void TickResipiscence()
    {
        if (!Repenting) return;
        if (Character.Notoriety != Pvp.PinkNotoriety)
        {
            // cleared another way (Confess, decay) or turned red meanwhile
            InterruptResipiscence(Character.Notoriety > Pvp.PinkNotoriety ? "your name is red" : "");
            return;
        }
        if (Scene != _repentScene || Mover == null || Hp <= 0 || Fallen || Imprisoned)
        {
            InterruptResipiscence("");
            return;
        }
        (float x, float z) = Mover.Now();
        if ((x - _repentX) * (x - _repentX) + (z - _repentZ) * (z - _repentZ) > 0.25f)
        {
            InterruptResipiscence("you moved");
            return;
        }
        long left = (_repentUntil - GameClock.TickCount64 + 999) / 1000;
        if (left > 0)
        {
            SetKnownProperty("ResipiscenceT", (int)left);
            return;
        }
        EndResipiscence();
        Character.Notoriety = 0;
        Character.NotorietyClock = 0;
        SetProperty("Notoriety", 0, visibleToOthers: true);
        SystemMessage("Resipiscence is complete: your name is blue again.", SystemMessageKind.System);
        Log.Info(Tag, $"{Name} completes Resipiscence");
        Save();
    }

    // ---------------------------------------------------------------- duels

    public void RequestDuel(string name)
    {
        ClientSession? target = Context.World.FindPlayer(name);
        if (target == null || target == this || target.Scene != Scene || !target.InWorld)
        {
            SystemMessage($"{name} is not here.");
            return;
        }
        if (AtSea || Imprisoned || Scene / 1000 == 1900 || Scene == Pvp.PrisonScene)
        {
            SystemMessage("You cannot duel here.");
            return;
        }
        if (DuelPartner != null || target.DuelPartner != null)
        {
            SystemMessage("One of you is already in a duel.");
            return;
        }
        if (Distance(target) > Pvp.DuelLeash / 2)
        {
            SystemMessage($"{target.Name} is too far away to challenge.");
            return;
        }
        target._duelAskedBy = this;
        target._duelAskedUntil = GameClock.TickCount64 + Pvp.DuelRequestSeconds * 1000L;
        target.Send(UiPackets.ShowQuestionBox($"{Name} challenges you to a duel. Accept?", DuelAnswerCommand + " 1", DuelAnswerCommand + " 0"),
            $"(duel request from {Name})");
        target.SystemMessage($"{Name} challenges you to a duel.", SystemMessageKind.Prompt);
        SystemMessage($"You challenge {target.Name} to a duel.");
        Log.Info(Tag, $"{Name} challenges {target.Name} to a duel");
    }

    public void AnswerDuel(bool accept)
    {
        ClientSession? challenger = _duelAskedBy;
        _duelAskedBy = null;
        if (challenger == null || !challenger.InWorld || GameClock.TickCount64 > _duelAskedUntil || challenger.Scene != Scene)
        {
            SystemMessage("The challenge is no longer open.");
            return;
        }
        if (!accept)
        {
            challenger.SystemMessage($"{Name} declines your duel.");
            return;
        }
        if (DuelPartner != null || challenger.DuelPartner != null) return;
        _duelWith = challenger;
        challenger._duelWith = this;
        long until = GameClock.TickCount64 + Pvp.DuelSeconds * 1000L;
        _duelUntil = challenger._duelUntil = until;
        // an off-hand pistol starts loaded for both
        LoadOffHand();
        challenger.LoadOffHand();
        DrawWeapons();
        challenger.DrawWeapons();
        string text = $"The duel between {challenger.Name} and {Name} begins! ({Pvp.DuelSeconds} seconds)";
        SystemMessage(text, SystemMessageKind.System);
        challenger.SystemMessage(text, SystemMessageKind.System);
        Log.Info(Tag, $"{Name} accepts the duel of {challenger.Name}");
    }

    private void TickDuel()
    {
        ClientSession? partner = _duelWith;
        if (partner == null) return;
        if (partner._duelWith != this || !partner.InWorld || partner.Scene != Scene || AtSea)
        {
            EndDuel(null, "The duel is over: your opponent left.");
            return;
        }
        if (Distance(partner) > Pvp.DuelLeash)
        {
            EndDuel(partner, $"{Name} ran from the duel; {partner.Name} wins.");
            return;
        }
        if (GameClock.TickCount64 > _duelUntil) EndDuel(null, $"Time is up: the duel between {Name} and {partner.Name} is a draw.");
    }

    private void EndDuel(ClientSession? winner, string text)
    {
        ClientSession? partner = _duelWith;
        _duelWith = null;
        SystemMessage(text, SystemMessageKind.System);
        if (partner != null && partner._duelWith == this)
        {
            partner._duelWith = null;
            partner.SystemMessage(text, SystemMessageKind.System);
        }
        if (winner != null) Log.Info(Tag, text);
    }

    private void EndDuelQuietly()
    {
        if (_duelWith is { } partner && partner._duelWith == this) partner._duelWith = null;
        _duelWith = null;
    }

    private float Distance(ClientSession other)
    {
        if (Mover == null || other.Mover == null) return float.MaxValue;
        (float x, float z) = Mover.Now();
        (float ox, float oz) = other.Mover.Now();
        return MathF.Sqrt((ox - x) * (ox - x) + (oz - z) * (oz - z));
    }
}
