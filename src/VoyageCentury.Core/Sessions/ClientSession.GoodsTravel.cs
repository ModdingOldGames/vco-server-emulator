using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Goods bought from a Trader reach another city only by ship [server]: "Return home" and the pet's Sense are refused while
/// some lie in the cabin. A captain without another way out (an instance, a place that no way leads from to a harbour) is
/// never held back.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>A stack of trade goods bought from a Trader: only those know what they cost. Gathered, looted, crafted and
    /// quest goods have no cost, and no purchase is ever booked at 0 (<see cref="MixedCost"/>).</summary>
    public bool Bought(ItemStack stack) => stack.Cost > 0 && TradeGoods(stack.Name);

    public bool BoughtGoodsAboard => Cargo.Values.Any(Bought);

    /// <summary>Average cost of two stacks put together. Never 0 when one of them was bought: a few bought crates among many
    /// gathered ones stay bought goods.</summary>
    private static int MixedCost(int cost, int amount, int otherCost, int otherAmount)
    {
        if (cost <= 0 && otherCost <= 0) return 0;
        return (int)Math.Max(1, ((long)cost * amount + (long)otherCost * otherAmount) / Math.Max(1, amount + otherAmount));
    }

    /// <summary>The cabin slot more of an article goes to: a stack of the same origin (bought or not), else a free slot, else
    /// the other stack of the article; 0 = no room. Found goods (ItemStack.Found) share a slot with found ones only.</summary>
    private int CabinSlotFor(string name, bool bought, bool found)
    {
        int same = Cargo.Where(pair => pair.Value.Name == name && pair.Value.Found == found && pair.Value.Cost > 0 == bought).Select(pair => pair.Key).DefaultIfEmpty(0).Min();
        if (same != 0) return same;
        int free = FreeSlot(Cargo, ViewId.CargoSlots);
        return free != 0 ? free : Cargo.Where(pair => pair.Value.Name == name && pair.Value.Found == found).Select(pair => pair.Key).DefaultIfEmpty(0).Min();
    }

    /// <summary>True (and said) when bought goods keep the captain from a journey without the ship to <paramref name="scene"/>.
    /// Within the same city nothing is carried anywhere.</summary>
    private bool GoodsForbidJourney(int scene)
    {
        if (!BoughtGoodsAboard || Gameplay.SamePort(scene, Scene)) return false;
        SystemMessage("You can't travel this way with trade goods aboard. Sell them or sail.", SystemMessageKind.Prompt);
        return true;
    }

    /// <summary>"Return home" (GoHome): to the start city, unless bought goods are aboard. From an arena anybody comes out where he
    /// went in, from an instance such a captain; where no way leads to a harbour he may go home with them.</summary>
    public void ReturnHome()
    {
        if (ArenaDirectory.Of(Context).LeaveForWayIn(this)) return;
        // from an expedition one goes home to its Waymaster, in the city one set out from, whatever is aboard; in the middle of a fight the old way out stays
        if (Overland.Of(this) is { Fight.Length: 0 })
        {
            OverlandEnds("early", travel: true);
            return;
        }
        int home = Context.Settings.World.StartScene;
        if (BoughtGoodsAboard && !AtSea && !OnBoardingDeck)
        {
            if (InstanceDirectory.Of(Context).Leave(this)) return;
            if (!HarbourWithinReach())
            {
                Log.Info(Tag, $"{Name} goes home with goods aboard: no way from scene {Scene} to a harbour");
                ForceLand = false;
                Travel(home);
                return;
            }
        }
        if (GoodsForbidJourney(home)) return;
        ForceLand = false;
        Travel(home);
    }

    /// <summary>A way leads on foot from where the captain stands to a Docker or a berth: through the links he may pass now
    /// (fee and key in hand), from his own spot in this scene and from door to door in the next ones.</summary>
    public bool HarbourWithinReach()
    {
        if (Mover == null) return false;
        (float x, float z) = Mover.Now();
        NavGrid? grid = MovementGrid;
        bool Walks(float tx, float tz) => grid == null || grid.FindPath(x, z, tx, tz) != null;
        bool Open(SceneLink link) => link.TargetScene > 0 && link.Instance.Length == 0 && Context.Data.Scenes.Exists(link.TargetScene)
            && Money >= FeeOf(link) && (link.RequiredItem.Length == 0 || OwnedAnywhere(link.RequiredItem) > 0);
        bool Harbour(int scene) => Dockers(scene).Any() || Links.InScene(scene).Any(Berth);
        bool Berth(SceneLink link) => Open(link) && (link.Sail || Context.Data.Scenes.IsSea(link.TargetScene));
        IEnumerable<NpcDefinition> Dockers(int scene) => Context.Data.Npcs.Values.Where(npc => npc.Scene == scene
            && npc.Options.Any(option => option.Action == DialogueAction.Sail));

        if (Dockers(Scene).Any(npc => Walks(npc.X, npc.Z)) || Links.InScene(Scene).Any(link => Berth(link) && Walks(link.X, link.Z))) return true;
        var seen = new HashSet<int> { Scene };
        var next = new Queue<int>();
        foreach (SceneLink link in Links.InScene(Scene).Where(link => Open(link) && !seen.Contains(link.TargetScene)))
            if (Walks(link.X, link.Z) && seen.Add(link.TargetScene)) next.Enqueue(link.TargetScene);
        while (next.Count > 0)
        {
            int scene = next.Dequeue();
            if (Harbour(scene)) return true;
            foreach (SceneLink link in Links.InScene(scene).Where(Open))
                if (seen.Add(link.TargetScene)) next.Enqueue(link.TargetScene);
        }
        return false;
    }
}
