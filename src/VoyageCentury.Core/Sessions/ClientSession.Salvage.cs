using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Salvaging wreckage on the High Seas (Soldier96 rc8 WRECK-01: "when you go to a wreckage it enters in the offshore mode,
/// then a music plays and u pick the drops 1 by 1"). A ship that comes alongside Drifters / Wreckage Drifters on the world map
/// no longer breaks them up into the bag at once: when the wreck holds anything, she goes into her own copy of the 0.70
/// open-sea scene (SeaWorld.OpenSea, the offshore-style sea scene the open-sea battles use), where each find floats as its own
/// 0.70 "Goods in Wreck" object (objects/4000198.ini [IDName00004942], 沉船货物 "sunken-ship cargo": crates and barrels, the
/// offshore drifter model). A click sails the ship to a crate and her crew fishes it out when alongside, one at a time
/// (0.70 fun.ini fun18 "Pick Up ... retrieves the lost Characters or the Articles surrounding the Ships" [client]). When the
/// last crate is in, she sails on from the spot where she found the wreck; the Leave button does that at once.
/// Music: no 0.70 sound ini names a salvage cue; the cue is the scene change itself, which starts the open-sea scene's own
/// track (scenes/1900001.ini SOUNDPEACE 1042_1) [client data; estimate that this is what the tester heard]. What a wreck holds
/// is the old roll (treasures.json Rules.Drifters, [estimate]); only how it is picked up changed.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>"Goods in Wreck" (0.70 namelist IDName00004942, objects/4000198.ini).</summary>
    public const string SalvageCrateName = "IDName00004942";
    /// <summary>Its offshore model: 4000198, the crates and barrels (main model 4999996 hidden).</summary>
    public const int SalvageCrateModel = 4000198;
    /// <summary>How close (open-sea scene units) the ship must come to fish a crate out [estimate: about a hull's length].</summary>
    public const float SalvageCrateReach = 18f;

    private int _crateBound;
    private int _crateBoundSerial;

    /// <summary>What the wreck holds, one entry per crate: a telescope by chance, then each map piece on its own.</summary>
    private List<string> RollDrifterFinds(SeaNpcDefinition definition)
    {
        var finds = new List<string>();
        if (Sea.DrifterKindOf(definition) is not { } kind) return finds;
        TreasureRules rules = Treasures.Rules;
        int maxLevel = Math.Clamp(kind.TelescopeMaxLevel, 0, 9);
        if (maxLevel > 0 && Random.Shared.Next(100) < kind.TelescopeChancePercent)
            finds.Add($"IDName{4797 + Random.Shared.Next(1, maxLevel + 1):D8}");
        if (rules.PieceItems.Count > 0 && Random.Shared.Next(100) < Math.Clamp(kind.PieceChancePercent, 0, 100))
        {
            string piece = rules.PieceItems[Random.Shared.Next(rules.PieceItems.Count)];
            int amount = Math.Max(1, Random.Shared.Next(Math.Max(1, kind.PiecesMin), Math.Max(kind.PiecesMin, kind.PiecesMax) + 1));
            for (int i = 0; i < amount; i++) finds.Add(piece);
        }
        return finds;
    }

    /// <summary>Alongside a world-map drifter: into the salvage scene when it holds anything (true), else false (the caller
    /// breaks it up where it floats, as before).</summary>
    private bool EnterSalvage(SeaNpcState ship)
    {
        if (!OnOcean || Mover == null || !Sea.OpenSeaBattlesOn) return false;
        List<string> finds = RollDrifterFinds(ship.Definition);
        if (finds.Count == 0) return false;
        Sea.Sink(ship);
        OpenSeaBattle salvage = Sea.OpenSeaBattleFor(this, salvage: true);
        if (!Sea.EnterOpenSeaBattle(this, salvage)) return true;
        for (int i = 0; i < finds.Count; i++) Sea.SpawnSalvageCrate(salvage, finds[i], i, finds.Count);
        SystemMessage($"You reach the {ship.Definition.Name}: its cargo is strewn over the water. Click each floating crate to fish it out.", SystemMessageKind.System);
        Deed("salvage");
        SeaEvent(ship.Definition.Id, "Salvage", finds.Count);
        Log.Info(Tag, $"{Name} salvages {ship.Definition.Name} ({ship.Definition.Id}): {finds.Count} crate(s) in copy {salvage.Copy.Id}");
        return true;
    }

    /// <summary>A click on a floating crate: fish it out when alongside, else sail to it first (true when it was a crate).</summary>
    private bool OnSalvageCrateClicked(SeaNpcState crate)
    {
        if (!SeaWorld.IsSalvageCrate(crate.Definition) || Mover == null) return false;
        if (crate.Dead || crate.Gone || SeaSunk) return true;
        (float x, float z) = Mover.Now();
        if (SeaDistance(x, z, crate.X, crate.Z) <= SalvageCrateReach)
        {
            PickUpCrate(crate);
            return true;
        }
        MoveTo(crate.X, crate.Z);
        _crateBound = crate.Definition.Id;
        _crateBoundSerial = ++_linkSerial;
        return true;
    }

    /// <summary>Once a second: a ship bound for a crate fishes it out once alongside; a new order cancels.</summary>
    private void TickSalvage()
    {
        TickAutoPickUp();
        if (_crateBound == 0) return;
        SeaNpcState? crate = Sea.Find(_crateBound, Scene, Copy);
        if (_crateBoundSerial != _linkSerial || crate == null || crate.Dead || crate.Gone || Mover == null || SeaSunk)
        {
            _crateBound = 0;
            return;
        }
        (float x, float z) = Mover.Now();
        bool stopped = RouteLegsLeft == 0 && MathF.Abs(x - Mover.DestinationX) < 0.05f && MathF.Abs(z - Mover.DestinationZ) < 0.05f;
        if (SeaDistance(x, z, crate.X, crate.Z) <= SalvageCrateReach + (stopped ? 4f : 0f)) PickUpCrate(crate);
        else if (stopped) _crateBound = 0;
    }

    private void PickUpCrate(SeaNpcState crate)
    {
        _crateBound = 0;
        string item = SeaWorld.SalvageCrateItem(crate.Definition);
        if (item.Length == 0) return;
        if (!HasRoomFor(item) || !ReceiveIntoBag(item, Context.Data.PhotoOf(item), 1, "(salvage crate)"))
        {
            SystemMessage("Your bag is full: make room before you fish out more.", SystemMessageKind.Prompt);
            return;
        }
        Sea.Despawn(crate.Definition.Id);
        SystemMessage($"Your sailors fish out the {crate.Definition.Name}.");
        AnnounceGain(item, 1);
        SeaEvent(crate.Definition.Id, "Salvaged", item);
        Save();
    }
}
