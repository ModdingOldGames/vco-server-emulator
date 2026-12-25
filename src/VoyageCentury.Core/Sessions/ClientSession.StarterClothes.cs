using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The starter clothes as an article (Data.StarterClothes): handed to every real player once, worn at once when nothing else
/// is, else into the Equipment page. With that page full it waits, dressed as before, until a cell is free.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>The clothes cell of the paperdoll (GearClass 2).</summary>
    private const int ClothesCell = 2;

    private bool _clothesNews;

    /// <summary>At login, before the views are sent. A new character starts in them without a word.</summary>
    private void SettleStarterClothes(bool newCharacter)
    {
        if (GiveStarterClothes() is (0, _)) return;
        _clothesNews = !newCharacter;
    }

    /// <summary>After any change of the bag (Save): a character whose Equipment page was full gets them now.</summary>
    private void GiveWaitingStarterClothes()
    {
        if (Character is not { HasStarterClothes: false } || !InWorld || GiveStarterClothes() is not (var view and > 0, var slot)) return;
        Send(ViewPackets.AddItem(view, slot, ItemProperties(GearSlots(view)[slot], slot)), "(starter clothes)");
        PriceOwnItem(view, slot);
        RefreshAppearance();
        _clothesNews = true;
        AnnounceStarterClothes();
    }

    /// <summary>Puts the article on the character or into the bag and marks the record; the cell it went to, view 0 when it was
    /// not due or nothing was free.</summary>
    private (int View, int Slot) GiveStarterClothes()
    {
        if (!Persistent || IsBot || Character.HasStarterClothes) return default;
        string article = StarterClothes.For(Character);
        if (ItemCatalog.Find(article) == null) return default; // beta 1.21
        bool wear = !StarterClothes.Dressed(Character) && !Bags[ViewId.Equipped].ContainsKey(ClothesCell);
        int view = wear ? ViewId.Equipped : ViewId.BagEquip, slot = wear ? ClothesCell : FreeSlotIn(view);
        if (slot == 0) return default;
        GearSlots(view)[slot] = new ItemStack { Name = article, Photo = Context.Data.PhotoOf(article), Amount = 1 };
        Character.HasStarterClothes = true;
        Log.Info(Tag, $"{Name} receives the starter clothes {article} ({(wear ? "worn" : "in the bag")})");
        return (view, slot);
    }

    private void AnnounceStarterClothes()
    {
        if (!_clothesNews) return;
        _clothesNews = false;
        SystemMessage("Your starter clothes are an article of their own now: you can take them off, store them and put them on again. If you lose them, any tailor sells them.", SystemMessageKind.Upgrade);
    }
}
