using System.Text.Json;
using System.Numerics;
using OpenVCO.Formats.I18n;
using OpenVCO.Formats.Scenes;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>An overland expedition from the captain's side: the Waymaster, the talks at a stop, the Packmaster (docs/design/expeditions.md).</summary>
public sealed partial class ClientSession
{
    /// <summary>Answers of these talks; two sets that take turns, so that a late click on the last page chooses nothing on this one.</summary>
    public const int FirstOverlandOption = 19000, OverlandAnswers = 12;

    private OverlandDirectory Overland => OverlandDirectory.Of(Context);

    private List<(TalkAnswer Shown, Action Does)> _overlandAnswers = [];
    private int _overlandTurn, _overlandNpc;
    /// <summary>Where he stood when a thing was shown to him that nobody speaks for; null = he talks with somebody.</summary>
    private (float X, float Z)? _overlandHere;

    /// <summary>What a condition of a stop asks for: words learned on the run, words kept for good, finished quests; "&" joins, "!" turns round.</summary>
    public bool OverlandKnows(string when)
        => when.Split('&').All(word => word.StartsWith('!') ? !Knows(word[1..]) : Knows(word));

    private bool Knows(string word) => word.Length == 0 || Character.Overland?.Said.Contains(word) == true || Remembered(word);

    // ---------------------------------------------------------------- pages

    /// <summary>A little less than the client's NpcFinder.TalkDistance: a page of somebody farther off belongs to the place one stands at.</summary>
    private const float PageReach = 2.4f;

    /// <summary>A click on somebody of an expedition. False = he is none.</summary>
    private bool TalkOverland(NpcDefinition npc)
    {
        if (IsBot) return false;
        OverlandBook book = Overland.Book;
        if (book.Waymasters.TryGetValue(npc.Id, out OverlandTrip? trip)) { WaymasterPage(npc, trip); return true; }
        if (!book.People.TryGetValue(npc.Id, out var who)) return false;
        if (Overland.At(this) is not { } live || live.Holder != this || live.Stop.Key != who.Stop || !Near(npc, PageReach + 0.8f)) return true; // from afar the client shows no page, so none is read
        OverlandRun run = live.Run;
        if (who.Person == "pack" && !run.Settled && live.Fight.Length == 0 && live.Stop.Unanswered(run.Pages, OverlandKnows, run.Rolled.ContainsKey) is { Length: > 0 } told) OverlandPageOf(live, told);
        else if (who.Person == "pack") PackmasterPage(live);
        else if (live.Stop.People.Find(p => p.Id == who.Person) is { } person) OverlandPageOf(live, live.Stop.PageNow(person.Id, person.Page, run.Pages, OverlandKnows, run.Rolled.ContainsKey));
        return true;
    }

    /// <summary>A text of the road for this player: translated as a whole, or clean English. <paramref name="whole"/> = the page it stands on
    /// has its translation.</summary>
    public string RoadText(string english, bool whole = true)
        => English || english.Length == 0 || whole && Text.Exact(english) != null ? english : Translator.AsItIs + english;

    /// <summary>The same with the speaker before it.</summary>
    public string RoadSaid(string who, string english) => English || Text.Exact(english) != null ? $"{who}: {english}" : $"{Translator.AsItIs}{who}: {english}";

    /// <summary>Everything one can hear and answer on a page is translated: otherwise the whole page is English.</summary>
    private bool WholePage(OverlandPage page)
        => English || page.Instead.Select(i => i.Says).Append(page.Says).Concat(page.Answers.Select(a => a.Text)).All(t => t.Length == 0 || Text.Exact(t) != null);

    private void ShowOverland(int npc, string heading, string says, List<(TalkAnswer Shown, Action Does)> answers, string warning = "", List<TalkFact>? facts = null, bool here = false)
    {
        _overlandTurn ^= 1;
        _overlandNpc = npc;
        _overlandHere = here && Mover != null ? Mover.Now() : null;
        TalkingTo = npc;
        int first = FirstOverlandOption + _overlandTurn * OverlandAnswers;
        _overlandAnswers = answers.Take(OverlandAnswers).Select((a, i) => (a.Shown with { Number = first + i }, a.Does)).ToList();
        var entries = new List<(DialogueEntry, int, string)> { (DialogueEntry.Text, 0, says) };
        foreach ((TalkAnswer shown, _) in _overlandAnswers)
            entries.Add((DialogueEntry.Option, shown.Number, TalkPages || shown.Note.Length == 0 && shown.Why.Length == 0 ? shown.Text : shown.Why.Length == 0 && shown.Note[0] == Translator.AsItIs
                // the note is finished in his language: so must the words before it be
                ? $"{Translator.AsItIs}{(shown.Text.StartsWith(Translator.AsItIs) ? shown.Text[1..] : Tr(shown.Text))} ({shown.Note[1..].Replace("\n", ". ")})"
                // two texts in one line: each is translated by itself, together they are in no table
                : $"{(English ? "" : Translator.AsItIs)}{Tr(shown.Text).TrimStart(Translator.AsItIs)} ({Tr(shown.Why.Length > 0 ? shown.Why : shown.Note).TrimStart(Translator.AsItIs)})"));
        SendTalk(new TalkPage { Npc = npc, Kind = "overland", Here = here, Back = 0, Heading = heading, Speech = says, Warning = warning, Facts = facts ?? [], Answers = _overlandAnswers.Select(a => a.Shown).ToList() }, entries, "(overland)");
    }

    private bool Near(NpcDefinition npc, float reach) => Mover?.Now() is not { } me || Vector2.Distance(new(me.X, me.Z), new(npc.X, npc.Z)) <= reach;

    private static (TalkAnswer, Action) Answer(string text, Action does, string note = "", string why = "", string mark = "") => (new TalkAnswer(0, mark, note, why, text), does);

    private bool HandleOverlandOption(int target, int option)
    {
        if (option < FirstOverlandOption || option >= FirstOverlandOption + 2 * OverlandAnswers) return false;
        int index = _overlandAnswers.FindIndex(a => a.Shown.Number == option);
        if (index < 0 || target != _overlandNpc || TalkingTo != target || !Context.Data.Npcs.TryGetValue(target, out NpcDefinition? npc) || npc.Scene != Scene || AwaitingReturn || Hp <= 0) return true;
        if (_overlandHere is { } stood ? Mover == null || Vector2.Distance(new(stood.X, stood.Z), new(Mover.Now().X, Mover.Now().Z)) > 4 : !InTalkReach(npc.X, npc.Z)) { CloseMenu(); return true; }
        (TalkAnswer shown, Action does) = _overlandAnswers[index];
        if (shown.Why.Length > 0) { SystemMessage(shown.Why, SystemMessageKind.Prompt); return true; }
        _overlandAnswers = [];
        does();
        return true;
    }

