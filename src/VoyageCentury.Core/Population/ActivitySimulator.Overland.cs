using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>
/// The bots' own overland expeditions (docs/design/expeditions.md 12). A bot stands a few minutes at the Waymaster, is away for the planned
/// time, and stands there again. On the way it has the player's rules by numbers: the same draw of stops, the same enemies fought with its
/// own weapon and armour, the same pay, the same quarter for what it has settled before, the same chances of pieces, effects and supplies.
/// Nobody can meet it on the road: its maps are private copies, so it is not made a full bot while it is away.
/// </summary>
public sealed partial class ActivitySimulator
{
    public const string Overland = "Overland";

    /// <summary>Of a stop that can end in several ways a bot takes one that pays in full this often [ours].</summary>
    private const int OverlandWellPercent = 75;
    /// <summary>What one good effect of the road, or a bad one, does to a bot's fights [ours: near the mean of data/game/overland/effects.json].</summary>
    private const double OverlandFeelingShare = 0.05;
    private const double OverlandBadShare = 0.03;
    /// <summary>A bot sets out when the hardest fight of the road costs it no more than this share of its hit points on average; a bad day
    /// costs half as much again [ours].</summary>
    private const double OverlandDares = 0.65;

    private OverlandBook Roads => OverlandBook.For(_context.Settings);

    /// <summary>It is on the road, where nobody can see it.</summary>
    public static bool IsAway(PopulationActivity? activity) => activity is { Kind: Overland } && activity.Target.StartsWith("road|", StringComparison.Ordinal);

    /// <summary>The countries whose enemies it dares and which still teach it something.</summary>
    private List<OverlandTrip> RoadsFor(CharacterRecord record)
    {
        int own = Math.Max(1, _progress.SkillLevel(record, _progress.FightSkill(record)));
        return Roads.Trips.Where(t => t is { Open: true, Free: false, IsFixed: false } && t.Level <= own + 1 && t.Level >= own - Roads.Rules.WarnLevelsBelow
            && Data.Scenes.Exists(t.Waymaster.Scene)).ToList();
    }

    private double RoadSilver(OverlandTrip trip, int stops)
        => BountyDirectory.Of(_context).LandRate(trip.Level).Silver * (Roads.Length(stops)?.Minutes ?? 0) / 60.0 * Roads.Rules.RewardPercent / 100;

    private int RoadSupplies(OverlandTrip trip, int stops) => (int)BountyDirectory.Round(RoadSilver(trip, stops) * Roads.Rules.SuppliesPercent / 100);

    private void AddOverland(List<(string Kind, double Weight)> options, PopulationBot bot, CharacterRecord record, long now)
    {
        // the hour after an earlier road is over
        record.Buffs?.RemoveAll(b => b.Until > 0 && b.Until <= now && Roads.Effects.Find(b.Key) != null);
        double keen = Interest(bot, "Overland");
        if (keen > 0 && RoadsFor(record).Count > 0) options.Add((Overland, 0.4 * keen));
    }

    private PopulationActivity? PlanOverland(CharacterRecord record, long now, Random random)
    {
        List<OverlandTrip> roads = RoadsFor(record);
        if (roads.Count == 0) return null;
        OverlandTrip trip = roads[random.Next(roads.Count)];
        int roll = random.Next(100);
        int stops = roll < 50 ? 5 : roll < 85 ? 10 : 15;
        while (stops > 5 && RoadDanger(record, trip, stops) > OverlandDares) stops -= 5;
        if (RoadDanger(record, trip, stops) > OverlandDares) return null;
        if (Roads.Length(stops) == null || record.Money < 3L * RoadSupplies(trip, stops)) return null;
        return AtWaymaster(trip, $"out|{trip.Key}|{stops}", now, now + random.Next(90, 240), random);
    }

    /// <summary>What the hardest fight of the road costs it on average, in shares of its hit points.</summary>
    private double RoadDanger(CharacterRecord record, OverlandTrip trip, int stops)
        => OverlandDirectory.RoadDanger(_context, Roads, trip, stops, 1, foe => Fight(record, foe).DamagePerKill / Math.Max(1, MaxHp(record)));

