using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Friendly support on the boarding deck (owner request 2026-12-19): the captain's own sailor representatives are allies.
/// They show the friendly cursor (SelectState FriendlySelectState) instead of the attack one, a click selects them (target
/// frame, Alt plate with the HP bar, their buff rows), and the doctor's support stunts (ClientSession.PartySupport: First
/// Aid, Quick Heal, Group Healing, Shield, Purify; Basic dressing with a medicine cabinet) work on them as on teammates:
/// heals with the green floater, buffs with their rows on the target frame, durations that tick, and everything ends with
/// the fight. Healed sailors come home with fewer wounded (Casualties). The enemy's actors are never valid targets, and no
/// side can hurt its own actors (Friendly). Potions stay the drinker's own: 0.70 has no item use on another character.
/// </summary>
public sealed partial class BoardingDirectory
{
    /// <summary>MouseShape.ini has no section for 28, so the 0.70 client draws MOUSE.INI state 28 (default1.tga, the plain arrow)
    /// over it: pickable (1..32) without the attack cursor.</summary>
    public const int FriendlySelectState = 28;

    private sealed class SailorBuff
    {
        public required BuffDefinition Definition { get; init; }
        public long Ends { get; set; }
        public int Age { get; set; }
        public int HealingPerSecond { get; set; }
        public int Shield { get; set; }
        public int Absorbed { get; set; }
        public Dictionary<string, int>? Effects { get; set; }
        public int Effect(string stat) => Effects?.GetValueOrDefault(stat) ?? Definition.Effect(stat);
    }

    private readonly Dictionary<int, Dictionary<string, SailorBuff>> _sailorBuffs = [];
    private long _supportTickAt;

    /// <summary>A deck actor on this player's side, or on the side of a captain he is teamed with.</summary>
    private bool AlliedWith(ClientSession session, MonsterDefinition monster)
        => _actors.TryGetValue(monster.Id, out var actor) && actor.Side.Player is { } captain
           && (captain == session || (captain.Team != null && captain.Team == session.Team));

    /// <summary>The SelectState a viewer gets for a monster: the friendly arrow over his own side's sailors, else hostile.</summary>
    public int SelectStateFor(ClientSession viewer, MonsterDefinition monster)
        => IsDeckSailor(monster) && AlliedWith(viewer, monster) ? FriendlySelectState : ClientSession.HostileSelectState;

    /// <summary>A living sailor representative of the session's own side in his deck copy, or null.</summary>
    public MonsterDefinition? AllySailor(ClientSession session, int id)
    {
        if (!_context.Data.Monsters.TryGetValue(id, out MonsterDefinition? monster)) return null;
        if (!_actors.TryGetValue(id, out var actor) || actor.Captain || actor.Encounter.Ended) return null;
        if (!AlliedWith(session, monster) || session.Scene != DeckScene || session.Copy != actor.Encounter.Deck.Id) return null;
        return _context.World.Monster(monster, actor.Encounter.Deck.Id).Dead ? null : monster;
    }

    private MonsterState StateOf(MonsterDefinition sailor) => _context.World.Monster(sailor, _actors[sailor.Id].Encounter.Deck.Id);

    public (float X, float Z) PositionOf(MonsterDefinition sailor) { MonsterState s = StateOf(sailor); return (s.X, s.Z); }

    public bool Hurt(MonsterDefinition sailor) => StateOf(sailor).Hp < sailor.Hp;

    public int HpPercent(MonsterDefinition sailor) => 100 * StateOf(sailor).Hp / Math.Max(1, sailor.Hp);

    /// <summary>The session's living own-side sailors within reach of (x, z).</summary>
    public List<MonsterDefinition> AllySailorsNear(ClientSession session, float x, float z, float reach)
    {
        if (EncounterOf(session) is not { Ended: false } encounter) return [];
        var list = new List<MonsterDefinition>();
        foreach (DeckSide side in encounter.Sides)
            foreach (MonsterDefinition sailor in side.Sailors)
            {
                if (AllySailor(session, sailor.Id) == null) continue;
                MonsterState s = _context.World.Monster(sailor, encounter.Deck.Id);
                if ((s.X - x) * (s.X - x) + (s.Z - z) * (s.Z - z) <= reach * reach) list.Add(sailor);
            }
        return list;
    }