    // ---------------------------------------------------------------- the Waymaster

    private void WaymasterPage(NpcDefinition npc, OverlandTrip first)
    {
        OverlandBook book = Overland.Book;
        foreach ((string key, OverlandPast past) in Character.OverlandDone.Where(d => d.Value.Kept.Count + d.Value.KeptCopies.Count > 0 && book.Trip(d.Key)?.Waymaster.Scene == npc.Scene))
        {
            foreach ((string item, int amount) in past.Kept.ToList())
                if (GiveItem(item, amount)) { past.Kept.Remove(item); SystemMessage($"{npc.Name} has kept something for you: {ItemName(item)}.", SystemMessageKind.Gain); }
            foreach (ItemStack copy in past.KeptCopies.ToList())
                if (GiveCopy(copy)) { past.KeptCopies.Remove(copy); SystemMessage($"{npc.Name} has kept something for you: {ItemName(copy.Name)}.", SystemMessageKind.Gain); }
        }
        if (Character.Overland != null)
        {
            ShowOverland(npc.Id, first.Name, "Your expedition is still waiting for you.", [Answer("We go on.", () => GoToStop()), Answer("It is over.", () => OverlandEnds("early", travel: false)), Answer("Not now.", CloseMenu)]);
            return;
        }
        if (GearSkillPage(npc, first)) return;
        var answers = new List<(TalkAnswer, Action)>();
        int companions = OverlandDirectory.PartyOf(this) - 1;
        bool hard = false;
        // said on the road itself before he sets out, by the estimate the bots choose their roads with
        string Told(OverlandTrip trip, int stops, string note)
        {
            if (OverlandDirectory.RoadDanger(Context, book, trip, stops, this, companions + 1) * 100 < book.Rules.HardFrom) return note;
            hard = true;
            return companions > 0 ? $"hard for your party, {note}" : $"hard for you alone, {note}";
        }
        foreach (OverlandTrip trip in book.Trips.Where(t => t.Waymaster.Scene == npc.Scene && (t.Open || Context.Settings.World.OverlandUnfinished)))
        {
            if (trip.IsFixed) { answers.Add(Answer(trip.Name, () => SetOut(npc, trip, trip.Fixed.Count), Told(trip, trip.Fixed.Count, $"{trip.Fixed.Count} stops, level {trip.Level}, {RoadPays(trip, trip.Fixed.Count)}"))); continue; }
            foreach (OverlandLength length in book.Rules.Lengths)
            {
                int price = SuppliesOf(trip, length);
                answers.Add(Answer($"{length.Name}, {length.Stops} stops", () => SetOut(npc, trip, length.Stops), Told(trip, length.Stops, $"about {length.Minutes} minutes, supplies {price} silver, {RoadPays(trip, length.Stops)}"), Money < price ? "You cannot pay for the supplies." : ""));
            }
        }
        if (first.Waymaster.Rules.Count > 0) answers.Add(Answer("How does it work?", () => RulesPage(npc, first, 0)));
        answers.Add(Answer("Not today.", CloseMenu));
        var facts = new List<TalkFact> { new("Level", first.Level.ToString()) };
        if (first.Pieces.Count > 0) facts.Add(new("Finds of this country", $"{Character.OverlandDone.GetValueOrDefault(first.Key)?.Pieces.Count ?? 0}/{first.Pieces.Count}"));
        if (OverlandDirectory.PartyOf(this) is > 1 and int party) facts.Add(new("Your party", $"{party}: enemies have {100 + (party - 1) * book.Rules.PartyHpPercent} % hit points"));
        // what has been settled already is said before setting out, not after
        facts.AddRange(OverlandSettled(npc.Scene));
        string warning = first.Level - book.Rules.WarnLevelsBelow > CaptainLandLevel ? "This country is far above your strength. It will probably go badly."
            : !hard ? "" : companions > 0 ? "The expeditions marked hard are too much for your party with your gear and potions. Take more companions along."
            : FightingSkill() == "SKILL_SHOT" ? "The expeditions marked hard are too much for you alone if you stand still with your gun. Take companions along, or step back after each shot."
            : "The expeditions marked hard are too much for you alone with your gear and potions. Take companions along.";
        ShowOverland(npc.Id, first.Name, RoadText(first.Waymaster.Greeting), answers, warning, facts);
    }

    /// <summary>A word the character keeps for good: somebody has told him that gear can have a skill he must press.</summary>
    public const string GearSkillTold = "gear-skill-told";

    /// <summary>The Waymaster says once what many find out only by chance: a worn piece with a skill to press does nothing until it is pressed.</summary>
    private bool GearSkillPage(NpcDefinition npc, OverlandTrip first)
    {
        List<(BuffDefinition Skill, string Article)> worn = WornItemSkills();
        if (worn.Count == 0 || Remembered(GearSkillTold)) return false;
        Character.StoryChoices.Add(GearSkillTold);
        // the one that keeps him alive goes first
        (BuffDefinition skill, string article) = worn.OrderByDescending(w => GuardingSkill(w.Skill)).First();
        string says = GuardingSkill(skill)
            ? $"One thing before you set out. {ItemName(article)} has a skill of its own, {skill.Title}. It lies on your shortcut bar (F1-F12) and does nothing until you press it. Press it in a hard fight, when you are hurt."
            : $"One thing before you set out. {ItemName(article)} has a skill of its own, {skill.Title}. It lies on your shortcut bar (F1-F12) and does nothing until you press it. Press it when a hard fight begins.";
        ShowOverland(npc.Id, first.Name, says, [Answer("Good to know.", () => WaymasterPage(npc, first))],
            facts: worn.Select(w => new TalkFact(w.Skill.Title, $"lasts {w.Skill.Seconds} s, ready after {w.Skill.Cooldown} s")).ToList());
        return true;
    }

    /// <summary>At the beginning of a fight: a gear skill that lies ready and was not pressed in the last fights of this road is called to mind, once a road.</summary>
    public void RemindOfGearSkill()
    {
        if (IsBot || Character.Overland is not { GearReminded: false } run) return;
        BuffDefinition? ready = ActiveItemSkills().Find(skill => ItemSkillCooldownLeft(skill.Key) == 0 && Sp >= skill.SpCost && Character.Shortcuts.Values.Any(entry => entry.Kind == SkillShortcutKind && entry.Name == skill.Key));
        if (ready == null || run.GearIdle++ < Overland.Book.Rules.GearIdleFights) return;
        run.GearReminded = true;
        SystemMessage($"{ready.Title} is ready: press it on your shortcut bar (F1-F12).");
    }