    private List<MonsterDefinition> Foes(OverlandTrip trip, int stops, OverlandFight fight, bool hard)
        => [.. fight.Foes.Where(f => !f.Unless.StartsWith('!')).Select(f => OverlandDirectory.Foe(_context, Roads, trip, stops, 1, f, new OpenVCO.Formats.Scenes.RoomPlace(), hard))];

    /// <summary>All enemies come at once; who is still up strikes while this one falls.</summary>
    private double ShareLost(CharacterRecord record, MonsterDefinition foe, int fallen, int foes) => Fight(record, foe).DamagePerKill / Math.Max(1, MaxHp(record)) * (foes - fallen);

    private static PopulationActivity AtWaymaster(OverlandTrip trip, string target, long start, long end, Random random)
    {
        OverlandGuide at = trip.Waymaster;
        double angle = random.NextDouble() * Math.PI * 2, off = 2 + random.NextDouble() * 1.5;
        PopulationActivity activity = Place(Overland, (at.Scene, at.X + (float)(Math.Cos(angle) * off), at.Y, at.Z + (float)(Math.Sin(angle) * off)), start, end);
        activity.Target = target;
        return activity;
    }

    /// <summary>One leg is over: it sets out, a stop is settled, or it is back and goes its ways.
    /// Target: "out|trip|stops", "road|trip|stops|seed|past|feeling|met,met,...|carried", "back|trip". Amount = the stop, Value = the silver so far.</summary>
    private PopulationActivity? FinishOverland(PopulationBot bot, CharacterRecord record, PopulationActivity a, long at, Random random)
    {
        string[] words = a.Target.Split('|');
        if (words.Length < 2 || Roads.Trip(words[1]) is not { Open: true } trip || words[0] == "back") return null;
        if (words[0] == "out")
        {
            int stops = int.Parse(words[2]), price = RoadSupplies(trip, stops);
            if (record.Money < price) return null;
            _progress.AddMoney(record, -price);
            bot.Count("road begun");
            return OnTheRoad(trip, stops, 1, random.Next(1, int.MaxValue), 0, 0, [], 0, 0, at, random);
        }
        return SettleOnTheRoad(bot, record, a, trip, words, at, random);
    }

    private PopulationActivity OnTheRoad(OverlandTrip trip, int stops, int stop, int seed, int past, int feeling, List<string> met, double carried, long silver, long now, Random random)
    {
        OverlandLength length = Roads.Length(stops)!;
        double minutes = stop >= stops ? length.LastMinutes : (length.Minutes - length.LastMinutes) / (double)Math.Max(1, stops - 1);
        long seconds = (long)(minutes * 60 * (0.8 + random.NextDouble() * 0.4) / Math.Max(0.1, _settings.Pacing));
        PopulationActivity leg = AtWaymaster(trip, $"road|{trip.Key}|{stops}|{seed}|{past}|{feeling}|{string.Join(',', met)}|{(long)carried}", now, now + Math.Max(1, seconds), random);
        leg.Amount = stop;
        leg.Value = silver;
        return leg;
    }

