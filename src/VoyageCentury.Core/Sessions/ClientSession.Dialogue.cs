using System.Text.RegularExpressions;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    private const int BankStep = 100;
    private int _sailChoiceNpc;

    /// <summary>
    /// Closes the NPC menu the client has open: the CloseMenu script closes the dialogue window and the windows opened from it,
    /// and the shop, warehouse and shipyard shelves are deleted (as the C++ reference does). Sent when another NPC is
    /// talked to, on Goodbye and before every scene change, so no menu, shop or stale shelf survives into the next one.
    /// </summary>
    public void CloseMenu()
    {
        bool open = TalkingTo != 0 || ShopOpen || WarehouseOpen || ShipyardOpen;
        TalkingTo = 0;
        _sailChoiceNpc = 0;
        if (!open || !InWorld) return;
        Send(ChatPackets.CloseMenu(), "(close menu)");
        CloseShop();
        CloseWarehouse();
        CloseShipyard();
    }

    private static readonly Regex DialogueKey = new(
        @"\b(?:(?:SKILL|US)_[A-Z0-9_]+|IDName[A-Z_]*\d+|SHIP_MOVE)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Keep identifiers in quest state and protocol commands. Only translate
    // display strings, including dynamically assembled NPC replies and options.
    public string DialogueText(string text)
    {
        if (text.Contains('\\') || text.Contains('\u0003')) text = JournalMarkup.Plain(text);
        return DialogueKey.Replace(text, match =>
        {
            string key = match.Value;
            if (key.StartsWith("IDName", StringComparison.OrdinalIgnoreCase)) return Context.Data.NameOf(key);
            return QuestSkillName(key.ToUpperInvariant());
        });
    }

    private byte[] NpcMenuPacket(int npc, IEnumerable<(DialogueEntry Type, int Number, string Text)> entries)
        => ChatPackets.NpcDialogue(npc, entries.Select(e => (e.Type, e.Number, DialogueText(e.Text))));

    public void Talk(NpcDefinition npc)
    {
        if (!Events.Visible(npc) || IsHiddenVaultChest(npc)) return;
        CloseMenu();
        if (npc.Shop?.ContainsKey(ViewId.Shipyard) == true && OpenShipyardMenu(npc.Id)) return;
        TalkingTo = npc.Id;
        var entries = new List<(DialogueEntry, int, string)> { (DialogueEntry.Text, 0, npc.Greeting) };
        if (IsLairEntrance(npc)) entries.Add((DialogueEntry.Option, PirateLairOption, "Enter the Pirate Lair (Bare-handed Fighting 98)"));
        foreach (NpcOption extra in npc.Extra) entries.Add((DialogueEntry.Option, extra.Option, extra.Text));
        // identifiers (tavern keepers, adventurer alliance masters) authenticate discovery records (ClientSession.Discovery)
        if (IsIdentifier(npc) && npc.Extra.All(option => option.Option != AuthenticateDiscoveriesOption))
            entries.Add((DialogueEntry.Option, AuthenticateDiscoveriesOption, "Findings Authentication"));
        if (IsIdentifier(npc))
            entries.Add((DialogueEntry.Option, SelectProof, "Choose individual proof"));
        if (ExplorationAgent(npc))
            entries.Add((DialogueEntry.Option, ExplorationRewards, "Exploration rewards"));
        // 0.70 Dockers keep the docked ships (gnnpc001.ini -40001 "Dock"); the shipyard's fleet menu opens the same dock
        if (npc.Options.Any(option => option.Action == DialogueAction.Sail))
        {
            entries.Add((DialogueEntry.Option, FleetOption.DockerDock, "Dock"));
            // A wreck can wash up at an island with no shipyard. Use the existing repair
            // confirmation, prices and emergency patch for captains who cannot pay in full.
            if (!AtSea && ShipHull <= Sea.Data.Rules.SunkDurability)
                entries.Add((DialogueEntry.Option, ShipyardOption.Repair, "Repair wreck before sailing"));
        }
        if (npc.Options.Count == 0) entries.Add((DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"));
        foreach (DialogueOption option in npc.Options)
        {
            // bankers (and warehouse keepers) also open the account's shared storage, offered before the farewell
            if (option.Action == DialogueAction.Bye && npc.Options.Any(o => o.Action is DialogueAction.Bank or DialogueAction.Warehouse))
                entries.Add((DialogueEntry.Option, (int)DialogueAction.SharedStorage, "Shared storage (all your characters)"));
            entries.Add((DialogueEntry.Option, (int)option.Action, option.Action == DialogueAction.Sail ? "Set sail" : option.Text));
        }
        Send(NpcMenuPacket(npc.Id, entries), "(npc dialogue)");
    }

    public void ChooseOption(int target, DialogueAction action)
    {
        if ((int)action == AuthenticateDiscoveriesOption)
        {
            if (Context.Data.Npcs.TryGetValue(target, out NpcDefinition? identifier) && IsIdentifier(identifier)) Authenticate(target);
            return;
        }
        if (HandleExplorationRewards(target, (int)action)) return;
        if (HandleAppraisal(target, (int)action)) return;
        if (HandleProgressOption(target, (int)action)) return;
        if (ChooseShipyardOption(target, (int)action)) return;
        if (HandleFleetOption(target, (int)action)) return;
        if (HandleGuildOption(target, (int)action)) return;
        Context.Data.Npcs.TryGetValue(target, out NpcDefinition? npc);
        switch (action)
        {
            case DialogueAction.Mail:
                OpenParcelDesk();
                break;
            case DialogueAction.Collect:
                ReceiveMail();
                break;
            case DialogueAction.Warehouse:
                OpenWarehouse(target);
                break;
            case DialogueAction.SharedStorage:
                OpenWarehouse(target, shared: true);
                break;
            case DialogueAction.WarehouseExpand:
                ExpandWarehouse();
                OpenWarehouse(target);
                break;
            case DialogueAction.Nobility:
                ShowNobility(target);
                break;
            case DialogueAction.NobilityApply:
                ApplyForNobility();
                ShowNobility(target);
                break;
            case DialogueAction.Trade when npc?.Shop != null:
                OpenShop(npc.Shop);
                Send(NpcMenuPacket(target,
                [
                    (DialogueEntry.Text, 0, npc.Shop.ContainsKey(ViewId.TradeGoods)
                        ? "Click my goods to buy them for your cabin. Click the goods in your cabin to sell them."
                        : "Click an item to buy it. Press Sell, then click one of yours."),
                    (DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"),
                ]), "(npc dialogue)");
                break;
            case DialogueAction.Bank:
                ShowBank(target);
                break;
            case DialogueAction.Deposit:
                Deposit(BankStep);
                ShowBank(target);
                break;
            case DialogueAction.Withdraw:
                Withdraw(BankStep);
                ShowBank(target);
                break;
            case DialogueAction.Sail when npc?.Scene == Scene && TalkingTo == target
                && npc.Options.Any(option => option.Action == DialogueAction.Sail):
                ShowSailChoices(target);
                break;
            case DialogueAction.SailHighSea:
            case DialogueAction.SailOffshore:
                if (TalkingTo == target && _sailChoiceNpc == target && !AtSea)
                {
                    _sailChoiceNpc = 0;
                    if (action == DialogueAction.SailOffshore) SailOff();
                    else if (HighSeaDeparture() is { } departure && !StallOpen && !SceneLocked() && ReadyToSail())
                    {
                        Character.LastPort = Scene;
                        UseLink(departure);
                    }
                }
                break;
            case DialogueAction.Bye:
                CloseMenu();
                break;
            default:
                CloseShop();
                CloseWarehouse();
                Send(NpcMenuPacket(target, [(DialogueEntry.Text, 0, $"Fair winds, {Name}.")]), "(npc dialogue)");
                break;
        }
    }

    private SceneLink? HighSeaDeparture()
    {
        int departureScene = Links.SailFrom(Scene)?.TargetScene ?? Scene;
        return Links.InScene(departureScene).FirstOrDefault(link => !link.Sail
            && SeaWorld.IsOceanScene(link.TargetScene) && Context.Data.Scenes.Exists(link.TargetScene));
    }

    private void ShowSailChoices(int npcId)
    {
        var entries = new List<(DialogueEntry, int, string)> { (DialogueEntry.Text, 0, "Where would you like to sail?") };
        if (HighSeaDeparture() != null) entries.Add((DialogueEntry.Option, (int)DialogueAction.SailHighSea, "High Sea"));
        if (Links.SailFrom(Scene) != null) entries.Add((DialogueEntry.Option, (int)DialogueAction.SailOffshore, "Offshore"));
        if (entries.Count == 1)
        {
            SailOff();
            return;
        }
        entries.Add((DialogueEntry.Option, (int)DialogueAction.Bye, "Cancel"));
        _sailChoiceNpc = npcId;
        Send(NpcMenuPacket(npcId, entries), "(sail destinations)");
    }

    /// <summary>The faction whose titles this city's official grants (rules.json Nobility.FactionGroups, by scene group).</summary>
    private string NobilityFaction()
        => Rule.Nobility.FactionGroups.FirstOrDefault(pair => pair.Value.Contains(Scene / 1000)).Key ?? "European";

    public void ShowNobility(int target)
    {
        NobilityRules rules = Rule.Nobility;
        int next = Character.Rank + 1;
        string faction = NobilityFaction();
        string held = Character.Rank > 0 && Character.Rank <= rules.Titles.Count ? rules.Title(Character.Rank, faction) : "Commoner";
        var entries = new List<(DialogueEntry, int, string)>();
        if (next > rules.Titles.Count)
        {
            // NpcMenuStr NpcTxt00000137 (0.70)
            entries.Add((DialogueEntry.Text, 0, $"You are a {held}. There is no other higher-Level Title that you can apply for now."));
        }
        else
        {
            entries.Add((DialogueEntry.Text, 0, $"You are a {held} with {Character.Reputation} reputation and {Character.Amity} amity. "
                + $"The title of {rules.Title(next, faction)} asks for {rules.Reputation(next)} reputation"
                + (rules.RequireAmity ? $", {rules.Amity(next)} amity" : "") + $" and a fee of {rules.Fee(next)} silver coins."));
            entries.Add((DialogueEntry.Option, (int)DialogueAction.NobilityApply, $"Apply for the title of {rules.Title(next, faction)}"));
        }
        entries.Add((DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"));
        Send(NpcMenuPacket(target, entries), "(nobility dialogue)");
    }

    public void ApplyForNobility()
    {
        NobilityRules rules = Rule.Nobility;
        int next = Character.Rank + 1;
        if (next > rules.Titles.Count) return;
        if (Character.Reputation < rules.Reputation(next))
        {
            SystemMessage($"Your reputation is too low: {rules.Reputation(next)} is needed.");
            return;
        }
        if (rules.RequireAmity && Character.Amity < rules.Amity(next))
        {
            SystemMessage($"Your amity with this country is too low: {rules.Amity(next)} is needed.");
            return;
        }
        if (Money < rules.Fee(next))
        {
            // NpcMenuStr NpcTxt00000139 (0.70)
            SystemMessage($"I cannot promote you if you don't have enough money to pay for the title application ({rules.Fee(next)} silver coins).");
            return;
        }
        SetMoney(Money - rules.Fee(next));
        Character.Rank = next;
        SetProperty("Rank", next, visibleToOthers: true);
        GrantTitle(rules.Title(next, NobilityFaction()));
        // NpcMenuStr NpcTxt00000138 (0.70): where the new title is chosen
        SystemMessage("Congratulations on your new Title! You can select your new title from the Society tab on your character screen.", SystemMessageKind.Upgrade);
        Save();
        Log.Info(Tag, $"{Name} is raised to noble rank {next}");
    }

    public void Deposit(int amount)
    {
        if (amount <= 0 || amount > Money) return;
        amount = (int)Math.Min(amount, (long)Rule.Economy.SilverCap - Character.Bank);
        if (amount <= 0)
        {
            SystemMessage($"The bank keeps at most {Rule.Economy.SilverCap} silver coins for you.");
            return;
        }
        Character.Bank += amount;
        SetMoney(Money - amount);
        BankChanged($"deposits {amount}");
    }

    public void Withdraw(int amount)
    {
        if (amount <= 0 || amount > Character.Bank) return;
        amount = (int)Math.Min(amount, (long)Rule.Economy.SilverCap - Money);
        if (amount <= 0)
        {
            SystemMessage($"You can hold at most {Rule.Economy.SilverCap} silver coins.");
            return;
        }
        Character.Bank -= amount;
        SetMoney(Money + amount);
        BankChanged($"withdraws {amount}");
    }

    private void BankChanged(string what)
    {
        Save();
        SetProperty("BankMoney", Character.Bank);
        Log.Info(Tag, $"{Name} {what} (bank {Character.Bank}, carried {Money})");
    }

    private void ShowBank(int target)
        => Send(NpcMenuPacket(target,
        [
            (DialogueEntry.Text, 0, $"You have {Character.Bank} gold in the bank and carry {Money}."),
            (DialogueEntry.Option, (int)DialogueAction.Deposit, $"Deposit {BankStep}"),
            (DialogueEntry.Option, (int)DialogueAction.Withdraw, $"Withdraw {BankStep}"),
            (DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"),
        ]), "(npc dialogue)");
}
