using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Putting articles down and taking them up (docs/ground-items.md) [design; 0.70 has the object kind, the cursor "can be picked up"
/// and the function "Pick Up", its rules are not known]. The article lies at the captain's feet for everybody in the place.
/// </summary>
public sealed partial class ClientSession
{
    private const string ArticleMoved = "That article is no longer in this slot. Nothing happened.";

    private GroundDirectory Ground => GroundDirectory.Of(Context);
    private int _groundPick;
    private bool _groundWalk;

    /// <summary>A walk to an article on the ground is under way.</summary>
    public bool GroundPickPending => _groundPick != 0;

    public void StopGroundPick() => _groundPick = 0;

    /// <summary>The articles on the ground, to a player who enters the scene.</summary>
    public void SendGroundItems()
    {
        if (AtSea || Copy != 0) return;
        foreach (GroundItem item in Ground.InScene(Scene)) Ground.ShowTo(item, this);
    }

    /// <summary>Why this article cannot be put down here now, or null.</summary>
    private string? DropRefusal(ItemStack stack)
    {
        if (AtSea) return "You cannot put anything down at sea.";
        if (Copy != 0 || Mover == null) return "You cannot put anything down here: this place is gone once you leave it.";
        if (Hp <= 0) return "You cannot do this while you are knocked out.";
        string name = Context.Data.NameOf(stack.Name);
        string type = ItemCatalog.Text(stack.Name, "GoodsType");
        // the recipes and drawings that 0.70 files under "Task" with item type 15 are ordinary ones
        if (type == "Task" && ItemCatalog.Number(stack.Name, "ItemType") != 15) return $"{name} is a quest article and cannot be dropped.";
        if (type == "Logbook") return $"{name} is a discovery logbook and cannot be dropped.";
        if (ItemCatalog.Number(stack.Name, "Binding") == 1) return $"{name} is bound to you and cannot be dropped. You can only destroy it.";
        if (TradeGoods(stack.Name)) return "Trade goods cannot be put down: sell them at a Trader or destroy them.";
        if (stack.Name == ProvisionItem) return $"{name} belongs to your ship's load and cannot be put down.";
        if (Ground.CountOf(Name) >= Ground.Rules.PerCaptain) return $"You already have {Ground.Rules.PerCaptain} articles lying on the ground. Pick some up first.";
        if (Ground.InScene(Scene).Count >= Ground.Rules.PerPlace) return "Too many articles lie on the ground here already.";
        return null;
    }

    /// <summary>"DropItem view slot amount article": puts pieces of a stack down at the captain's feet.</summary>
    public bool DropItem(int view, int index, int amount, string name)
    {
        if (!InWorld || IsBot || view is not (ViewId.BagEquip or ViewId.BagArticle or ViewId.BagItems)) return false;
        if (!OwnSlots(view)!.TryGetValue(index, out ItemStack? item) || item.Name != name || amount < 1 || amount > item.Amount)
        {
            SystemMessage(ArticleMoved, SystemMessageKind.Prompt);
            return false;
        }
        if (DropRefusal(item) is { } why)
        {
            SystemMessage(why, SystemMessageKind.Prompt);
            return false;
        }
        if (SlotPromised(view, index))
        {
            SystemMessage(SlotOffered, SystemMessageKind.Prompt);
            return false;
        }
        if (PetProtected(item)) return false;
        if (PetGoesToo(item, view, index, PetRisk.OnTheGround, () => DropItem(view, index, amount, name))) return false;

        (float x, float z) = FreeGroundSpot();
        ItemStack part = WithReadings(Part(item, amount));
        var lying = new GroundItem
        {
            Number = Random.Shared.NextInt64(1, long.MaxValue), Stack = part, Scene = Scene, X = x, Y = GroundAt(x, z, Height), Z = z,
            Heading = Random.Shared.Next(3600), Dropper = Name,
            Model = Ground.Rules.ModelOf(item.Name, Context.Data.NameOf(item.Name), Character.Role % 2 == 1),
        };
        if (!Ground.Put(lying, Character))
        {
            KeepReadings(part);
            SystemMessage("The article could not be put down. It is still in your bag.", SystemMessageKind.Prompt);
            return false;
        }
        if (Hand != null && _handView == view && _handSlot == index) SetHand(null);
        TakeFrom(view, index, amount, "(put on the ground)");
        RefreshLoad();
        Save();
        PlayPickUp("(puts an article down)");
        SystemMessage($"You put {amount} [{ItemLabel(item.Name)}] on the ground.", SystemMessageKind.Lose);
        Log.Info(Tag, $"{Name} puts {amount} x {item.Name} on the ground in {Scene}");
        return true;
    }

    private void PlayPickUp(string note)
        => PlayAction(Context.Data.Actions.IndexOf(HarvestActionCode) is >= 0 and int pick ? pick : 0, note);

    /// <summary>A step before the captain, to his right: between his feet a flask or a ring would be hidden from himself. Further
    /// round him when something lies there already or nobody can stand there; his feet when nothing else is free.</summary>
    private (float X, float Z) FreeGroundSpot()
    {
        (float x, float z) = Mover!.Now();
        List<GroundItem> lying = Ground.InScene(Scene);
        float right = (Mover.HeadingNow() / 10f + 55f) * MathF.PI / 180f; // headings: 0 = +Z, clockwise
        for (int i = 0; i < 25; i++)
        {
            float angle = right + i * 2.4f, radius = 0.65f + 0.05f * i;
            float px = x + MathF.Sin(angle) * radius, pz = z + MathF.Cos(angle) * radius;
            if (MovementGrid is { } grid && !grid.IsWalkable(px, pz)) continue;
            if (lying.All(item => (item.X - px) * (item.X - px) + (item.Z - pz) * (item.Z - pz) >= 0.5f * 0.5f)) return (px, pz);
        }
        return (x, z);
    }

    /// <summary>Why this captain cannot take the article now, or null.</summary>
    private string? TakeRefusal(GroundItem item)
    {
        string name = Context.Data.NameOf(item.Stack.Name);
        if (Ground.WaitFor(item, Name) is > 0 and int wait)
            return $"This {name} belongs to {item.Dropper}. Anyone may take it in about {Math.Max(1, (wait + 59) / 60)} min.";
        if (HoldRefusal(item.Stack.Name, item.Stack.Amount) is { } full) return full;
        return HasRoomFor(item.Stack.Name, item.Stack.Amount, item.Stack) ? null : PackageFull;
    }

    /// <summary>A click on an article on the ground: walk over and take it.</summary>
    public bool OnGroundItemClicked(int objectId)
    {
        if (!GroundDirectory.IsGroundId(objectId)) return false;
        if (IsBot || AtSea || Copy != 0 || Hp <= 0 || Ground.Find(objectId) is not { } item || item.Scene != Scene) return true;
        StopAutoAttack();
        StopAutoGather();
        StopLootWalk();
        if (TakeRefusal(item) is { } why)
        {
            StopGroundPick();
            SystemMessage(why, SystemMessageKind.Prompt);
            return true;
        }
        _groundPick = objectId;
        _groundWalk = false;
        TickGroundPick();
        return true;
    }

    /// <summary>"Pick Up" of the Command window ashore: the nearest article in reach that he may take.</summary>
    private bool PickUpNearest()
    {
        if (AtSea || Copy != 0 || Mover == null) return false;
        GroundItem? nearest = Ground.InScene(Scene).Where(item => GroundDistance(item) <= Ground.Rules.Reach && Ground.WaitFor(item, Name) == 0).MinBy(GroundDistance);
        return nearest != null && OnGroundItemClicked(nearest.Id);
    }

    private float GroundDistance(GroundItem item)
    {
        (float x, float z) = Mover!.Now();
        return MathF.Sqrt((item.X - x) * (item.X - x) + (item.Z - z) * (item.Z - z));
    }

    /// <summary>Called by the world's combat clock: walk to the clicked article, then take it.</summary>
    public void TickGroundPick()
    {
        if (_groundPick == 0) return;
        if (!InWorld || AtSea || Copy != 0 || Hp <= 0 || Ground.Find(_groundPick) is not { } item || item.Scene != Scene)
        {
            // somebody was quicker, or it is gone
            if (InWorld && !AtSea && Hp > 0) SystemMessage("The article is no longer there.", SystemMessageKind.Prompt);
            StopGroundPick();
            return;
        }
        // close enough to bend down; the full reach counts once the walk ends short of it
        float distance = GroundDistance(item);
        bool standing = RouteLegsLeft == 0 && Mover!.SecondsLeft <= 0f;
        if (distance <= 1f || (_groundWalk && standing && distance <= Ground.Rules.Reach))
        {
            StopGroundPick();
            TakeUp(item);
            return;
        }
        if (_groundWalk)
        {
            if (!standing) return;
            SystemMessage("You cannot get close enough to pick it up.", SystemMessageKind.Prompt);
            StopGroundPick();
            return;
        }
        _groundWalk = true;
        (float x, float z) = Mover!.Now();
        float scale = (distance - 0.6f) / distance;
        MoveTo(x + (item.X - x) * scale, z + (item.Z - z) * scale);
    }

    private void TakeUp(GroundItem item)
    {
        if (TakeRefusal(item) is { } why)
        {
            SystemMessage(why, SystemMessageKind.Prompt);
            return;
        }
        ItemStack stack = item.Stack;
        if (!ReceiveIntoBag(stack.Name, stack.Photo, stack.Amount, "(taken from the ground)", stack.Clone())) return;
        Ground.Take(item, Character);
        PlayPickUp("(picks an article up)");
        AnnounceGain(stack.Name, stack.Amount);
        RefreshLoad();
        Save();
        Log.Info(Tag, $"{Name} takes {item.Dropper}'s {stack.Amount} x {stack.Name} from the ground in {Scene}");
    }
}