    private PopulationActivity? SettleOnTheRoad(PopulationBot bot, CharacterRecord record, PopulationActivity a, OverlandTrip trip, string[] words, long at, Random random)
    {
        OverlandRules rules = Roads.Rules;
        int stops = int.Parse(words[2]), seed = int.Parse(words[3]), past = int.Parse(words[4]), feeling = int.Parse(words[5]), step = a.Amount;
        List<string> met = words[6].Length == 0 ? [] : [.. words[6].Split(',')];
        double carried = words.Length > 7 ? long.Parse(words[7]) : 0;
        if (!record.OverlandDone.TryGetValue(trip.Key, out OverlandPast? before)) record.OverlandDone[trip.Key] = before = new();
        List<OverlandStop> ways = OverlandDraw.Ways(trip, stops, step, seed, met, before.Last.SelectMany(l => l).ToList(), s => s.After.Length == 0);
        // a price or a need it may not meet: it goes the free way
        if (ways.FindAll(s => s.Need == null) is not { Count: > 0 } free) return Home(bot, record, trip, met, "early", at, random);
        OverlandStop stop = free[random.Next(free.Count)];
        if (stop.Kind is not ("camp" or "last")) met.Add(stop.Key);
        if (stop.Kind == "camp") { bot.Hp = 1; feeling = Math.Max(0, feeling); }
        else bot.Hp = Math.Min(1, bot.Hp + rules.RestPercent / 100.0); // the Packmaster's rest before he goes on
        // before the end of the longest road it may choose the harder fight, as a player may: every second bot that is up to it does
        bool hard = stop.Kind == "last" && !stop.NoPiece && Roads.Length(stops) is { HardAttackPercent: > 0 } && random.Next(2) == 0
            && OverlandDirectory.StopDanger(_context, Roads, trip, stop, stops, 1, true, foe => Fight(record, foe).DamagePerKill / Math.Max(1, MaxHp(record))) <= Math.Min(OverlandDares, bot.Hp * OverlandDares);
        foreach (OverlandFight fight in stop.Fights.Values.Take(stop.IsFight || stop.Kind == "last" ? 1 : 0))
            if (!FightOnTheRoad(bot, record, trip, stops, fight, hard, feeling, at, random)) return Home(bot, record, trip, met, "beaten", at, random);

        bool last = stop.Kind == "last";
        List<KeyValuePair<string, OverlandEnd>> ends = stop.Ends.Where(e => e.Value.Pay > 0).ToList();
        List<KeyValuePair<string, OverlandEnd>> well = ends.FindAll(e => e.Value.Pay >= 100), poor = ends.FindAll(e => e.Value.Pay < 100);
        List<KeyValuePair<string, OverlandEnd>> from = well.Count > 0 && (poor.Count == 0 || random.Next(100) < OverlandWellPercent) ? well : poor;
        long silver = a.Value;
        if (from.Count > 0)
        {
            (string ending, OverlandEnd end) = from[random.Next(from.Count)];
            silver += PayOnTheRoad(bot, record, trip, stops, step, past, stop, end, hard, before, seed, ref carried, at);
            foreach (OverlandFeeling feel in stop.Talk.Where(p => p.Do.End == ending).SelectMany(p => p.Do.Feel))
                feeling += FeelOnTheRoad(record, feel, at);
        }
        else past++;
        if (!last && step < stops) return OnTheRoad(trip, stops, step + 1, seed, past, feeling, met, carried, silver, at, random);
        before.Treasures++;
        bot.Count("road finished");
        bot.Note($"finished {trip.Name}: {stops} stops, {silver} silver", at);
        return Home(bot, record, trip, [.. met, stop.Key], "treasure", at, random);
    }

    private bool FightOnTheRoad(PopulationBot bot, CharacterRecord record, OverlandTrip trip, int stops, OverlandFight fight, bool hard, int feeling, long at, Random random)
    {
        string skill = _progress.FightSkill(record);
        List<MonsterDefinition> foes = Foes(trip, stops, fight, hard);
        double felt = Math.Clamp(1 - feeling * (feeling > 0 ? OverlandFeelingShare : OverlandBadShare), 0.8, 1.2);
        for (int i = 0; i < foes.Count; i++)
            if (!KillOne(bot, record, foes[i], ShareLost(record, foes[i], i, foes.Count) * felt, skill, at, random)) return false;
        return true;
    }

