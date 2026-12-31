using System.Globalization;
using System.Text.Json;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>Achievements: counting, the pay, the notice (docs/design/achievements.md; list in data/game/achievements.json).</summary>
public sealed partial class ClientSession
{
    /// <summary>Seconds between two looks at a bot's list; a player's is looked at every second.</summary>
    private const int BotAchievementSeconds = 30;
    /// <summary>Seconds of smoking in one go that make "A Quiet Smoke" [ours].</summary>
    private const int QuietSmokeSeconds = 300;

    /// <summary>1,234 on every computer: the server's own culture has no say in what a captain reads.</summary>
    private static string Grouped(long value) => value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Notices from before the client's HUD stands (the login's): sent with its first request for the log.</summary>
    private readonly List<string> _notices = [];
    private bool _logAsked;

    private void SendNotice(string json)
    {
        if (_logAsked) SendJournal("Achieved", json);
        else if (!IsBot) _notices.Add(json);
    }

    private void LogAsked()
    {
        if (_logAsked) return;
        _logAsked = true;
        foreach (string json in _notices) SendJournal("Achieved", json);
        _notices.Clear();
    }

    private int _pipeSeconds;

    private AchievementBook AchievementList => AchievementBook.For(Context.Settings);

    // ---- counting ---------------------------------------------------------------------------------------------------------

    /// <summary>Counts a deed ("boarding", "run:athens-honey-road"). It is looked at within the second (TickAchievements), so
    /// this may be called in the middle of anything.</summary>
    public void Deed(string key, long amount = 1) => AchievementMeasures.Count(Character, key, amount);

    /// <summary>Keeps the highest number reached ("strongest").</summary>
    public void DeedBest(string key, long value) => AchievementMeasures.Best(Character, key, value);

    /// <summary>Notes something met for the first time ("species").</summary>
    public void DeedMet(string set, string what) => AchievementMeasures.Meet(Character, set, what);

    private void DeedKill(MonsterDefinition monster, int party)
    {
        if (monster.Guard) return;
        Deed("kill");
        DeedMet("species", monster.Name);
        DeedBest("strongest", monster.Level);
        if (party > 1) Deed("teamkill");
        else if (monster.Level >= SkillLevel(FightingSkill()) + UphillLevels) Deed("uphill");
        InstanceCopy? copy = InstanceDirectory.Of(Context).Copy(Copy);
        if (copy is { Managed: false } && copy.Definition.Key.Length > 0
            && InstanceDirectory.Of(Context).LastLeader(copy.Definition)?.Id == monster.Id)
            Deed("clear:" + copy.Definition.Key);
    }

    /// <summary>Levels an enemy must be above the weapon skill for "Bad Idea, Good Ending" [ours].</summary>
    private const int UphillLevels = 10;

    private void DeedSunk(SeaNpcDefinition ship)
    {
        if (ship.Boss) Deed("seaboss");
        if (!SeaWorld.IsTraffic(ship)) DeedBest("piraterank", ship.Rank);
    }

    private void DeedSale(ItemStack item, int unit, int quantity)
    {
        if (item.Cost <= 0 || !TradeGoods(item.Name)) return;
        if (unit < item.Cost) Deed("loss");
        if (unit <= item.Cost) return;
        Deed("profit", (long)(unit - item.Cost) * quantity);
        DeedMet("goods", item.Name);
        DeedMet("markets", Gameplay.PortOf(Scene)?.Place ?? "");
    }

    private void DeedGathered(string skill)
    {
        string? key = skill switch { "SKILL_LUMBER" => "wood", "SKILL_MINING" => "ore", "SKILL_HALIEUTICS" => "fish", _ => null };
        if (key != null) Deed(key);
    }

    /// <summary>A new scene: a place seen, and at sea or ashore the start or the end of a voyage.</summary>
    private void DeedScene(int scene)
    {
        AchievementMeasures measures = Context.Achievements;
        string number = scene.ToString(CultureInfo.InvariantCulture);
        if (measures.Counts(scene)) DeedMet(AchievementMeasures.Places, number);
        string kind = measures.KindOf(scene);
        // left from land: the port is remembered until she lands somewhere (a battle or a boarding on the way changes nothing)
        if (kind is "offshore" or "ocean")
        {
            if (Character.SailedFrom == 0) Character.SailedFrom = _landScene;
        }
        else if (kind is "city" or "dock" or "suburb" or "island")
        {
            if (Character.SailedFrom != 0 && !SamePort(Character.SailedFrom, scene)) Deed("voyage");
            Character.SailedFrom = 0;
            _landScene = scene;
        }
    }

    private int _landScene;

    /// <summary>Scenes of one port share the number before the last three; Sicily and Mallorca, and the harbours of the American
    /// coast, share one as well and are told apart by the rest.</summary>
    private static bool SamePort(int a, int b)
        => a / 1000 == b / 1000 && (a / 1000 is not (1508 or 1509 or 1603) || (a / 1000 == 1603 ? a == b : a / 10 == b / 10));

    // ---- the pay ----------------------------------------------------------------------------------------------------------

    /// <summary>At login: a record from before the system, or before a new line of the list, is credited once for what it
    /// proves. A bot gets the marks without the pay: two hundred purses at once would push the market.</summary>
    private void CreditOldDeeds()
    {
        if (Character.AchievementsVersion >= AchievementBook.CurrentVersion) return;
        _ = AuthenticatedDiscoveries; // an old save has them worked out here
        EnsureVocation();
        (int steps, long silver, long experience) = AchievementList.CreditOld(Character, Context.Achievements, Rule);
        if (steps == 0 || IsBot) { Save(); return; }
        experience = Math.Min(experience, VocationRule.ToNext(VocationLevel) * Rule.Achievements.OldDeedsPercentOfNextLevel / 100);
        PayAchievementSilver(silver);
        GainVocationExperience(experience, announce: false);
        Character.OldDeedsExp += experience;
        Character.OldDeedsSilver += silver;
        Save();
        SystemMessage(experience > 0
            ? $"Your old deeds have been entered in the Voyage Log: {steps} achievements, {Grouped(experience)} Vocation experience, {Grouped(silver)} silver."
            : $"Your old deeds have been entered in the Voyage Log: {steps} achievements, {Grouped(silver)} silver.");
        SendNotice(JsonSerializer.Serialize(new { Old = true, Count = steps, Exp = experience, Silver = silver, Rows = Array.Empty<object>() }));
        Log.Info(Tag, $"{Name}: {steps} achievements credited from the save, {experience} vocation experience, {silver} silver");
    }

    /// <summary>Once a second: pays what was reached, then tells it when the captain has his hands free.</summary>
    private void TickAchievements(long tick)
    {
        _pipeSeconds = Smoking ? _pipeSeconds + 1 : 0;
        if (_pipeSeconds == QuietSmokeSeconds) Deed("pipe");
        if (IsBot && (tick + ObjectId) % BotAchievementSeconds != 0) return;
        CheckAchievements();
        if (!IsBot) TellAchievements();
    }

    /// <summary>Pays every step the captain has reached, in the list's order.</summary>
    public void CheckAchievements()
    {
        if (Character.AchievementsVersion < AchievementBook.CurrentVersion) return;
        bool any = false;
        // a step's experience can lift the vocation to the next step's goal: that one follows with the next second
        foreach ((AchievementDefinition line, int step) in AchievementList.Reached(Character, Context.Achievements).ToList())
        {
            AchievementStep done = line.Steps[step];
            long experience = Rule.Achievements.Braked(VocationRule, Rule.Achievements.Experience(VocationRule, done.Level, done.Big), VocationLevel);
            long silver = Rule.Achievements.SilverOf(done.Level, done.Big);
            Character.Achieved[line.StepId(step)] = new AchievedStep { Day = Today(), New = !IsBot, Exp = experience, Silver = silver };
            PayAchievementSilver(silver);
            GainVocationExperience(experience, announce: false);
            any = true;
            if (IsBot && done.Big)
            {
                Send(UiPackets.BigDeed(Name, line.NameOf(step)), "(own achievement)");
                Population.BotPopulation.Find(Context)?.NoteAchievement(Name, line.NameOf(step));
            }
            Log.Info(Tag, $"{Name} achieves {line.StepId(step)} ({line.Name}): {experience} vocation experience, {silver} silver");
        }
        if (any) Save();
    }

    /// <summary>What a full purse cannot take goes to the bank.</summary>
    private void PayAchievementSilver(long silver)
    {
        long rest = Math.Max(0, Money + silver - Rule.Economy.SilverCap);
        SetMoney(Money + silver);
        if (rest == 0) return;
        Character.Bank = (int)Math.Min(int.MaxValue, Character.Bank + rest);
        if (PropertyTable.Has("BankMoney")) SetProperty("BankMoney", Character.Bank);
    }

    /// <summary>Fighting on land, at sea, on a deck or in an arena: a notice would only be in the way.</summary>
    private bool HandsFull => InCombat || SeaFighting || InBoardingFight || AwaitingReturn || ArenaDirectory.Of(Context).MatchOf(this) != null;

    /// <summary>One notice for everything reached since the last one. It waits for the end of a fight; the mark stays in the save
    /// until then, so a logout loses nothing.</summary>
    private void TellAchievements()
    {
        if (HandsFull || Character.Achieved.Values.All(done => !done.New)) return;
        var rows = new List<object>();
        long experience = 0, silver = 0;
        string big = "";
        foreach (AchievementDefinition line in AchievementList.Achievements)
            for (int step = 0; step < line.Steps.Count; step++)
            {
                if (!Character.Achieved.TryGetValue(line.StepId(step), out AchievedStep? done) || !done.New) continue;
                rows.Add(new { line.Name, Step = line.Steps.Count > 1 ? step + 1 : 0, Photo = AchievementList.CategoryOf(line)?.Photo ?? 0, line.Id });
                experience += done.Exp;
                silver += done.Silver;
                string name = line.Titled(Text.Translate(line.Name), step);
                if (line.Steps[step].Big) big = line.NameOf(step);
                SystemMessage(done.Exp > 0 ? $"Achievement: {name}. You gain {Grouped(done.Exp)} Vocation experience and {Grouped(done.Silver)} silver."
                    : $"Achievement: {name}. You gain {Grouped(done.Silver)} silver.");
            }
        foreach (AchievedStep done in Character.Achieved.Values) done.New = false;
        if (rows.Count == 0) return;
        SendNotice(JsonSerializer.Serialize(new { Old = false, Count = rows.Count, Exp = experience, Silver = silver, Rows = rows }));
        if (big.Length > 0) TellBigDeed(big);
    }

    /// <summary>The bots standing near hear of a big one; at most one congratulates (OpenVCO.Bots EventReflex).</summary>
    private void TellBigDeed(string achievement)
    {
        foreach (ClientSession bot in Context.World.InScene(Scene).Where(other => other.IsBot && Distance(other) <= OpenVCO.Bots.Behaviours.EventReflex.AudienceRange))
            bot.Send(UiPackets.BigDeed(Name, achievement), $"(big achievement of {Name})");
    }
}
