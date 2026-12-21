using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The crew panel of the deck fight (owner request 2026-12-20): every player on the deck gets the units of both sides with
/// their HP, so his client can draw portraits on the right of the screen like the team frames (own side: the captain
/// himself and his sailors; enemy side: the enemy captain and his sailors). Sent as SeaEvent BoardingCrew when anything in it
/// changes (a blow, a heal, a fall, the captain's own HP or SP), checked every combat tick, and once more with "ended" when
/// the fight is decided. Fallen units stay in the list with 0 HP (the client greys them out in place, so the portraits do
/// not jump). A click on an own portrait selects him (TeamTarget, ClientSession.SelectTeammate); a click on an enemy is the
/// same as a click on him on the deck (attack).
/// </summary>
public sealed partial class BoardingDirectory
{
    /// <summary>Kinds of crew panel units: a player captain, a sailor representative, an NPC captain.</summary>
    public const int CrewPlayer = 0, CrewSailor = 1, CrewCaptain = 2;

    /// <summary>One crew panel unit as a viewer sees it: Side 0 = his own side, 1 = the enemy.</summary>
    public readonly record struct CrewUnit(int Id, int Side, int Kind, int Hp, int MaxHp, int Sp, int MaxSp, int Photo)
    {
        public bool Down => Hp <= 0;

        /// <summary>"id,side,kind,hp,maxHp,sp,maxSp,photo" (one word of the BoardingCrew script).</summary>
        public string Row => $"{Id},{Side},{Kind},{Hp},{MaxHp},{Sp},{MaxSp},{Photo}";
    }

    /// <summary>The crew panel of a viewer: his side first (himself, then his sailors in their order), then the enemy (the
    /// captain, then the sailors). Fallen units are kept with 0 HP.</summary>
    public List<CrewUnit> Crew(DeckEncounter encounter, ClientSession viewer)
    {
        DeckSide mine = encounter.Sides.FirstOrDefault(s => s.Player == viewer) ?? encounter.Sides[0];
        var list = new List<CrewUnit>();
        foreach (DeckSide side in new[] { mine, encounter.Other(mine) })
        {
            int relative = side == mine ? 0 : 1;
            if (side.Player is { } player)
                list.Add(new CrewUnit(player.ObjectId, relative, CrewPlayer, side.CaptainDown ? 0 : Math.Max(0, player.Hp), Math.Max(1, player.MaxHp),
                    Math.Max(0, player.Sp), Math.Max(0, player.MaxSp), player.Character.Face));
            if (side.Captain is { } captain) list.Add(Unit(encounter, captain, relative, CrewCaptain));
            foreach (MonsterDefinition sailor in side.Sailors) list.Add(Unit(encounter, sailor, relative, CrewSailor));
        }
        return list;
    }

    private CrewUnit Unit(DeckEncounter encounter, MonsterDefinition actor, int side, int kind)
    {
        MonsterState state = _context.World.Monster(actor, encounter.Deck.Id);
        return new CrewUnit(actor.Id, side, kind, state.Dead ? 0 : Math.Max(0, state.Hp), Math.Max(1, actor.Hp), 0, 0, PhotoOf(actor));
    }

    /// <summary>A deck actor's portrait: the own sailors' 0.70 face portrait (their Photo look), the pirates' own monster
    /// portraits (Pirate Saberer / Swordsman / Sharp Shooter icons).</summary>
    public int PhotoOf(MonsterDefinition actor)
        => LookOf(actor) is { } look && look.TryGetValue("Photo", out object? photo) && photo is int id && id > 0 ? id : MonsterPortraits.Of(actor.Model);

    /// <summary>"BoardingCrew id ended row..." (SeaEvent) to each player on the deck when a unit's HP (or the captain's SP)
    /// changed, or forced (start, end).</summary>
    private void SendCrew(DeckEncounter encounter, bool force = false)
    {
        int copy = encounter.Deck.Id;
        string key = string.Join(",", encounter.Sides.Select(s =>
            (s.Player is { } p ? $"{p.Hp}/{p.MaxHp}/{p.Sp}/{p.MaxSp}/{(s.CaptainDown ? 1 : 0)}" : "")
            + "|" + string.Join("/", s.Sailors.Concat(s.Captain is { } c ? [c] : []).Select(a =>
            {
                MonsterState state = _context.World.Monster(a, copy);
                return state.Dead ? "x" : state.Hp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            })))) + (encounter.Ended ? "e" : "");
        if (!force && key == encounter.LastCrew) return;
        encounter.LastCrew = key;
        foreach (DeckSide side in encounter.Sides)
        {
            if (side.Player is not { InWorld: true } p || p.Scene != DeckScene || p.Copy != copy) continue;
            var args = new List<object> { encounter.Id, encounter.Ended ? 1 : 0 };
            args.AddRange(Crew(encounter, p).Select(u => (object)u.Row));
            p.SeaEvent(encounter.Other(side).Ship?.Definition.Id ?? 0, "BoardingCrew", args.ToArray());
        }
    }
}