    /// <summary>What pays or teaches only a quarter at the moment, for the Waymaster's page.</summary>
    public IEnumerable<TalkFact> OverlandSettled(int scene)
    {
        foreach (OverlandTrip trip in Overland.Book.Trips.Where(t => t.Waymaster.Scene == scene && (t.Open || Context.Settings.World.OverlandUnfinished)))
            if (Character.OverlandDone.GetValueOrDefault(trip.Key)?.Learned.Count(k => !k.StartsWith("camp ", StringComparison.Ordinal)) is > 0 and int known)
                yield return new("Already settled", trip.Free ? $"{trip.Name}: {known} of {trip.Stops.Count} encounters pay a quarter" : $"{known} of {trip.Stops.Count} encounters pay a quarter until you finish an expedition here");
    }

    private void RulesPage(NpcDefinition npc, OverlandTrip trip, int at)
    {
        List<string> rules = trip.Waymaster.Rules;
        ShowOverland(npc.Id, trip.Name, RoadText(rules[at]), [at + 1 < rules.Count ? Answer("Go on.", () => RulesPage(npc, trip, at + 1)) : Answer("I see.", () => WaymasterPage(npc, trip))]);
    }

    private double OverlandHours(OverlandTrip trip, int stops) => (trip.IsFixed ? trip.Minutes : Overland.Book.Length(stops)?.Minutes ?? 0) / 60.0;

    private double OverlandSilver(OverlandTrip trip, int stops)
        => BountyDirectory.Of(Context).LandRate(trip.Level).Silver * OverlandHours(trip, stops) * Overland.Book.Rules.RewardPercent / 100;

    /// <summary>What a step (from 1; the road's length = the finished road) teaches somebody when it is settled in full. A beginner learns by what
    /// he can grasp, a high country pays him in silver, and nothing lifts him by more than one level.</summary>
    private long OverlandLesson(OverlandTrip trip, OverlandRun run, int step, double share, ClientSession who)
        => OverlandPay.Lesson(Overland.Book.Rules, Rule.Skills, trip, run.Length, HuntingRate, who.SkillLevel(who.BestFightingSkill), step, run.Past, share, run.Carried.GetValueOrDefault(who.Name));

    private double HuntingRate(int level) => BountyDirectory.Of(Context).LandRate(level).Experience;

    /// <summary>Pays the step at which the road stands to everybody on it; returns the captain's own.</summary>
    private long TeachStep(OverlandDirectory.Live live, double share)
    {
        OverlandRun run = live.Run;
        long own = 0;
        foreach (ClientSession member in OnTheRoad(live).ToList())
        {
            long pays = OverlandLesson(live.Trip, run, run.Stop, share, member);
            double carries = OverlandPay.Carry(Overland.Book.Rules, Rule.Skills, live.Trip, run.Length, HuntingRate, member.SkillLevel(member.BestFightingSkill), run.Stop, run.Past, run.Carried.GetValueOrDefault(member.Name));
            if (carries * share > 0) run.Carried[member.Name] = run.Carried.GetValueOrDefault(member.Name) + carries * share;
            member.LearnOnTheRoad(pays);
            if (member == this) own = pays;
        }
        run.Experience += own;
        return own;
    }

    private static string CampWord(int step) => "camp " + step;

    /// <summary>What a whole road teaches this captain when every step is settled: the steps together, and the end.</summary>
    private (long Steps, long End) OverlandLessons(OverlandTrip trip, int stops)
    {
        List<long> pays = OverlandPay.Road(Overland.Book.Rules, Rule.Skills, trip, stops, HuntingRate, SkillLevel(BestFightingSkill));
        return (pays.SkipLast(1).Sum(), pays[^1]);
    }

    /// <summary>The road's experience goes into his best fighting skill, and to the vocation as much as hunting would give with it, not the far
    /// larger share of a task's skill experience.</summary>
    private void LearnOnTheRoad(long amount)
    {
        if (amount <= 0) return;
        string skill = BestFightingSkill;
        _fightExperience = true;
        try { GainSkillExperience(skill, amount); }
        finally { _fightExperience = false; }
        GainVocationExperience(VocationRule.KillShare((int)Math.Min(int.MaxValue, amount / 2), Character.PaidWeapon(skill), Character.PaidRoute));
    }

    private string RoadPays(OverlandTrip trip, int stops)
    {
        (long steps, long end) = OverlandLessons(trip, stops);
        return $"steps {steps} experience, at the end {end}";
    }

    private IEnumerable<ClientSession> OnTheRoad(OverlandDirectory.Live live)
        => Context.World.InScene(live.Map, live.Copy.Id).Where(m => m == this || m.IsBot && m.Team == Team);

    private int SuppliesOf(OverlandTrip trip, OverlandLength length)
        => trip.Free ? 0 : (int)BountyDirectory.Round(OverlandSilver(trip, length.Stops) * Overland.Book.Rules.SuppliesPercent / 100);

    private void SetOut(NpcDefinition npc, OverlandTrip trip, int stops)
    {
        if (!JewelPage(npc, trip, stops)) StartOverland(trip, stops);
    }

    /// <summary>A word the character keeps for good, by country: he has been told there that he wears no jewel.</summary>
    public const string NoJewelTold = "no-jewel-told ";

    /// <summary>Whoever wants a long road without a ring, a chain or an amulet is told once in each country that people give such things for errands. It locks nothing,
    /// and it is only said while there is such an errand for him.</summary>
    private bool JewelPage(NpcDefinition npc, OverlandTrip trip, int stops)
    {
        if (trip.IsFixed || stops < 10 || Remembered(NoJewelTold + trip.Key)) return false;
        static bool Jewel(string item) => ItemCatalog.Text(item, "WearProp") is "Ring" or "Necklace" or "Badge" && !Auxiliary(item);
        if (Character.Bags?.GetValueOrDefault(ViewId.Equipped)?.Values.Any(i => Jewel(i.Name)) == true) return false;
        if (!QuestBook.Quests.Any(q => !q.Repeatable && q.Event.Length == 0 && !QuestBook.IsHidden(q.Id) && !QuestCompleted(q.Id) && q.MinLevel <= ProfessionLevel && q.RewardItems.Any(i => Jewel(i.Name) && MayWear(i.Name)))) return false;
        Character.StoryChoices.Add(NoJewelTold + trip.Key);
        ShowOverland(npc.Id, trip.Name, "You're wearing neither a ring nor a chain nor an amulet, and it's a long road. Do a few people's errands first. Some of them pay with such things.",
            [Answer("We set out all the same.", () => StartOverland(trip, stops)), Answer("Then the errands first.", CloseMenu)]);
        return true;
    }

