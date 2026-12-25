using System.Globalization;
using OpenVCO.Protocol;

namespace OpenVCO.Client
{
    /// <summary>
    /// The beta client's UI commands as typed calls (all sent as 0x10 text commands, see docs/protocol.md section 9).
    /// Shared by the Unity front-end and bots; nothing here keeps state.
    /// </summary>
    public static class ClientCommands
    {
        private static string I(int value) => value.ToString(CultureInfo.InvariantCulture);

        // ---- items ------------------------------------------------------------------------------------------------

        /// <summary>Left-click a slot ("Select view 0 index"): shop slot -> BuyInfo prompt, trade/warehouse pick.</summary>
        public static void ClickItem(this GameClient c, int view, int index) => c.Command(TextCommands.Select(view, 0, index));

        /// <summary>Right-click a slot ("Select view 2 index"): use a consumable, equip gear, load ammunition.</summary>
        public static void UseItem(this GameClient c, int view, int index) => c.Command(TextCommands.Select(view, 2, index));

        public static void BuyItem(this GameClient c, int view, int index, int count) => c.Command(TextCommands.Buy(view, index, count));

        public static void SellItem(this GameClient c, int shopView, int view, int index, int count) => c.Command(TextCommands.Sell(shopView, view, index, count));

        public static void DiscardItem(this GameClient c, int view, int index) => c.Command("RemoveItem " + I(view) + " " + I(index));
        /// <summary>Destroys pieces of a stack; the server checks that the article is still the one named.</summary>
        public static void DestroyItem(this GameClient c, int view, int index, int amount, string article) => c.Command("RemoveItem " + I(view) + " " + I(index) + " " + I(amount) + " " + article);
        /// <summary>Puts pieces of a stack on the ground.</summary>
        public static void DropItem(this GameClient c, int view, int index, int amount, string article) => c.Command("DropItem " + I(view) + " " + I(index) + " " + I(amount) + " " + article);

        public static void TakeUp(this GameClient c, int view, int index, int count) => c.Command("TakeUp " + I(view) + " " + I(index) + " " + I(count));

        /// <summary>Take off the item worn in an equipment slot (view 4 index).</summary>
        public static void Unequip(this GameClient c, int slot) => c.Command("Unlay " + I(slot));

        public static void RepairItem(this GameClient c, int toolView, int view, int index) => c.Command("Repair " + I(toolView) + " " + I(view) + " " + I(index));

        // ---- shortcut bar -------------------------------------------------------------------------------------------

        /// <summary>Put an entry on the shortcut bar; kind is the source view (1-3 bags) or a skill kind chosen by the UI.</summary>
        public static void AddShortcut(this GameClient c, int slot, int kind, string name) => c.Command("AddShortcut " + I(slot) + " " + I(kind) + " " + name);

        /// <summary>Remove the n-th shortcut (row of the Shortcut table, in slot order).</summary>
        public static void RemoveShortcut(this GameClient c, int row) => c.Command("RemoveShortcut " + I(row));

        public static void SetShortcutPage(this GameClient c, int page) => c.Command("ShortcutPage " + I(page));

        // ---- money ------------------------------------------------------------------------------------------------

        public static void DepositMoney(this GameClient c, int amount) => c.Command("DepositMoney " + I(amount));

        public static void WithdrawMoney(this GameClient c, int amount) => c.Command("EncashMoney " + I(amount));

        public static void SendMoney(this GameClient c, string name, int amount) => c.Command("SendMoney " + name + " " + I(amount));

        // ---- skills -----------------------------------------------------------------------------------------------

        /// <summary>Skill tutor: kind 1 learn, 2 promote, 3 learn special, 4 title, 5 demote, 6 forget special.</summary>
        public static void TutorSkill(this GameClient c, int kind, string key) => c.Command(TextCommands.Skill(kind, key));

        // ---- trade ------------------------------------------------------------------------------------------------

        public static void RequestTrade(this GameClient c, string name) => c.Command("Exchange " + name);

        public static void RequestTrade(this GameClient c, int objectId) => c.Command("Exchange", objectId);

        public static void OfferItem(this GameClient c, int view, int index, int amount) => c.Command("SetExchange " + I(view) + " " + I(index) + " " + I(amount));

        public static void OfferMoney(this GameClient c, int amount) => c.Command("ExchangeMoney " + I(amount));

        public static void LockTrade(this GameClient c, bool locked) => c.Command(locked ? "SureExchange" : "CancelSureExchange");

        public static void ConfirmTrade(this GameClient c) => c.Command("DoExchange");

