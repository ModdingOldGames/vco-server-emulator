using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// Walk up to an NPC of the current scene, click it and wait for its dialogue. Tick until Done (dialogue open, see
    /// <see cref="Dialogue"/>) or Failed. Then <see cref="Choose(BotContext, int)"/> an option, e.g. Trade to open the shop.
    /// </summary>
    public sealed class NpcVisit
    {
        private int _stage;
        private double _clickedAt;
        private double _dialogueBefore;
        private int _clicks;
        private bool _backed;
        private GameClient? _client;

        public NpcVisit(int npcId) => NpcId = npcId;

        public int NpcId { get; }
        public NpcDialogueMessage? Dialogue { get; private set; }

        public BehaviourResult Tick(BotContext c)
        {
            Entity? npc = c.World.Find(NpcId);
            if (npc == null) return BehaviourResult.Failed;
            switch (_stage)
            {
                case 0:
                {
                    (float x, float z) = npc.PositionAt(GameClient.Now);
                    c.Nav.GoTo(x, z, 2.2f);
                    _stage = 1;
                    return BehaviourResult.Running;
                }
                case 1:
                {
                    NavStatus status = c.Nav.Update();
                    if (status == NavStatus.Failed && c.See.DistanceTo(npc) > 6f) return BehaviourResult.Failed;
                    if (status == NavStatus.Arrived || status == NavStatus.Failed || c.See.DistanceTo(npc) <= 2.6f)
                    {
                        if (c.See.IsMoving) c.Client.Stop();
                        _dialogueBefore = c.See.LastDialogueAt;
                        c.Client.Interact(npc);
                        _clickedAt = c.Time;
                        _clicks++;
                        _stage = 2;
                    }
                    return BehaviourResult.Running;
                }
                default:
                {
                    NpcDialogueMessage? dialogue = c.World.Dialogue;
                    if (c.See.LastDialogueAt > _dialogueBefore && dialogue != null && dialogue.ObjectId == NpcId)
                    {
                        Dialogue = dialogue;
                        _client = c.Client;
                        return BehaviourResult.Done;
                    }
                    if (c.Time - _clickedAt > 4)
                    {
                        if (_clicks >= 3) return BehaviourResult.Failed;
                        _stage = 0;
                    }
                    return BehaviourResult.Running;
                }
            }
        }

        public bool Offers(DialogueAction action) => Dialogue != null && Dialogue.Entries.Any(e => e.Type == DialogueEntry.Option && e.Number == (int)action);

        /// <summary>The number of the first option whose English text contains the words (case-insensitive), or 0.</summary>
        public int OptionContaining(string words)
        {
            if (Dialogue == null) return 0;
            foreach (DialogueLine line in Dialogue.Entries)
                if (line.Type == DialogueEntry.Option && (_client?.English(line.Text) ?? line.Text).IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0) return line.Number;
            return 0;
        }

        /// <summary>"Back" to a person's own menu (server ClientSession.TalkMenuOption). It answers nothing.</summary>
        public const int BackOption = 694;
        /// <summary>"Go on" or "Later" (server ClientSession.TalkNextOption). Never chosen here: the next task may be offered behind it.</summary>
        public const int GoOnOption = 695;

        /// <summary>From a page that comes before his own menu (a task that ended with him, a reward to choose) to that menu, once: Tick
        /// waits for it. Nothing is accepted or chosen for the player. False when this is no such page.</summary>
        public bool ToMenu(BotContext c)
        {
            if (Dialogue == null || _backed || !Offers((DialogueAction)BackOption) && !Offers((DialogueAction)GoOnOption)) return false;
            _backed = true;
            _dialogueBefore = c.See.LastDialogueAt;
            _clickedAt = c.Time;
            Dialogue = null;
            c.Client.ChooseOption(NpcId, BackOption);
            return true;
        }

        public void Choose(BotContext c, int option)
        {
            c.Client.ChooseOption(NpcId, option);
        }

        public void Choose(BotContext c, DialogueAction option) => Choose(c, (int)option);
    }

    /// <summary>Shop helpers: what the open shop shows, buying and selling by item key.</summary>
    public static class Shopping
    {
        /// <summary>Shelf views an NPC shop can open (equipment, items, shipyard, trade goods, materials, provisions).</summary>
        public static readonly int[] ShelfViews = { ViewId.ShopEquip, ViewId.ShopItem, ViewId.Shipyard, ViewId.TradeGoods, ViewId.ShopMaterial, ViewId.Provision, YardAmmunition };

        /// <summary>The shipyard window's ammunition shelf (server SeaPackets.YardAmmunitionView), sold by the lot into the magazine.</summary>
        public const int YardAmmunition = 20;

        public static IEnumerable<ItemSlot> Shelves(BotContext c) => ShelfViews.SelectMany(view => c.See.Items(view));

        public static bool AnyShelfOpen(BotContext c) => ShelfViews.Any(view => c.World.View(view) != null);

        public static int OpenShelf(BotContext c) => ShelfViews.FirstOrDefault(view => c.World.View(view) != null);

        public static ItemSlot? Find(BotContext c, string item) => Shelves(c).FirstOrDefault(slot => slot.Name == item);

        /// <summary>Price of an item on the open shelves, 0 when not offered.</summary>
        public static int Price(BotContext c, string item) => Find(c, item)?.Cost ?? 0;

        /// <summary>Asks to buy up to count of an item from the open shop; returns the count asked for (0 = not offered or unaffordable).</summary>
        public static int Buy(BotContext c, string item, int count)
        {
            ItemSlot? slot = Find(c, item);
            if (slot == null || count <= 0) return 0;
            int price = Math.Max(1, slot.Cost);
            count = Math.Min(count, c.See.Money / price);
            if (count <= 0) return 0;
            count = Math.Min(count, 99);
            c.Client.Command(TextCommands.Buy(slot.View, slot.Index, count));
            c.Stats.ItemsBought += count;
            return count;
        }

        /// <summary>Sells a stack to the open shop (the shop's ShowPrice tells whether it buys it).</summary>
        public static bool Sell(BotContext c, ItemSlot item, int? count = null)
        {
            int shelf = OpenShelf(c);
            if (shelf == 0 || item.ShowPrice <= 0) return false;
            int amount = Math.Min(item.Amount, count ?? item.Amount);
            c.Client.Command(TextCommands.Sell(shelf, item.View, item.Index, amount));
            c.Stats.ItemsSold += amount;
            return true;
        }
    }
}