    /// <summary>Sets out. The first stop is the run's own choice: the ways begin after it.</summary>
    public bool StartOverland(OverlandTrip trip, int stops, int? seed = null, string only = "")
    {
        if (Character.Overland != null) { SystemMessage("You are already on an expedition.", SystemMessageKind.Prompt); return false; }
        if (Team is { } team && team.Leader != this) { SystemMessage("Only the leader of a party can set out.", SystemMessageKind.Prompt); return false; }
        if (!OpensRooms) { SystemMessage("Your game cannot show these places. Repair it in the launcher.", SystemMessageKind.Prompt); return false; }
        int price = trip.IsFixed || Overland.Book.Length(stops) is not { } length ? 0 : SuppliesOf(trip, length);
        if (Money < price && only.Length == 0) { SystemMessage("You cannot pay for the supplies.", SystemMessageKind.Prompt); return false; }
        var run = new OverlandRun { Trip = trip.Key, Length = stops, Seed = seed ?? Random.Shared.Next(1, int.MaxValue), Began = GameClock.UnixSeconds };
        OverlandStop? first = only.Length > 0 ? trip.Stop(only) : Overland.WaysOf(this, trip, run, 1).FirstOrDefault();
        if (first == null) { SystemMessage("There is no way open today.", SystemMessageKind.Prompt); return false; }
        OverlandDirectory.Arrive(run, first);
        Character.Overland = run;
        if (!GoToStop()) { Character.Overland = null; return false; }
        if (price > 0) SetMoney(Math.Max(0, Money - price));
        PackSetsOut(trip);
        Save();
        return true;
    }

    private bool GoToStop()
    {
        CloseMenu();
        if (Overland.Open(this) is not { } live) return false;
        RoomPlace way = Rooms.Get(live.Map)!.Place("entrance")!;
        ForceLand = false;
        Travel(live.Map, new Vector3(way.X, way.Y, way.Z));
        Overland.Arrived(live);
        if (live.Stop.Arrive.Length > 0 && !live.Run.Settled) SystemMessage(RoadSaid(live.Trip.Packmaster.Name, live.Stop.Arrive));
        // a fight that ran when he left the game begins afresh
        if (live.Run.Fight.Length > 0) Overland.Begin(live, live.Run.Fight);
        return true;
    }

    /// <summary>At login: a run goes on where it was. Null = there is none, or it cannot be shown.</summary>
    private (int Scene, Vector3 At)? ResumeOverland()
    {
        if (Character.Overland is not { } run || !OpensRooms) return null;
        if (Overland.Open(this) is not { } live)
        {
            Log.Warn(Tag, $"overland run {run.Trip}/{run.Now} cannot go on; it ends");
            OverlandTrip? trip = Overland.Book.Trip(run.Trip);
            CloseRun(run, trip, "early");
            return trip == null ? null : WaymasterPlace(trip);
        }
        RoomPlace way = Rooms.Get(live.Map)!.Place("entrance")!;
        return (live.Map, new Vector3(way.X, way.Y, way.Z));
    }

    private void OverlandResumed()
    {
        if (Overland.Of(this) is not { } live) return;
        SystemMessage($"Your expedition goes on: stop {live.Run.Stop} of {live.Run.Length}.");
        if (live.Run.Fight.Length > 0) Overland.Begin(live, live.Run.Fight);
    }

    private (int Scene, Vector3 At) WaymasterPlace(OverlandTrip trip)
    {
        OverlandGuide way = trip.Waymaster;
        double turn = way.Facing / 10.0 * Math.PI / 180;
        return (way.Scene, OnOpenGround(way.Scene, new Vector3(way.X + 1.8f * (float)Math.Sin(turn), way.Y, way.Z + 1.8f * (float)Math.Cos(turn))));
    }

    // ---------------------------------------------------------------- the talk at a stop

    private void OverlandPageOf(OverlandDirectory.Live live, string id)
    {
        if (live.Stop.Page(id) is not { } page) { CloseMenu(); return; }
        OverlandRun run = live.Run;
        string says = page.Instead.Find(other => OverlandKnows(other.When))?.Says ?? page.Says;
        if (page.Who.Length > 0 && page.Who != "pack") run.Pages[page.Who] = page.Id;
        else if (live.Stop.Fights.Values.Any(f => f.Won == page.Id)) run.Pages[""] = page.Id;
        bool first = !run.Did.Contains(page.Id);
        if (first)
        {
            run.Did.Add(page.Id);
            Do(live, page.Do);
        }
        bool fights = page.Do.Fight.Length > 0 && live.Fight.Length > 0;
        bool thing = page.Who.Length == 0 && page.Answers.Count > 0;
        int npc = thing ? PackOf(live) : page.Who.Length == 0 ? 0 : Overland.Book.People.FirstOrDefault(p => p.Value.Stop == live.Stop.Key && p.Value.Person == page.Who && (page.Who != "pack" || p.Value.Trip == live.Trip.Key)).Key;
        if (npc == 0 || fights || !Context.Data.Npcs.TryGetValue(npc, out NpcDefinition? who) || !RoomStates.Finds(this, who))
        {
            // told, or said by somebody who has gone: words only
            CloseMenu();
            if (first || page.Who.Length == 0) SystemMessage(page.Who.Length == 0 || npc == 0 ? RoadText(says) : RoadSaid(Context.Data.Npcs[npc].Name, says));
            Save();
            return;
        }
        bool whole = WholePage(page);
        says = RoadText(says, whole);
        var answers = new List<(TalkAnswer, Action)>();
        for (int i = 0; i < page.Answers.Count; i++)
        {
            OverlandAnswer answer = page.Answers[i];
            string key = $"{page.Id}/{i}";
            if (run.Rolled.ContainsKey(key) || answer.When.Length > 0 && !OverlandKnows(answer.When)) continue;
            string why = answer.Silver > Money ? $"You need {answer.Silver} silver." : answer.Item.Length > 0 && Owned(answer.Item) <= 0 ? $"You need the {ItemName(answer.Item)}." : "";
            string note = answer.Silver > 0 ? Tr($"{answer.Silver} silver") : "";
            if (answer.Check != null) note = BestChance(live, answer.Check).Note;
            note = OverlandNote.Whole(Text, note, RoadHints(live.Stop, answer));
            answers.Add(Answer(RoadText(answer.Text, whole), () => ChooseOverland(live, page, answer, key), note, why));
        }
        if (answers.Count == 0) answers.Add(Answer("Goodbye", CloseMenu));
        ShowOverland(npc, thing ? live.Stop.Name : "", says, answers, here: thing || !Near(who, PageReach));
        Save();
    }