    /// <summary>ClientSession.SettleStop on the record.</summary>
    private long PayOnTheRoad(PopulationBot bot, CharacterRecord record, OverlandTrip trip, int stops, int step, int past, OverlandStop stop, OverlandEnd end, bool hard, OverlandPast before, int seed, ref double carried, long at)
    {
        OverlandRules rules = Roads.Rules;
        bool last = stop.Kind == "last", again = before.Learned.Contains(stop.Kind == "camp" ? "camp " + step : stop.Key);
        string skill = _progress.FightSkill(record);
        double Hunting(int level) => BountyDirectory.Of(_context).LandRate(level).Experience;
        int own = _progress.SkillLevel(record, skill);
        double learns = end.Pay / 100.0 * (again ? rules.AgainPercent / 100.0 : 1);
        long lesson = OverlandPay.Lesson(rules, Skills, trip, stops, Hunting, own, step, past, learns, carried);
        carried += learns * OverlandPay.Carry(rules, Skills, trip, stops, Hunting, own, step, past, carried);
        _progress.GainExperience(record, skill, lesson, vocationShare: false);
        _progress.GainVocation(record, Data.Rules.Vocation.KillShare((int)Math.Min(int.MaxValue, lesson / 2), record.PaidWeapon(skill), record.PaidRoute));
        double share = (last ? 100 - rules.StopsSharePercent : rules.StopsSharePercent / (double)OverlandDraw.Encounters(stops)) / 100 * learns;
        long silver = stop.Kind == "camp" ? 0 : BountyDirectory.Round(RoadSilver(trip, stops) * share);
        _progress.AddMoney(record, (int)silver);
        bot.SilverEarned += silver;
        bool finds = !again || OverlandDraw.Dice(seed, "again " + step).Next(100) < rules.AgainPercent;
        Random dice = OverlandDraw.Dice(seed, "find " + step);
        if (finds) foreach (LootDrop drop in end.Goods) _progress.AddItem(record, drop.Item, OverlandFinds.Amount(drop, dice));
        if (last)
        {
            foreach ((string item, int amount) in OverlandFinds.Chest(trip, dice)) _progress.AddItem(record, item, amount);
            if (OverlandFinds.Gear(trip, stops, dice, hard) is { } gear) _progress.AddCopy(record, OverlandFinds.GearCopy(gear, stops, _context.Data.PriceOf(gear)));
        }
        if (!again) before.Learned.Add(stop.Kind == "camp" ? "camp " + step : stop.Key);
        if (last) before.Learned.Clear();
        int chance = stop.NoPiece ? 0 : last ? Roads.Length(stops)?.PieceChance(hard) ?? 0 : rules.StopPiecePercent;
        if (stop.Kind != "camp" && finds && dice.Next(100) < chance && OverlandFinds.Piece(trip, stop, before, stops, dice) is { } piece)
        {
            if (_progress.AddCopy(record, OverlandFinds.Copy(piece.Item, 1, stops)))
            {
                OverlandFinds.Remember(before, piece.Item, stops);
                bot.Count("road piece");
                bot.Note($"found {Data.NameOf(piece.Item)} on the road", at);
            }
        }
        return silver;
    }

    /// <summary>+1 a good effect, -1 a bad one. The good ones are written down for the hour after the road; the bad ones end with it.</summary>
    private int FeelOnTheRoad(CharacterRecord record, OverlandFeeling feel, long at)
    {
        if (Roads.Effects.Find(feel.Effect) is not { } effect) return 0;
        if (effect.Debuff) return -1;
        record.Buffs ??= [];
        if (record.Buffs.RemoveAll(b => b.Key == effect.Key) == 0 && record.Buffs.Count(b => Roads.Effects.Find(b.Key) != null) >= Roads.Effects.MostGood) return 0;
        record.Buffs.Add(new SavedBuff { Key = effect.Key, Left = Roads.Effects.AfterSeconds, Until = at + 3 * 3600, Why = feel.Why });
        return 1;
    }

    private PopulationActivity Home(PopulationBot bot, CharacterRecord record, OverlandTrip trip, List<string> met, string ending, long at, Random random)
    {
        OverlandPast past = record.OverlandDone[trip.Key];
        past.Runs++;
        past.Ending = ending;
        past.Last.Insert(0, met);
        if (past.Last.Count > 2) past.Last.RemoveRange(2, past.Last.Count - 2);
        foreach (SavedBuff buff in (record.Buffs ?? []).Where(b => Roads.Effects.Find(b.Key) != null && b.Until > at)) buff.Until = at + Roads.Effects.AfterSeconds;
        if (ending == "beaten") bot.Count("road lost");
        return AtWaymaster(trip, $"back|{trip.Key}", at, at + random.Next(60, 200), random);
    }
}
