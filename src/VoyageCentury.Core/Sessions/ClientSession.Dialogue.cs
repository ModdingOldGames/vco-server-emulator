using System.Text.RegularExpressions;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    private const int BankStep = 100;
    /// <summary>The menu entry of the account's shared storage (a server feature: 0.70 has none, so no 0.70 label).</summary>
    public const string SharedStorageLabel = "Account storage";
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
        _story = null;
        _sailChoiceNpc = 0;
        CloseCompanyShips();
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
    /// <param name="localNames">The text is already in the session's language (a translated 0.70 text): its item and
    /// skill keys become names in that language too. English text keeps English names, so that the whole sentence is
    /// translated on the way out (Localization/LocalizedPackets) with its names in it.</param>
    public string DialogueText(string text, bool localNames = false)
    {
        if (text.Contains('\\') || text.Contains('\u0003')) text = JournalMarkup.Plain(text);
        return DialogueKey.Replace(text, match =>
        {
            string key = match.Value;
            if (key.StartsWith("IDName", StringComparison.OrdinalIgnoreCase)) return localNames ? NameOfKey(key) : Context.Data.NameOf(key);
            string skill = QuestSkillName(key.ToUpperInvariant());
            return localNames ? Tr(skill) : skill;
        });
    }

    private byte[] NpcMenuPacket(int npc, IEnumerable<(DialogueEntry Type, int Number, string Text)> entries)
        => ChatPackets.NpcDialogue(npc, entries.Select(e => (e.Type, e.Number, DialogueText(e.Text))));

    public void Talk(NpcDefinition npc)
    {
        if (!Events.Visible(npc) || IsHiddenVaultChest(npc))
        {
            ForgetTalk();
            return;
        }
        StopSmoking();
        CloseMenu();
        TalkingTo = npc.Id;
        _rewardLater.Clear();
        _rewardPage = null;
        // tasks just handed in and rewards to choose come before his own page
        if (!NextTalkPage(npc.Id) && !OpenStory(npc.Id) && !TalkOverland(npc)) FirstPage(npc);
    }

    /// <summary>The NPC's own page: his greeting and everything he can do.</summary>
    private void FirstPage(NpcDefinition npc)
    {
        if (npc.Shop?.ContainsKey(ViewId.Shipyard) == true && OpenShipyardMenu(npc.Id)) return;
        TalkingTo = npc.Id;
        // someone who has to be left time says how long still (QuestDefinition.WaitDays)
        string greeting = TooEarly(npc.Id) is { Length: > 0 } early ? "I need more time. " + early : CompanyGreeting(npc.Id) ?? npc.Greeting;
        var entries = new List<(DialogueEntry, int, string)> { (DialogueEntry.Text, 0, greeting) };
        if (IsLairEntrance(npc)) entries.Add((DialogueEntry.Option, PirateLairOption, "Enter the Pirate Lair (Bare-handed Fighting 98)"));
        foreach (NpcOption extra in npc.Extra) entries.Add((DialogueEntry.Option, extra.Option, extra.Text));
        // findings authenticators (Pascal and the port authenticators: IsIdentifier) authenticate discovery records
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
        // a task giver whose menu lacks the option still offers his tasks (the quest marks name him: ClientSession.QuestMarks)
        if (NeedsQuestsOption(npc)) entries.Add((DialogueEntry.Option, QuestsOption, "Do you have work for me?"));
        if (OathKeeper(npc.Id) != null) entries.Add((DialogueEntry.Option, OathOption, "About my oath"));
        OfferOutfitExchange(npc, entries);
        OfferOutfitShops(npc, entries);
        if (npc.Options.Count == 0) entries.Add((DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"));
        foreach (DialogueOption option in npc.Options)
        {
            // bankers (and warehouse keepers) also open the account's shared storage, offered before the farewell
            if (option.Action == DialogueAction.Bye && npc.Options.Any(o => o.Action is DialogueAction.Bank or DialogueAction.Warehouse))
                entries.Add((DialogueEntry.Option, (int)DialogueAction.SharedStorage, SharedStorageLabel));
            entries.Add((DialogueEntry.Option, (int)option.Action, option.Action == DialogueAction.Sail ? "Set sail" : option.Text));
            if (option.Action == DialogueAction.Nobility) OfferCitizenship(npc.Id, entries);
        }
        SendFirstPage(npc, entries, greeting);
    }

    public void ChooseOption(int target, DialogueAction action)
    {
        if (HandleOverlandOption(target, (int)action) || HandleTalkOption(target, (int)action) || HandleStoryOption(target, (int)action)) return;
        if ((int)action == AuthenticateDiscoveriesOption)
        {
            if (Context.Data.Npcs.TryGetValue(target, out NpcDefinition? identifier) && IsIdentifier(identifier)) Authenticate(target);
            return;
        }
        if (HandleExplorationRewards(target, (int)action)) return;
        if (HandleAppraisal(target, (int)action)) return;
        if (HandleTownServiceOption(target, (int)action)) return;
        if (HandleProgressOption(target, (int)action)) return;
        if (ChooseShipyardOption(target, (int)action)) return;
        if (HandleFleetOption(target, (int)action)) return;
        if (HandleCompanyShipOption(target, (int)action)) return;
        if (HandleGuildOption(target, (int)action)) return;
        if (HandleNationality(target, (int)action)) return;
        if (HandleOutfitExchange(target, (int)action) || HandleOutfitShops(target, (int)action)) return;
        if (HandleWarehouseOption(target, (int)action)) return;
        Context.Data.Npcs.TryGetValue(target, out NpcDefinition? npc);
        switch (action)
        {
            case DialogueAction.Stable:
                SendStable();
                break;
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
            case DialogueAction.Nobility:
                ShowNobility(target);
                break;
            case DialogueAction.NobilityApply:
                ApplyForNobility(target);
                ShowNobility(target);
                break;
            case DialogueAction.Trade when npc?.Shop != null:
                OpenShop(npc.Shop, PromisedShelf(npc));
                TellOutfitShelf(npc);
                if (TalkPages) break; // the shop takes the window's place; its page would never be seen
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
            // also without a talk first, from beside him: the autopilot only wants to sail, and a talk hands in the tasks that end with
            // this person. Wreck, provisions, fight and stall are checked when the ship leaves (SailOff, ReadyToSail, SceneLocked).
            case DialogueAction.Sail when npc?.Scene == Scene && (TalkingTo == target || Events.Visible(npc) && InTalkReach(npc.X, npc.Z))
                && npc.Options.Any(option => option.Action == DialogueAction.Sail):
                if (TalkingTo != target) CloseMenu();
                TalkingTo = target;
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
                if (TalkPages) { TalkMenu(target); break; }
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

    /// <summary>The court a ruler NPC holds (rules.json Nobility.Courts), null for any other NPC.</summary>
    public NobleCourt? CourtOf(int npc) => Context.Data.Courts.TryGetValue(npc, out NobleCourt? court) ? court : null;

    /// <summary>The noble title this captain holds now: the one granted at his rank (any ladder), else the name in the ladder
    /// given, or in his own nation's.</summary>
    public string NobleTitle(string? ladder = null)
    {
        NobilityRules rules = Rule.Nobility;
        ladder ??= rules.Ladder(Nation);
        int rank = Character.Rank;
        if (rank <= 0) return rules.RankName(0, ladder);
        var titles = rules.TitlesOfRank(rank).ToHashSet(StringComparer.Ordinal);
        return Character.Titles.LastOrDefault(titles.Contains) ?? rules.Title(rank, ladder);
    }

    /// <summary>
    /// The title dialogue (gnnpc003 301 "Which title would you like to apply for?"). Only the rulers grant titles
    /// (docs/titles-reputation.md); any other NPC with the option (the city Officials) names the rulers of its nation.
    /// </summary>
    public void ShowNobility(int target)
    {
        NobilityRules rules = Rule.Nobility;
        NobleCourt? court = CourtOf(target);
        var entries = new List<(DialogueEntry, int, string)>();
        if (court == null)
        {
            entries.AddRange(CourtDirections().Select(line => (DialogueEntry.Text, 0, line)));
            entries.Add((DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"));
            Send(NpcMenuPacket(target, entries), "(nobility directions)");
            return;
        }
        string ladder = rules.Ladder(court.Nation);
        string held = NobleTitle(ladder);
        int next = Character.Rank + 1;
        if (next > rules.MaxRank)
        {
            // NpcMenuStr NpcTxt00000137 (0.70)
            entries.Add((DialogueEntry.Text, 0, $"You are a {held}. No higher title is open to you for now."));
        }
        else
        {
            string title = rules.Title(next, ladder);
            // whole sentences, one text each: a sentence glued from pieces cannot be translated (word order differs per language)
            entries.Add((DialogueEntry.Text, 0, $"You are a {held} with {Character.Reputation} reputation and {NationAmity(court.Nation)} amity with {court.Nation}."));
            entries.Add((DialogueEntry.Text, 0, rules.RequireAmity
                ? $"The title of {title} asks for {rules.Reputation(next)} reputation, {rules.Amity(next)} amity with {court.Nation} and a fee of {rules.Fee(next):N0} silver coins."
                : $"The title of {title} asks for {rules.Reputation(next)} reputation and a fee of {rules.Fee(next):N0} silver coins."));
            entries.Add((DialogueEntry.Option, (int)DialogueAction.NobilityApply, $"Apply for the title of {title}"));
        }
        entries.Add((DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"));
        Send(NpcMenuPacket(target, entries), "(nobility dialogue)");
    }

    /// <summary>Where this city's nation grants titles [server text; the 0.70 hint is NpcTxt1642/1643 "go to the Governor General Hussein"].</summary>
    private List<string> CourtDirections()
    {
        string nation = NationOfScene(Scene);
        List<NobleCourt> courts = Rule.Nobility.Courts.Where(court => court.Nation == nation).ToList();
        if (courts.Count == 0) courts = Rule.Nobility.Courts.Where(court => court.Nation == Rule.Nobility.HomeNation).ToList();
        if (courts.Count == 0) return ["Titles of nobility are granted by the rulers of the nations."];
        return [$"Titles of nobility are granted by the rulers of the nations, not by this office. Your amity with {courts[0].Nation} decides.",
            .. courts.Select(court => $"Apply to {court.Name} in {court.City}.")];
    }

    /// <summary>Applies for the next title at a ruler (target: the ruler's NPC id): reputation, amity with the ruler's nation, fee.</summary>
    public void ApplyForNobility(int target)
    {
        NobilityRules rules = Rule.Nobility;
        NobleCourt? court = CourtOf(target);
        if (court == null)
        {
            foreach (string line in CourtDirections()) SystemMessage(line);
            return;
        }
        int next = Character.Rank + 1;
        if (next > rules.MaxRank) return;
        if (Character.Reputation < rules.Reputation(next))
        {
            SystemMessage($"Your reputation is too low: {rules.Reputation(next)} is needed.");
            return;
        }
        int amity = NationAmity(court.Nation);
        if (rules.RequireAmity && amity < rules.Amity(next))
        {
            SystemMessage($"Your amity with {court.Nation} is too low: {rules.Amity(next)} is needed, you have {amity}.");
            return;
        }
        if (Money < rules.Fee(next))
        {
            // NpcMenuStr NpcTxt00000139 (0.70)
            SystemMessage($"This title has a fee, and your silver does not cover it ({rules.Fee(next):N0} silver coins).");
            return;
        }
        string title = rules.Title(next, rules.Ladder(court.Nation));
        SetMoney(Money - rules.Fee(next));
        Character.Rank = next;
        SetProperty("Rank", next, visibleToOthers: true);
        GrantTitle(title);
        // NpcMenuStr NpcTxt00000138 (0.70): where the new title is chosen
        SystemMessage("Congratulations on your new Title! You can select your new title from the Society tab on your character screen.", SystemMessageKind.Upgrade);
        Save();
        Log.Info(Tag, $"{Name} is raised to noble rank {next} ({title}) by {court.Name} of {court.Nation}");
    }

    public void Deposit(int amount)
    {
        if (amount <= 0 || amount > Money) return;
        amount = (int)Math.Min(amount, (long)Rule.Economy.SilverCap - Character.Bank);
        if (amount <= 0)
        {
            SystemMessage($"The bank keeps at most {Rule.Economy.SilverCap:N0} silver coins for you.");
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
            SystemMessage($"You can hold at most {Rule.Economy.SilverCap:N0} silver coins.");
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
        // a Deposit task (0.70 755 "deposit at least 1 Silver Coin") shows ready at its giver
        if (Character.Quests.Any(p => QuestBook.TaskOf(p)?.Kind == QuestKind.Deposit)) RefreshQuestMarks();
    }

    /// <summary>
    /// The banker's "Deposit" (0.70 gnnpc006.ini -40061): the bank window (DlgBank: deposit and withdraw any amount, transfer to
    /// another captain), opened by BankMoneyInfo as the C++ reference does; no fixed-step menu. The old Deposit / Withdraw
    /// options (100 a click) still work for older clients but are no longer offered.
    /// </summary>
    private void ShowBank(int target)
    {
        TalkingTo = target;
        Send(ChatPackets.Script(0, "BankMoneyInfo"), "(bank window)");
    }
}