    private void ChooseOverland(OverlandDirectory.Live live, OverlandPage page, OverlandAnswer answer, string key)
    {
        if (Overland.At(this) != live || live.Fight.Length > 0) { CloseMenu(); return; }
        if (answer.Silver > Money || answer.Item.Length > 0 && Owned(answer.Item) <= 0) { OverlandPageOf(live, page.Id); return; }
        if (answer.Silver > 0) SetMoney(Money - answer.Silver);
        if (answer.Item.Length > 0) TakeOwned(answer.Item, 1, "(overland)");
        string to = answer.To;
        if (answer.Check is { } check)
        {
            (int percent, _, List<string> used) = BestChance(live, check);
            foreach (string item in used) TakeOwned(item, 1, "(overland help)");
            // the die belongs to the question: closing the game does not roll it again
            bool works = OverlandDraw.Dice(live.Run.Seed, $"{live.Run.Stop} {live.Stop.Key} {key}").Next(100) < percent;
            live.Run.Rolled[key] = works;
            SystemMessage(works ? $"It works ({percent} %)." : $"It does not work ({percent} %).", works ? SystemMessageKind.Gain : SystemMessageKind.Prompt);
            Log.Info(Tag, $"overland check {live.Stop.Key}/{key}: {percent} %, {(works ? "works" : "fails")}");
            if (!works) to = answer.Else;
        }
        if (to == "leave") { CloseMenu(); Save(); }
        else OverlandPageOf(live, to);
    }

    /// <summary>The chance as it is shown and rolled: the best of the party tries.</summary>
    private (int Percent, string Note, List<string> Items) BestChance(OverlandDirectory.Live live, OverlandCheck check)
    {
        OverlandRules rules = Overland.Book.Rules;
        var used = new List<string>();
        var said = new List<string>();
        int help = 0;
        foreach (OverlandHelp h in check.Help)
        {
            if (h.When.Length > 0 && !OverlandKnows(h.When) || h.Item.Length > 0 && Owned(h.Item) <= 0) continue;
            help += h.Add;
            if (h.Item.Length > 0) used.Add(h.Item);
            said.Add($"{Tr(English || Text.Exact(h.Say) != null ? h.Say : "What you know")} +{h.Add}");   // a hint without a translation yet is not mixed into the line
        }
        // what the road has done to them weighs on every check
        foreach (BuffDefinition felt in RoadEffects(bad: false).Concat(RoadEffects(bad: true)).Where(d => d.Effect("RoadCheck") != 0))
        {
            help += felt.Effect("RoadCheck");
            said.Add($"{Tr(felt.Title)} {(felt.Effect("RoadCheck") > 0 ? "+" : "")}{felt.Effect("RoadCheck")}");
        }
        IEnumerable<ClientSession> party = Team is { } team ? team.Members.Where(m => m == this || m.IsBot && m.Copy == Copy) : [this];
        var best = party.SelectMany(m => check.Skills.Select(skill => (Who: m, Skill: skill, Have: m.SkillLevel(skill))))
            .Select(t => (t.Who, t.Skill, t.Have, Percent: OverlandChance.Percent(rules, check, t.Skill, t.Have, live.Trip.Level, help)))
            .OrderByDescending(t => t.Percent).ThenBy(t => t.Who == this ? 0 : 1).First();
        string skillName = QuestSkillName(best.Skill);
        string note = OverlandNote.Odds(Text, best.Who == this ? "" : best.Who.Name, skillName, best.Have, OverlandChance.Needed(rules, check, best.Skill, live.Trip.Level), best.Percent, said);
        return (best.Percent, note, used);
    }

    private void Do(OverlandDirectory.Live live, OverlandDeed deed)
    {
        OverlandRun run = live.Run;
        if (deed.Learn.Length > 0 && !run.Said.Contains(deed.Learn)) run.Said.Add(deed.Learn);
        if (deed.Remember.Length > 0 && !Character.StoryChoices.Contains(deed.Remember)) Character.StoryChoices.Add(deed.Remember);
        foreach ((string name, string value) in deed.Set) Overland.SetState(live, name, value);
        if (deed.Hurt > 0)
        {
            int hurt = Math.Min(Hp - 1, Math.Max(1, MaxHp * deed.Hurt / 100));
            SetHp(Hp - hurt);
            SystemMessage($"You lose {hurt} hit points.");
        }
        if (deed.Heal > 0) SetHp(Hp + MaxHp * deed.Heal / 100);
        if (deed.Silver != 0) SetMoney(Math.Max(0, Money + deed.Silver));
        if (deed.Ease) EaseRoadEffects(live);
        foreach (OverlandFeeling feeling in deed.Feel) FeelOnTheRoad(live, feeling);
        foreach (LootDrop drop in deed.Give) FindOverland(live, drop.Item, Math.Max(1, drop.Amount));
        if (deed.End.Length > 0) SettleStop(live, deed.End);
        if (deed.Fight.Length > 0)
        {
            run.Fight = deed.Fight;
            Overland.Begin(live, deed.Fight);
        }
    }

    /// <summary>He uses a thing of the map.</summary>
    public bool UseOverland(string thing)
    {
        if (Overland.At(this) is not { } live || live.Holder != this || live.Fight.Length > 0 || !live.Stop.Things.TryGetValue(thing, out string? page)) return false;
        OverlandPageOf(live, page);
        return true;
    }

    public void OverlandWon(OverlandDirectory.Live live, OverlandFight fight) => OverlandPageOf(live, fight.Won);

    // ---------------------------------------------------------------- pay

