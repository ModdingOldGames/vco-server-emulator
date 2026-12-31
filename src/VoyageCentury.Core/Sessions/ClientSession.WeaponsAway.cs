using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Putting the weapons away with Z: ours, not 0.70 (owner's request 2026-12-27; docs/design/sheathing.md). One-handed weapons go to
/// the hip across from their hand, two-handed ones to the back. It is a look only: an own blow, shot or fighting skill draws at once
/// and is neither later nor weaker. After a fight the weapons stay in hand until Z. Being hit draws nothing. Gathering takes the
/// tool in hand for the work and gives it back about <see cref="WorkSeconds"/> s after the last piece, without touching the choice.
/// Everybody sees the state in the property <see cref="WeaponsAwayProperty"/>, sent only when it changes; the 0.70 client does not
/// know it and shows the weapons in hand. ActionSet stays the weapon's own (the cursor and gathering read it).
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>The sum of 1 (put away) and 2 (the main weapon needs both hands).</summary>
    public const string WeaponsAwayProperty = "WeaponsAway";

    /// <summary>The tool stays in hand this long after the last piece of work [estimate, coordinator 2026-12-27].</summary>
    public const int WorkSeconds = 4;

    /// <summary>A bot keeps its weapons in hand this long after its last own blow [estimate].</summary>
    private const int BotDrawnSeconds = 8;

    private long _toolOutUntil, _botDrawnUntil;

    /// <summary>What everybody sees: the choice, unless a tool is at work.</summary>
    public bool WeaponsAway => !ToolAtWork && (IsBot ? BotPutsAway : Character.WeaponsAway);

    private bool ToolAtWork => GameClock.TickCount64 < _toolOutUntil && HeldTool() != null;

    /// <summary>Bots loiter, sit and trade in settled towns with their weapons put away and carry them in hand outside.</summary>
    private bool BotPutsAway
        => AutoAttackTarget == 0 && GameClock.TickCount64 >= _botDrawnUntil && !InCombat && DuelPartner == null && !OnBoardingDeck
            && ArenaDirectory.Of(Context).MatchOf(this) == null && TownLife.Settled(Context, Scene);

    /// <summary>The key (command WeaponsAway [1|0]). The client shows it at once; the answer is the last word.</summary>
    public void PutWeaponsAway(bool? away = null)
    {
        if (!InWorld) return;
        if (Hp > 0 && !AtSea)
        {
            Character.WeaponsAway = away ?? !Character.WeaponsAway;
            _toolOutUntil = 0;
        }
        ShowWeaponsAway(answer: true);
    }

    /// <summary>An own blow, shot or fighting skill, the start of a duel, an arena round or a boarding: in hand, and they stay there.</summary>
    public void DrawWeapons()
    {
        Character.WeaponsAway = false;
        if (IsBot) _botDrawnUntil = GameClock.TickCount64 + BotDrawnSeconds * 1000L;
        ShowWeaponsAway();
    }

    /// <summary>The tool is at work: in hand now and for a few seconds more.</summary>
    private void TakeToolInHand()
    {
        _toolOutUntil = GameClock.TickCount64 + WorkSeconds * 1000L;
        ShowWeaponsAway();
    }

    /// <summary>Sends the state when it changed: on a scene entry, a weapon change, a draw and once a second (bots, the end of work).</summary>
    private void ShowWeaponsAway(bool answer = false)
    {
        if (!InWorld || !PropertyTable.Has(WeaponsAwayProperty)) return;
        if (AtSea && !answer) return; // nobody sees them there: the next landfall shows the state
        int state = (WeaponsAway ? 1 : 0) + (MainWeaponTwoHanded ? 2 : 0);
        if (Properties.Int(WeaponsAwayProperty, -1) != state) SetProperty(WeaponsAwayProperty, state, visibleToOthers: true);
        else if (answer) SetProperty(WeaponsAwayProperty, state); // the client switched at once on the key press: tell it back
    }

    private bool MainWeaponTwoHanded => WornGear?.GetValueOrDefault(1) is { } main && TwoHanded(main.Name);
}