        public static void CancelTrade(this GameClient c) => c.Command("CancelExchange");

        // ---- team / friends ---------------------------------------------------------------------------------------

        public static void InviteToTeam(this GameClient c, string name) => c.Command("TeamInvite " + name);

        public static void KickFromTeam(this GameClient c, string name) => c.Command("KickOut " + name);

        public static void LeaveTeam(this GameClient c) => c.Command("FallOut");

        public static void AnswerTeamInvite(this GameClient c, bool accept) => c.Command(accept ? "Team 1" : "Team 0");

        public static void AddFriend(this GameClient c, string name, bool blacklist = false) => c.Command("AddFriend " + name + (blacklist ? " 1" : ""));

        public static void RemoveFriend(this GameClient c, string name, bool blacklist = false) => c.Command("RemoveFriend " + name + (blacklist ? " 1" : ""));

        public static void RequestPlayerInfo(this GameClient c, string name) => c.Command(TextCommands.GetPlayerInfo(name));

        // ---- guild ------------------------------------------------------------------------------------------------

        public static void CreateGuild(this GameClient c, string name, int flag, string tenet) => c.Command("CreateCons " + name + " " + I(flag) + " " + tenet);

        public static void JoinGuild(this GameClient c, string guild) => c.Command("JoinCons " + guild);

        public static void QuitGuild(this GameClient c) => c.Command("ConsQuit");

        public static void AnswerGuildApplicant(this GameClient c, string name, bool accept) => c.Command("ProcessConsApply " + name + (accept ? " 1" : " 0"));

        public static void ExpelGuildMember(this GameClient c, string name) => c.Command("ConsFireOut " + name);

        public static void SetGuildTenet(this GameClient c, string tenet) => c.Command("SetConsTenet " + tenet);

        // ---- mail -------------------------------------------------------------------------------------------------

        public static void FetchLetters(this GameClient c) => c.Command("RecvSM");

        public static void KeepLetter(this GameClient c, int id) => c.Command("SaveSM " + I(id));

        public static void DeleteLetter(this GameClient c, int id) => c.Command("RemoveSM " + I(id));

        /// <summary>Send a letter written on a paper item (view/index of the paper; 0 0 when none is needed).</summary>
        public static void SendLetter(this GameClient c, int view, int index, string recipient, string text) =>
            c.Command("SendSM " + I(view) + " " + I(index) + " " + recipient + " " + text);

        public static void SendParcel(this GameClient c, int view, int index, int amount, string recipient, string message) =>
            c.Command("SendItem " + I(view) + " " + I(index) + " " + I(amount) + " " + recipient + " " + message);

        public static void TakeParcel(this GameClient c, int slot, int destinationView) => c.Command("GetRecvItem " + I(slot) + " " + I(destinationView));

        // ---- ships ------------------------------------------------------------------------------------------------

        public static void HireSailors(this GameClient c, int count) => c.Command("BuySailor " + I(count));

        public static void DismissSailors(this GameClient c, int count) => c.Command("FireSailor " + I(count));

        public static void RepairShip(this GameClient c) => c.Command("RepairShip");

        /// <summary>A stack between the bag (views 1..3; 0 = wherever it belongs) and the ship's Equip / Article pages (6 / 7).</summary>
        public static void MoveShipItem(this GameClient c, int fromView, int index, int toView) => c.Command("MoveShipItem " + I(fromView) + " " + I(index) + " " + I(toView));

        public static void RenameShip(this GameClient c, string name) => c.Command("RenameShip " + name);

        public static void BuyShip(this GameClient c, int index, bool flagship, string name) => c.Command("BuyShip " + I(index) + (flagship ? " 1 " : " 0 ") + name);

        public static void ChangeShip(this GameClient c, int index) => c.Command("ChangeShip " + I(index));

        public static void SetSailSpeed(this GameClient c, float fraction) => c.Command("AdjShipSpeed " + fraction.ToString("0.##", CultureInfo.InvariantCulture));

        // ---- quests / session ---------------------------------------------------------------------------------------

        /// <summary>Mark an accepted quest as the watched one (property SeeRw_ListNum).</summary>
        public static void WatchQuest(this GameClient c, int id) => c.Command("SeeRw_ListNum " + I(id));

        public static void AskLogout(this GameClient c) => c.Command(TextCommands.AskLogout);

        public static void CancelLogout(this GameClient c) => c.Command(TextCommands.CancelLogout);

        public static void SearchHere(this GameClient c) => c.Command(TextCommands.Search);
    }
}