    private void SettleStop(OverlandDirectory.Live live, string ending)
    {
        OverlandRun run = live.Run;
        if (run.Settled || !live.Stop.Ends.TryGetValue(ending, out OverlandEnd? end)) return;
        run.Settled = true; // with the pay in one save: never twice, never lost
        bool last = live.Stop.Kind == "last";
        OverlandRules rules = Overland.Book.Rules;
        double silver = OverlandSilver(live.Trip, run.Length);
        int encounters = live.Trip.IsFixed ? Math.Max(1, live.Trip.Fixed.Count(k => live.Trip.Stop(k)?.Kind is not ("last" or "camp"))) : OverlandDraw.Encounters(run.Length);
        double share = (last ? 100 - rules.StopsSharePercent : rules.StopsSharePercent / (double)encounters) / 100 * end.Pay / 100;
        // whoever turns round after the first stop and sets out again learns little from what he has just seen: full experience once
        // between two finished expeditions; a free trip, which costs no supplies, pays in full only once at all
        OverlandPast past = PastOf(live.Trip.Key);
        bool again = past.Learned.Contains(live.Stop.Key);
        double learns = end.Pay / 100.0 * (again ? rules.AgainPercent / 100.0 : 1);
        // so does silver: a road broken off and begun again and again must not pay (docs/design/expeditions.md 6.1)
        if (again) silver *= rules.AgainPercent / 100.0;
        if (!last && end.Pay == 0) run.Past++;
        long coins = BountyDirectory.Round(silver * share);
        foreach (ClientSession member in OnTheRoad(live).ToList())
        {
            member.SetMoney(member.Money + (int)coins);
        }
        long xp = TeachStep(live, learns);
        run.Silver += coins;
        if (end.Say.Length > 0) SystemMessage(RoadText(end.Say));
        SystemMessage(last ? $"The expedition is done: {xp} experience." : xp > 0 ? $"Step {run.Stop} of {run.Length} done: {xp} experience." : $"Step {run.Stop} of {run.Length} is behind you. It taught you nothing.", SystemMessageKind.Gain);
        if (coins > 0) SystemMessage(end.Handed ? $"{live.Trip.Waymaster.Name} pays you {coins} silver coins." : $"You receive {coins} silver coins.", SystemMessageKind.Gain);
        live.Handed = end.Handed;
        Random dice = OverlandDraw.Dice(run.Seed, "find " + run.Stop);
        // of finds, too, a quarter: one time in four there is something at all
        bool finds = !again || OverlandDraw.Dice(run.Seed, "again " + run.Stop).Next(100) < rules.AgainPercent;
        if (finds) foreach (LootDrop drop in end.Goods) FindOverland(live, drop.Item, OverlandFinds.Amount(drop, dice));
        if (last)
        {
            foreach ((string item, int amount) in OverlandFinds.Chest(live.Trip, dice)) FindOverland(live, item, amount);
            if (OverlandFinds.Gear(live.Trip, run.Length, dice, run.Hard) is { } gear) FindOverland(live, OverlandFinds.GearCopy(gear, run.Length, Context.Data.PriceOf(gear)));
        }
        if (!again) past.Learned.Add(live.Stop.Key);
        else SystemMessage(live.Trip.Free ? "You have settled this before. It pays a quarter." : "You have settled this before. It pays a quarter until you finish an expedition here.");
        if (last && !live.Trip.Free) past.Learned.Clear();
        if (last && live.Trip.Keepsake.Length > 0 && past.Treasures == 0) FindOverland(live, live.Trip.Keepsake, 1);
        int chance = live.Stop.NoPiece ? 0 : last ? Overland.Book.Length(run.Length)?.PieceChance(run.Hard) ?? 0 : rules.StopPiecePercent;
        if (dice.Next(100) < chance && finds && OverlandFinds.Piece(live.Trip, live.Stop, past, run.Length, dice) is { } piece)
        {
            OverlandFinds.Remember(past, piece.Item, run.Length);
            FindOverland(live, piece.Item, 1);
        }
        if (last)
        {
            past.Treasures++;
            Deed("chest:" + run.Trip);
            SendJson("OverlandDone", "Road", JsonSerializer.Serialize(new { Name = live.Trip.Name, Experience = xp, Steps = run.Length - run.Past, Of = run.Length, All = run.Experience, run.Silver, Found = run.Found.Distinct().Select(ItemName).ToList(), Keeps = RoadEffects(bad: false).Select(e => e.Title).ToList() }));
        }
        Log.Info(Tag, $"overland {live.Stop.Key} ends \"{ending}\": {coins} silver, {xp} experience");
        Save();
    }

    private OverlandPast PastOf(string trip)
    {
        if (!Character.OverlandDone.TryGetValue(trip, out OverlandPast? past)) Character.OverlandDone[trip] = past = new();
        return past;
    }

    private void FindOverland(OverlandDirectory.Live live, string item, int amount) => FindOverland(live, OverlandFinds.Copy(item, amount, live.Run.Length));

    private void FindOverland(OverlandDirectory.Live live, ItemStack copy)
    {
        (string item, int amount) = (copy.Name, copy.Amount);
        bool plain = copy.Bonus == null && copy.SellsFor == 0;
        live.Run.Found.Add(item);
        if (plain ? PackTakesFind(item, amount) || GiveItem(item, amount) : GiveCopy(copy)) { SystemMessage(live.Handed ? $"{live.Trip.Waymaster.Name} gives you {ItemName(item)}." : $"You find {ItemName(item)}.", SystemMessageKind.Gain); return; }
        OverlandPast past = PastOf(live.Trip.Key);
        if (plain) past.Kept[item] = past.Kept.GetValueOrDefault(item) + amount;
        else past.KeptCopies.Add(copy);
        SystemMessage($"Your bag is full. {live.Trip.Waymaster.Name} will keep {ItemName(item)} for you.", SystemMessageKind.Prompt);
    }

    // ---------------------------------------------------------------- the Packmaster

    private int PackOf(OverlandDirectory.Live live) => Overland.Book.People.First(p => p.Value.Stop == live.Stop.Key && p.Value.Person == "pack" && p.Value.Trip == live.Trip.Key).Key;

