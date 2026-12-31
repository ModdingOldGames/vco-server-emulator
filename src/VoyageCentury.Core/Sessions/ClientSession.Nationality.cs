using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Changing the nation at a ruler (docs/titles-reputation.md "Changing nation"): he takes a captain in as a citizen of his
/// country, once the captain has read what it costs him, with his own numbers, and has said yes twice. The rules are in
/// <see cref="Nations"/>; what others see (Society tab, captain's info, guild list) follows from the CountryName property.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>"Become a citizen of ..." on a ruler's first page; the first yes; the second.</summary>
    public const int CitizenOption = 696, CitizenConsiderOption = 697, CitizenConfirmOption = 698;

    /// <summary>The ruler whose warning this captain has read, and how far he got: 1 the warning, 2 the last question.</summary>
    private (int Npc, int Step) _citizenAsked;

    /// <summary>The nation this captain belongs to.</summary>
    public string Nation => Nations.NationOf(Character, Rule.Nobility);

    /// <summary>The offer on a ruler's first page; not from the nation one belongs to already.</summary>
    private void OfferCitizenship(int npc, List<(DialogueEntry, int, string)> entries)
    {
        _citizenAsked = default;
        if (CourtOf(npc) is { } court && court.Nation != Nation) entries.Add((DialogueEntry.Option, CitizenOption, $"Become a citizen of {court.Nation}"));
    }

    private bool HandleNationality(int target, int option)
    {
        if (option is not (CitizenOption or CitizenConsiderOption or CitizenConfirmOption)) return false;
        if (CourtOf(target) is not { } court || TalkingTo != target || !Context.Data.Npcs.TryGetValue(target, out NpcDefinition? npc) || npc.Scene != Scene || !InTalkReach(npc.X, npc.Z))
        {
            CloseMenu();
            return true;
        }
        int read = _citizenAsked.Npc == target ? _citizenAsked.Step : 0;
        if (option == CitizenConfirmOption && read == 2) BecomeCitizen(target, court);
        else if (option == CitizenConsiderOption && read >= 1) AskCitizenAgain(target, court);
        else ShowCitizenship(target, court);
        return true;
    }

    /// <summary>What the change costs and what stays, before anything else can be answered.</summary>
    private void ShowCitizenship(int target, NobleCourt court)
    {
        NobilityRules rules = Rule.Nobility;
        string old = Nation;
        if (old == court.Nation)
        {
            TalkMenu(target);
            return;
        }
        _citizenAsked = (target, 1);
        CitizenRefusal refusal = Nations.MayJoin(Character, court.Nation, Money, rules);
        string ladder = rules.Ladder(court.Nation), held = NobleTitle(), first = rules.RankName(0, ladder);
        List<string> lost = Nations.NobleTitles(Character, rules);
        int amity = NationAmity(old), arms = TitledArms();
        string speech = $"So you want to leave {old} and become a citizen of {court.Nation}? Read first what it costs you.";
        string warning = $"What you lose does not come back, not even if you return to {old} one day.";
        string keeps = $"You keep your reputation ({Character.Reputation}), your skill titles, skills, tasks, ships, guild and colony, and your amity with every other nation.";
        string again = $"You start again as a {first}: every title of {court.Nation} asks for its reputation, amity and fee anew.";
        string why = refusal switch
        {
            CitizenRefusal.Amity => "too little amity",
            CitizenRefusal.Silver => "too little silver",
            _ when InCombat || Hp <= 0 => "not during a fight",
            _ when StallOpen || Trading => "finish your trade first",
            _ when WornTitled().Length > 0 => "take off what needs your title",
            _ => "",
        };
        var page = new TalkPage
        {
            Npc = target, Kind = "services", Speech = speech, FactsTitle = "What it costs you", Warning = warning,
            Facts =
            [
                new("Rank lost", Character.Rank > 0 ? held : "-"), new("Titles lost", $"{lost.Count}"),
                new("Amity lost", $"{Math.Max(0, amity)}"), new("Fee", $"{Silver(rules.CitizenFee)} silver"),
            ],
            Answers = [new(CitizenConsiderOption, Why: why)],
        };
        int need = rules.CitizenAmity(court.Nation);
        if (refusal == CitizenRefusal.Amity) page.Needs.Add(new($"Amity with {court.Nation}", NationAmity(court.Nation), need, false));
        if (Money < rules.CitizenFee) page.Needs.Add(new("Silver", Money, rules.CitizenFee, false));
        if (lost.Count > 0) page.Notes.Add($"Titles you lose: {string.Join(", ", lost)}.");
        string worn = WornTitled();
        if (worn.Length > 0) page.Notes.Add($"You wear the {worn}, which asks for a noble title. Take it off first.");
        if (arms > 0) page.Notes.Add($"Articles in your bag that ask for a noble title: {arms}. You can use them again once you hold that title in the new country.");
        page.Notes.Add(keeps);
        page.Notes.Add(again);

        var entries = new List<(DialogueEntry, int, string)>
        {
            (DialogueEntry.Text, 0, speech),
            (DialogueEntry.Text, 0, $"You lose your noble rank ({held}), noble titles: {lost.Count}, amity with {old}: {Math.Max(0, amity)}. The fee is {rules.CitizenFee:N0} silver coins."),
            (DialogueEntry.Text, 0, warning),
        };
        if (worn.Length > 0) entries.Add((DialogueEntry.Text, 0, $"You wear the {worn}, which asks for a noble title. Take it off first."));
        if (refusal == CitizenRefusal.Amity) entries.Add((DialogueEntry.Text, 0, $"Your amity with {court.Nation} is too low: {need} is needed, you have {NationAmity(court.Nation)}."));
        // the first answer is always the one that changes nothing
        entries.Add((DialogueEntry.Option, TalkMenuOption, $"No, I stay a citizen of {old}"));
        entries.Add((DialogueEntry.Option, CitizenConsiderOption, $"Yes, I want to belong to {court.Nation}"));
        SendTalk(page, entries, "(citizenship: the price)");
    }

    /// <summary>The second question. Its yes is not where the first one was, so that pressing a key twice changes nothing.</summary>
    private void AskCitizenAgain(int target, NobleCourt court)
    {
        NobilityRules rules = Rule.Nobility;
        if (!MayBecomeCitizen(court.Nation))
        {
            ShowCitizenship(target, court);
            return;
        }
        _citizenAsked = (target, 2);
        string old = Nation;
        string speech = $"Are you sure? You leave {old} for {court.Nation}. Your rank ({NobleTitle()}) and your amity with {old} ({NationAmity(old)}) are lost for good.";
        SendTalk(new TalkPage { Npc = target, Kind = "services", Back = CitizenOption, Speech = speech, Answers = [new(CitizenConfirmOption, Note: $"{Silver(rules.CitizenFee)} silver")] },
        [
            (DialogueEntry.Text, 0, speech),
            (DialogueEntry.Option, TalkMenuOption, $"No, I stay a citizen of {old}"),
            (DialogueEntry.Option, CitizenOption, "Let me read it once more"),
            (DialogueEntry.Option, CitizenConfirmOption, $"Yes, make me a citizen of {court.Nation}"),
        ], "(citizenship: are you sure)");
    }

    private void BecomeCitizen(int target, NobleCourt court)
    {
        NobilityRules rules = Rule.Nobility;
        if (!MayBecomeCitizen(court.Nation))
        {
            ShowCitizenship(target, court);
            return;
        }
        _citizenAsked = default;
        string old = Nation, held = NobleTitle(), worn = Character.Title;
        int amity = NationAmity(old);
        SetMoney(Money - rules.CitizenFee);
        List<string> lost = Nations.ChangeNation(Character, court.Nation, rules);
        SetProperty("Rank", Character.Rank, visibleToOthers: true);
        SetProperty("CountryName", Nation, visibleToOthers: true);
        if (Character.Title != worn) SetProperty("Title", Character.Title, visibleToOthers: true);
        SendTable(GameTables.TitleList, Character.Titles.Select(title => new object[] { title }));
        SendCountryAmity();
        GuildDirectory.Known(this);
        SystemMessage($"You are now a citizen of {court.Nation}. {court.Name} grants its titles, from the first one on.", SystemMessageKind.Upgrade);
        Save();
        Log.Info(Tag, $"{Name} leaves {old} for {court.Nation}: rank {held} and {lost.Count} title(s) gone ({string.Join(", ", lost)}), amity with {old} {amity} -> {NationAmity(old)}, fee {rules.CitizenFee}");
        TalkMenu(target);
    }

    /// <summary>Whether the change can happen now: the rules, no fight or trade, and nothing worn that needs the title (as before a
    /// skill reset, GearHolds).</summary>
    private bool MayBecomeCitizen(string nation)
        => Nations.MayJoin(Character, nation, Money, Rule.Nobility) == CitizenRefusal.None && !InCombat && Hp > 0 && !StallOpen && !Trading && WornTitled().Length == 0;

    /// <summary>Articles in the bag that only a noble title lets this captain put on.</summary>
    private int TitledArms() => Bags.GetValueOrDefault(ViewId.BagEquip)?.Values.Count(stack => ItemCatalog.Number(stack.Name, "NeedRank") > 0) ?? 0;

    /// <summary>A worn article that asks for a noble title, "" for none.</summary>
    private string WornTitled()
        => Character.Bags?.GetValueOrDefault(ViewId.Equipped)?.Values.FirstOrDefault(stack => ItemCatalog.Number(stack.Name, "NeedRank") > 0) is { } worn ? Context.Data.NameOf(worn.Name) : "";
}
