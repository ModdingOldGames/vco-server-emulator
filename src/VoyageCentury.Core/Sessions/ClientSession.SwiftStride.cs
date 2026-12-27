using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Swift Stride: ours, not 0.70 (owner's decision 2026-12-26; docs/design/swift-stride.md). Every character can switch it on
/// and off on land, with no cost and no cooldown: the run goes from 4 to 8 m/s (twice the base run; a faster speed potion
/// counts instead, the two do not add). It ends the moment a fight begins (<see cref="InFight"/>) and can be switched on again
/// as soon as the fight is over. It does nothing at sea (the state is kept for the next landfall), and it is switched off on
/// a boarding deck and in an arena match. Doors, scene changes, talking and trading keep it, and it is saved
/// with the character (CharacterRecord.SwiftStride): one that was on at logout is on again at the next login.
/// The client hears the state as the script feed "<see cref="SwiftStrideFeed"/> 1|0" (a property would need a row in
/// data/game/properties.json, the 0.70 table).
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>Script feed the client shows the state from (the status icon, the screen effect).</summary>
    public const string SwiftStrideFeed = "SwiftStride";

    /// <summary>Swift Stride runs at this multiple of the base run speed (WorldSettings.RunSpeed, 4 m/s).</summary>
    public const float SwiftStrideFactor = 2f;

    public const string SwiftStrideFightText = "You are in a fight.";
    public const string SwiftStrideNotHereText = "Swift Stride cannot be used here.";

    /// <summary>Switched on (it may still do nothing: at sea, see <see cref="SwiftStrideApplies"/>).</summary>
    public bool SwiftStride => Character.SwiftStride;

    /// <summary>Swift Stride changes the run now: on, on land, not on a boarding deck or in an arena match.</summary>
    public bool SwiftStrideApplies => SwiftStride && InWorld && !AtSea && !SwiftStrideBarred;

    private bool SwiftStrideBarred => OnBoardingDeck || ArenaDirectory.Of(Context).MatchOf(this) != null;

    /// <summary>
    /// In a fight, with no timer (unlike <see cref="InCombat"/>, which holds 8 s after the last blow): he attacks something
    /// (auto-attack), a monster has him or his pet as its target, another player's auto-attack is on him, or his pet fights.
    /// A monster lets go beyond its reach (CombatRuleSet.MonsterReach) or out of sight, so the fight ends then.
    /// </summary>
    public bool InFight
        => InWorld && !AtSea && (AutoAttackTarget != 0 || _petTarget != null || _petPlayerTarget != null || Context.World.SetUpon(this));

    /// <summary>The switch (command SwiftStride [1|0]; the skill window, the F-bar, Ctrl+D and a right-click on the status icon).</summary>
    public void ToggleSwiftStride(bool? on = null)
    {
        bool want = on ?? !SwiftStride;
        if (want && !SwiftStride)
        {
            string refusal = Hp <= 0 ? "" : !AtSea && SwiftStrideBarred ? SwiftStrideNotHereText : InFight ? SwiftStrideFightText : "";
            if (Hp <= 0 || refusal.Length > 0)
            {
                if (refusal.Length > 0) SystemMessage(refusal, SystemMessageKind.Prompt);
                SendSwiftStride(); // the client switched at once on the key press: tell it back
                return;
            }
        }
        SetSwiftStride(want);
    }

    /// <summary>A fight began: Swift Stride ends at once (the client shows the line and fades the effect out).</summary>
    public void SwiftStrideFightBegins()
    {
        if (!SwiftStride) return;
        SetSwiftStride(false);
        SystemMessage(SwiftStrideFightText, SystemMessageKind.Prompt);
    }

    /// <summary>Once a second (TickSecond): a fight that began without a blow (a pet, another player's auto-attack), a boarding
    /// deck or an arena match switch it off.</summary>
    private void TickSwiftStride()
    {
        if (!SwiftStride || AtSea) return;
        if (SwiftStrideBarred) SetSwiftStride(false);
        else if (InFight) SwiftStrideFightBegins();
    }

    private void SetSwiftStride(bool on)
    {
        if (on == SwiftStride)
        {
            SendSwiftStride();
            return;
        }
        Character.SwiftStride = on;
        SendSwiftStride();
        RunOnAtNewSpeed();
    }

    /// <summary>Tells the client the state: on every scene entry (login, doors, scene changes) and on every change.</summary>
    private void SendSwiftStride()
    {
        if (!InWorld) return;
        Send(ChatPackets.Script(0, SwiftStrideFeed + (SwiftStride ? " 1" : " 0")), "(swift stride)");
    }

    /// <summary>A run under way goes on from where he is at the new speed: the whole route is planned again to its end, so the
    /// client and the others see the speed change at once (movement is the server's, there is no speed check to pull him back).</summary>
    private void RunOnAtNewSpeed()
    {
        if (!InWorld || AtSea || Mover == null || Walking || Resting) return;
        if (Mover.SecondsLeft <= 0f && RouteLegsLeft == 0) return;
        (float x, float z) = RouteEnd;
        MoveTo(x, z);
    }
}