    private void PackmasterPage(OverlandDirectory.Live live)
    {
        OverlandRun run = live.Run;
        if (live.Fight.Length > 0) { SystemMessage("Not while they are still fighting.", SystemMessageKind.Prompt); return; }
        var answers = new List<(TalkAnswer, Action)>();
        string says = RoadText(live.Trip.Packmaster.Greeting);
        OverlandRules book = Overland.Book.Rules;
        bool last = live.Stop.Kind == "last";
        if (last && run.Settled) { ShowOverland(PackOf(live), live.Trip.Name, says, [Answer("Home, then.", () => OverlandEnds("treasure", travel: true))]); return; }
        if (run.Settled && run.Stop < run.Length)
        {
            if (run.Offered.Count == 0) { run.Offered = Overland.WaysOf(this, live.Trip, run, run.Stop + 1).Select(s => s.Key).ToList(); Save(); }
            foreach (OverlandStop way in run.Offered.Select(live.Trip.Stop).OfType<OverlandStop>())
            {
                long pays = OverlandLesson(live.Trip, run, run.Stop + 1, PastOf(live.Trip.Key).Learned.Contains(way.Kind == "camp" ? CampWord(run.Stop + 1) : way.Key) ? book.AgainPercent / 100.0 : 1, this);
                string hearsay = way.Kind switch { "last" => "The end of the road. Whoever sits there will not give it up.", _ => RoadText(way.Hearsay) };
                // before the end of the longest road he may choose the harder fight; the usual one stands first
                bool choice = way.Kind == "last" && !way.NoPiece && Overland.Book.Length(run.Length) is { HardAttackPercent: > 0 };
                OverlandLength? length = Overland.Book.Length(run.Length);
                answers.Add(Answer(hearsay, () => GoOn(live, way), way.Kind != "last" ? $"{MarkOf(way)}, {pays} experience" : choice ? $"{MarkOf(way)}, the usual fight, at the end {pays} experience, {length!.ChestPiecePercent} % chance of a piece of this country{(OverlandFinds.GearChance(live.Trip, run.Length, false) is > 0 and int old ? $", {old} % of a find that nobody sells" : "")}" : $"{MarkOf(way)}, at the end {pays} experience", WhyNot(way), way.Unknown ? "unknown" : way.Kind));
                if (!choice) continue;
                int party = OverlandDirectory.PartyOf(this);
                string odds = OverlandDirectory.LastFightWords(OverlandDirectory.LastFightWon(Context, Overland.Book, live.Trip, way, run.Length, this, hard: true), party);
                answers.Add(Answer("The end of the road, but by the front and loudly. Whoever sits there will be ready for us.", () => GoOn(live, way, hard: true),
                    $"{MarkOf(way)}, the last enemy strikes {length!.HardAttackPercent} % as hard, {length.HardChestPiecePercent} % instead of {length.ChestPiecePercent} % chance of a piece of this country{(OverlandFinds.GearChance(live.Trip, run.Length, true) is > 0 and int better ? $", {better} % instead of {OverlandFinds.GearChance(live.Trip, run.Length, false)} % of a find that nobody sells" : "")}, the same silver and experience. By my reckoning {odds}", WhyNot(way), way.Kind));
            }
        }
        else if (!run.Settled) says = live.Stop.Arrive.Length > 0 ? RoadText(live.Stop.Arrive) : says;
        // what she has to say at this stop, before what she always offers
        if (live.Stop.Page("pack") is { } own && (!run.Settled || live.Stop.Kind == "camp"))
        {
            bool whole = WholePage(own);
            says = RoadText(own.Instead.Find(other => OverlandKnows(other.When))?.Says ?? own.Says, whole);
            for (int i = 0; i < own.Answers.Count; i++)
            {
                OverlandAnswer answer = own.Answers[i];
                string key = $"pack/{i}";
                if (run.Rolled.ContainsKey(key) || answer.When.Length > 0 && !OverlandKnows(answer.When)) continue;
                answers.Add(Answer(RoadText(answer.Text, whole), () => ChooseOverland(live, own, answer, key), OverlandNote.Whole(Text, answer.Check != null ? BestChance(live, answer.Check).Note : answer.Silver > 0 ? Tr($"{answer.Silver} silver") : "", RoadHints(live.Stop, answer))));
            }
        }
        List<string> ails = OnTheRoad(live).SelectMany(m => m.RoadEffects(bad: true)).Select(d => d.Title).Distinct().ToList();
        if (ails.Count > 0 && live.Stop.Kind != "camp" && !run.Rolled.ContainsKey("treat"))
        {
            var care = new OverlandCheck { Skills = ["SKILL_LEECHCRAFT"], Hard = "easy" };
            answers.Add(Answer("Let me see to what ails us.", () => TreatOverland(live, care), OverlandNote.Whole(Text, BestChance(live, care).Note, [])));
        }
        if (!run.Rested && (Hp < MaxHp || live.Stop.Kind == "camp" && ails.Count > 0)) answers.Add(Answer("Let us rest.", () => RestOverland(live), live.Stop.Kind == "camp" ? ails.Count > 0 ? "all hit points, and nothing ails you any more" : "all hit points" : $"{Overland.Book.Rules.RestPercent} % of your hit points"));
        answers.Add(Answer("I am stuck. Bring me back to the road.", () => { CloseMenu(); RoomPlace way = Rooms.Get(live.Map)!.Place("entrance")!; PutAt(way); }));
        answers.Add(Answer("I want to go home.", () => HomePage(live)));
        answers.Add(Answer("Nothing.", CloseMenu));
        ShowOverland(PackOf(live), $"{live.Trip.Name}: stop {run.Stop} of {run.Length}", says, answers);
    }

    private static string MarkOf(OverlandStop way) => way.Unknown ? "unknown" : way.Kind switch
    {
        "fight" => "danger", "people" => "voices", "find" => "something to find", "riddle" => "a riddle", "rest" => "a quiet place", "camp" => "a camp", "last" => "the last stop", _ => "",
    };

    private string WhyNot(OverlandStop way)
    {
        if (way.Need is not { } need) return "";
        if (need.Silver > Money) return $"You need {need.Silver} silver.";
        if (need.Item.Length > 0 && Owned(need.Item) <= 0) return $"You need the {ItemName(need.Item)}.";
        return need.Skill.Length > 0 && SkillLevel(need.Skill) < need.Level ? $"You need {QuestSkillName(need.Skill)} {need.Level}." : "";
    }

    private void GoOn(OverlandDirectory.Live live, OverlandStop way, bool hard = false)
    {
        OverlandRun run = live.Run;
        if (Overland.At(this) != live || !run.Settled || live.Fight.Length > 0 || !run.Offered.Contains(way.Key) || WhyNot(way).Length > 0) { CloseMenu(); return; }
        if (way.Need is { Silver: > 0 } price) SetMoney(Money - price.Silver);
        if (way.Need is { Item.Length: > 0 } article) TakeOwned(article.Item, 1, "(overland way)");
        if (live.Stop.Kind == "camp")
        {
            OverlandPast past = PastOf(live.Trip.Key);
            bool again = past.Learned.Contains(CampWord(run.Stop));
            long rested = TeachStep(live, again ? Overland.Book.Rules.AgainPercent / 100.0 : 1);
            if (!again) past.Learned.Add(CampWord(run.Stop));
            SystemMessage($"Step {run.Stop} of {run.Length} done: {rested} experience.", SystemMessageKind.Gain);
        }
        run.Stop++;
        run.Hard = hard;
        OverlandDirectory.Arrive(run, way);
        Save();
        GoToStop();
        Save();
    }