    /// <summary>Heals a sailor representative: HP (up to his own), the green floater and the new bar for the deck. The HP actually
    /// given back.</summary>
    public int HealSailor(MonsterDefinition sailor, int amount)
    {
        if (amount <= 0 || !_actors.TryGetValue(sailor.Id, out var actor)) return 0;
        MonsterState state = _context.World.Monster(sailor, actor.Encounter.Deck.Id);
        if (state.Dead) return 0;
        int healed = Math.Min(amount, sailor.Hp - state.Hp);
        if (healed <= 0) return 0;
        state.Hp += healed;
        ToDeck(actor.Encounter, ChatPackets.FloatingText(sailor.Id, $"+{healed}", ClientSession.HealColour), "(deck sailor healed)");
        ToDeck(actor.Encounter, ScenePackets.ObjectProperties(sailor.Id, new PropertyBag { ["HP"] = state.Hp, ["RatioHP"] = 100 * state.Hp / Math.Max(1, sailor.Hp) }), "(deck hp)");
        return healed;
    }

    /// <summary>Puts a buff on a sailor representative (a support stunt's): replaces the same buff, shows its row to the deck.</summary>
    public bool BuffSailor(MonsterDefinition sailor, string key, int seconds, Dictionary<string, int>? effects = null, int heal = 0, int shieldPercent = 100)
    {
        if (!_actors.TryGetValue(sailor.Id, out var actor) || _context.Data.Buffs.Find(key) is not { } definition) return false;
        if (!_sailorBuffs.TryGetValue(sailor.Id, out var buffs)) _sailorBuffs[sailor.Id] = buffs = new(StringComparer.OrdinalIgnoreCase);
        bool replace = buffs.ContainsKey(key);
        var buff = new SailorBuff
        {
            Definition = definition,
            Ends = Now + Math.Max(1, seconds) * 1000L,
            HealingPerSecond = heal,
            Effects = effects,
            Shield = definition.Effect("Shield") * shieldPercent / 100,
        };
        buffs[key] = buff;
        if (replace) ToDeck(actor.Encounter, ChatPackets.Script(sailor.Id, ClientSession.DeckBuffRemoveRow(key)), "(deck sailor buff off)");
        ToDeck(actor.Encounter, ChatPackets.Script(sailor.Id, ClientSession.DeckBuffRow(key, seconds)), $"(deck sailor buff {key})");
        return true;
    }

    public bool SailorHasBuff(MonsterDefinition sailor, string key) => _sailorBuffs.TryGetValue(sailor.Id, out var buffs) && buffs.ContainsKey(key);

    /// <summary>Purify on a sailor: the first of his weakenings goes.</summary>
    public bool DispelSailor(MonsterDefinition sailor)
    {
        MonsterState state = StateOf(sailor);
        string? first = state.Weakened.Keys.FirstOrDefault();
        if (first == null) return false;
        state.Weakened.Remove(first);
        return true;
    }

    private void RemoveSailorBuff(DeckEncounter encounter, MonsterDefinition sailor, string key)
    {
        if (!_sailorBuffs.TryGetValue(sailor.Id, out var buffs) || !buffs.Remove(key)) return;
        ToDeck(encounter, ChatPackets.Script(sailor.Id, ClientSession.DeckBuffRemoveRow(key)), "(deck sailor buff off)");
    }

    /// <summary>The selected sailor's buff rows for a client that asked (csBuffTable).</summary>
    public void SendBuffTable(ClientSession session, MonsterDefinition sailor)
    {
        session.Send(ChatPackets.Script(sailor.Id, $"ct {ClientSession.BuffTable}"), "(deck sailor buffs cleared)");
        if (!_sailorBuffs.TryGetValue(sailor.Id, out var buffs)) return;
        foreach (SailorBuff buff in buffs.Values)
            session.Send(ChatPackets.Script(sailor.Id, ClientSession.DeckBuffRow(buff.Definition.Key, (int)Math.Max(1, (buff.Ends - Now) / 1000))), "(deck sailor buff)");
    }