    /// <summary>Medicine against what the road has done: one try at every stop.</summary>
    private void TreatOverland(OverlandDirectory.Live live, OverlandCheck care)
    {
        if (live.Fight.Length > 0 || live.Run.Rolled.ContainsKey("treat")) return;
        int percent = BestChance(live, care).Percent;
        bool works = OverlandDraw.Dice(live.Run.Seed, $"{live.Run.Stop} treat").Next(100) < percent;
        live.Run.Rolled["treat"] = works;
        SystemMessage(works ? $"It works ({percent} %)." : $"It does not work ({percent} %).", works ? SystemMessageKind.Gain : SystemMessageKind.Prompt);
        if (works) EaseRoadEffects(live);
        Save();
        PackmasterPage(live);
    }

    private void RestOverland(OverlandDirectory.Live live)
    {
        if (live.Run.Rested || live.Fight.Length > 0) return;
        live.Run.Rested = true;
        foreach (ClientSession member in Context.World.InScene(live.Map, live.Copy.Id).Where(m => m.Hp > 0))
            member.SetHp(member.Hp + (live.Stop.Kind == "camp" ? member.MaxHp : member.MaxHp * Overland.Book.Rules.RestPercent / 100));
        if (live.Stop.Kind == "camp") EaseRoadEffects(live);
        Save();
        PackmasterPage(live);
    }

    private void HomePage(OverlandDirectory.Live live)
    {
        OverlandRun run = live.Run;
        List<long> pays = OverlandPay.Road(Overland.Book.Rules, Rule.Skills, live.Trip, run.Length, HuntingRate, SkillLevel(BestFightingSkill), Math.Min(run.Length, run.Stop + (run.Settled ? 1 : 0)), run.Past, run.Carried.GetValueOrDefault(Name));
        (long steps, long end) = (pays.SkipLast(1).Sum(), pays[^1]);
        string keep = $"You keep: {run.Silver} silver, {run.Experience} experience and {run.Found.Count} find(s). You leave: up to {steps} experience on the road, {end} experience at the end, and the last chest. Home?";
        // asked from afar by "/overland home": the game shows no page of somebody who stands far away
        bool far = Context.Data.Npcs.TryGetValue(PackOf(live), out NpcDefinition? pack) && !Near(pack, PageReach);
        ShowOverland(PackOf(live), live.Trip.Name, keep, [Answer("Yes, home.", () => OverlandEnds("early", travel: true)), Answer("No, I stay.", () => PackmasterPage(live))], here: far);
    }

    // ---------------------------------------------------------------- the end

    /// <summary>The run is over: "treasure", "early" or "beaten".</summary>
    public void OverlandEnds(string ending, bool travel)
    {
        if (Character.Overland is not { } run) return;
        if (travel && Overland.Of(this)?.Fight.Length > 0) { SystemMessage(InstanceLeaveCombatText, SystemMessageKind.Prompt); return; }
        OverlandDirectory.Live? live = Overland.Of(this);
        // whoever leaves by another way with the last chest open has still been there
        if (ending == "early" && run.Settled && live?.Stop.Kind == "last") ending = "treasure";
        CloseMenu();
        OverlandTrip? trip = Overland.Book.Trip(run.Trip);
        CloseRun(run, trip, ending);
        ReturnPackAnimal();
        SystemMessage($"The expedition is over: {run.Stop - (run.Settled ? 0 : 1) - run.Past} of {run.Length} steps, {run.Silver} silver, {run.Experience} experience.", SystemMessageKind.Information);
        if (travel && trip != null)
        {
            (int scene, Vector3 at) = WaymasterPlace(trip);
            ForceLand = false;
            Travel(scene, at);
        }
        if (live != null) Overland.Close(live);
        Save();
    }

    private void CloseRun(OverlandRun run, OverlandTrip? trip, string ending)
    {
        Character.Overland = null;
        foreach (ClientSession member in Team is { } team ? team.Members.ToList() : [this]) if (!member.OnTheRoadNow) member.EndRoadEffects();
        OverlandPast past = PastOf(run.Trip);
        past.Runs++;
        past.Ending = ending;
        past.Began = run.Began;
        Deed("run:" + run.Trip); // home is home, however it ended
        ExpeditionEnded(run.Trip, ending, run.Began); // an open step of a task that asks for this expedition
        past.Last.Insert(0, trip != null && run.Now.Length > 0 && trip.Stop(run.Now)?.Kind == "last" ? [.. run.Been, run.Now] : run.Been);
        if (past.Last.Count > 2) past.Last.RemoveRange(2, past.Last.Count - 2);
        if (trip is { Remember.Length: > 0 } && !Character.StoryChoices.Any(w => w.StartsWith(trip.Remember, StringComparison.Ordinal))) Character.StoryChoices.Add(trip.Remember + ending);
        Log.Info(Tag, $"{Name}: overland {run.Trip} ends \"{ending}\" at stop {run.Stop} of {run.Length}, {run.Silver} silver, {run.Experience} experience");
    }

    /// <summary>Everybody lies on the ground: the expedition is over, for every length (the owner, 2026-12-27). He gets up at the Waymaster's.</summary>
    public void OverlandLost(OverlandDirectory.Live live)
    {
        OverlandRun run = live.Run;
        CloseRun(run, live.Trip, "beaten");
        ReturnPackAnimal();
        StandUp(MaxHp);
        (int scene, Vector3 at) = WaymasterPlace(live.Trip);
        ForceLand = false;
        Travel(scene, at);
        Overland.Close(live);
        SystemMessage($"You were beaten. {live.Trip.Packmaster.Name} has brought you back. What you had earned is still yours.", SystemMessageKind.Information);
        Save();
    }

    /// <summary>The others have won: the Packmaster helps him up.</summary>
    public void PickedUp(int percent)
    {
        if (!Fallen) return;
        StandUp(Math.Max(1, MaxHp * percent / 100));
        SystemMessage("You are helped to your feet.");
    }

    /// <summary>"/overland start &lt;trip&gt; &lt;stops&gt; [encounter]", "/overland home"; the first is for game masters, the city's Waymaster does it otherwise.</summary>
    public void OverlandCommand(string[] words)
    {
        if (IsBot || !InWorld || words.Length < 2) return;
        switch (words[1])
        {
            case "start" when words.Length >= 4 && Overland.Book.Trip(words[2]) is { } trip && int.TryParse(words[3], out int stops):
                StartOverland(trip, stops, only: words.Length > 4 ? words[4] : "");
                break;
            case "home" when Overland.At(this) is { } live && live.Holder == this: HomePage(live); break;
        }
    }
}