    /// <summary>A blow's attack and the target's defence with the sailors' buffs (AttackPercent / DefencePercent effects), and the
    /// damage left after a Shield buff took its share.</summary>
    private int BuffedDamage(DeckEncounter encounter, MonsterDefinition attacker, MonsterDefinition target)
    {
        CombatRuleSet combat = _context.Data.Rules.Combat;
        int attack = attacker.Attack * (100 + BuffSum(attacker, "AttackPercent")) / 100 + BuffSum(attacker, "Attack");
        int defence = target.Defence * (100 + BuffSum(target, "DefencePercent")) / 100 + BuffSum(target, "Defence");
        int dealt = CombatRules.Damage(combat, Math.Max(1, attack), Math.Max(0, defence));
        if (!_sailorBuffs.TryGetValue(target.Id, out var buffs)) return dealt;
        foreach (SailorBuff shield in buffs.Values.Where(b => b.Shield > 0).ToList())
        {
            if (dealt <= 0) break;
            int absorb = Math.Min(dealt, shield.Shield - shield.Absorbed);
            shield.Absorbed += absorb;
            dealt -= absorb;
            if (shield.Absorbed >= shield.Shield) RemoveSailorBuff(encounter, target, shield.Definition.Key);
        }
        return dealt;
    }

    private int BuffSum(MonsterDefinition actor, string stat)
        => _sailorBuffs.TryGetValue(actor.Id, out var buffs) ? buffs.Values.Sum(b => b.Effect(stat)) : 0;

    /// <summary>Once a second: heal-over-time (as a player's: the first 15 s of the buff) and the end of expired buffs.</summary>
    private void TickSupport(long now)
    {
        if (now < _supportTickAt) return;
        _supportTickAt = now + 1000;
        foreach ((int id, Dictionary<string, SailorBuff> buffs) in _sailorBuffs.ToList())
        {
            if (!_actors.TryGetValue(id, out var actor) || !_context.Data.Monsters.TryGetValue(id, out MonsterDefinition? sailor))
            {
                _sailorBuffs.Remove(id);
                continue;
            }
            foreach (SailorBuff buff in buffs.Values.ToList())
            {
                buff.Age++;
                if (buff.HealingPerSecond > 0 && buff.Age <= 15) HealSailor(sailor, buff.HealingPerSecond);
                if (now >= buff.Ends || _context.World.Monster(sailor, actor.Encounter.Deck.Id).Dead)
                    RemoveSailorBuff(actor.Encounter, sailor, buff.Definition.Key);
            }
        }
    }

    /// <summary>The fight is over: every buff on its actors ends (rows taken off the clients still on deck).</summary>
    private void EndSupport(DeckEncounter encounter)
    {
        foreach (DeckSide side in encounter.Sides)
            foreach (MonsterDefinition sailor in side.Sailors)
                if (_sailorBuffs.TryGetValue(sailor.Id, out var buffs))
                    foreach (string key in buffs.Keys.ToList()) RemoveSailorBuff(encounter, sailor, key);
    }

    /// <summary>
    /// The crew a side lost on deck, by its representatives: a fallen one's whole share (KilledPercent of it dead, the rest
    /// wounded), a standing one the share of his missing HP (wounded only, rounded down). So a sailor healed back to full
    /// brings his men home whole.
    /// </summary>
    public (int Lost, int Killed) Casualties(DeckEncounter encounter, DeckSide side)
    {
        int fallen = 0, hurt = 0;
        for (int i = 0; i < side.Sailors.Count && i < side.Shares.Count; i++)
        {
            MonsterDefinition rep = side.Sailors[i];
            MonsterState state = _context.World.Monster(rep, encounter.Deck.Id);
            if (state.Dead) fallen += side.Shares[i];
            else if (state.Hp < rep.Hp) hurt += side.Shares[i] * (rep.Hp - Math.Max(0, state.Hp)) / Math.Max(1, rep.Hp);
        }
        return (fallen + hurt, fallen * Math.Clamp(Rules.KilledPercent, 0, 100) / 100);
    }

    /// <summary>A bot captain with the doctor's stunts patches up his worst-hurt sailor (below half HP) before he fights on.</summary>
    private bool BotSupport(DeckEncounter encounter, DeckSide side, ClientSession bot)
    {
        if (bot.Mover == null) return false;
        (float x, float z) = bot.Mover.Now();
        MonsterDefinition? worst = AllySailorsNear(bot, x, z, 15f).Where(s => HpPercent(s) < 50).OrderBy(HpPercent).FirstOrDefault();
        return worst != null && bot.DeckBotHeal(worst);
    }
}
