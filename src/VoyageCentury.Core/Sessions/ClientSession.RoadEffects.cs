using System.Text.Json;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// What an overland expedition leaves in people (docs/design/expeditions.md 6.5): a step can do everybody on the road good or harm. A bad
/// effect ends with the expedition, however it ends; a good one stays one hour longer. They are ordinary buffs (saved, shown, summed up as
/// such) with a mark that they belong to a road. Whoever has the mark and is on no road loses it within a second, so none can stay stuck.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>He or somebody of his party is on an overland expedition.</summary>
    private bool OnTheRoadNow => Character.Overland != null || Team is { } team && team.Members.Any(m => m != this && m.Character.Overland != null);

    public bool HasRoadEffect(string key) => _buffs.TryGetValue(key, out ActiveBuff? buff) && buff.Road;

    private int _roadTurn;

    /// <summary>The good or the bad effects of the road he has now, the oldest first.</summary>
    public IEnumerable<BuffDefinition> RoadEffects(bool bad) => _buffs.Values.Where(b => b.Definition.Debuff == bad && Overland.Book.Effects.Find(b.Definition.Key) != null).OrderBy(b => b.Turn).Select(b => b.Definition);

    /// <summary>Seconds left of the hour after a road; 0 = he has not got it, or the road still goes on.</summary>
    public int RoadEffectSeconds(string key) => _buffs.TryGetValue(key, out ActiveBuff? buff) && !buff.Road ? SecondsLeft(buff) : 0;

    /// <summary>What an answer may leave in everybody, said beside it before it is chosen.</summary>
    private IEnumerable<string> RoadHints(OverlandStop stop, OverlandAnswer answer) => RoadHints(Overland.Book.Effects, stop, answer);

    public static IEnumerable<string> RoadHints(OverlandEffects book, OverlandStop stop, OverlandAnswer answer)
    {
        if (stop.Kind == "riddle" && answer.Check == null) yield break; // the hint would say which answer is the right one
        bool Feels(string page, bool bad) => page.Length > 0 && stop.Page(page)?.Do.Feel.Any(f => book.Find(f.Effect)?.Debuff == bad) == true;
        if (Feels(answer.To, bad: false)) yield return answer.Check != null ? "If it works, it does you good for the whole expedition" : "It does you good for the whole expedition";
        if (Feels(answer.To, bad: true)) yield return "It stays with you to the end of the expedition";
        if (answer.Check != null && Feels(answer.Else, bad: true)) yield return "If it fails, that stays with you to the end of the expedition";
    }

    private void FeelOnTheRoad(OverlandDirectory.Live live, OverlandFeeling feeling)
    {
        foreach (ClientSession member in OnTheRoad(live).ToList()) member.TakeRoadEffect(feeling.Effect, feeling.Why);
    }

    /// <summary>Gives him an effect of the road. The same one again is only renewed, its opposite goes, and of more than the most the oldest goes.</summary>
    public bool TakeRoadEffect(string key, string why)
    {
        OverlandEffects book = Overland.Book.Effects;
        if (book.Find(key) is not { } effect || Context.Data.Buffs.Find(key) is not { } definition || !InWorld) return false;
        RemoveBuff(effect.Opposite);
        if (!_buffs.TryGetValue(key, out ActiveBuff? active))
        {
            List<string> old = RoadEffects(effect.Debuff).Select(d => d.Key).ToList();
            for (int i = 0; i <= old.Count - (effect.Debuff ? book.MostBad : book.MostGood); i++) RemoveBuff(old[i]);
            _buffs[key] = active = new ActiveBuff { Definition = definition, Source = "overland" };
        }
        active.Road = true;
        active.Turn = ++_roadTurn;
        active.Why = why;
        ShowBuff(active, replace: true);
        if (BuffChangesStats(definition)) RefreshStats();
        SystemMessage(effect.Debuff ? $"{effect.Title}, {why}: {effect.Text} Until the end of the expedition." : $"{effect.Title}, {why}: {effect.Text} Until one hour after the expedition.", effect.Debuff ? SystemMessageKind.Prompt : SystemMessageKind.Gain);
        Log.Info(Tag, $"{Name}: road effect {key}, {why}");
        return true;
    }

    /// <summary>The bad ones go: by a rest at a camp, a page, or somebody who knows medicine.</summary>
    private void EaseRoadEffects(OverlandDirectory.Live live)
    {
        foreach (ClientSession member in OnTheRoad(live).ToList())
            foreach (BuffDefinition bad in member.RoadEffects(bad: true).ToList())
            {
                member.RemoveBuff(bad.Key);
                member.SystemMessage($"{bad.Title}: that is over.", SystemMessageKind.Gain);
            }
    }

    /// <summary>The road is over: the bad effects go, for the good ones the hour begins.</summary>
    public void EndRoadEffects()
    {
        foreach (ActiveBuff buff in _buffs.Values.Where(b => b.Road).ToList())
        {
            if (buff.Definition.Debuff) { RemoveBuff(buff.Definition.Key); continue; }
            buff.Road = false;
            buff.Ends = EndOf(buff.Definition, Overland.Book.Effects.AfterSeconds);
            ShowBuff(buff, replace: true);
        }
    }

    /// <summary>The client's effect list does not know these: title, text, reason and picture go out before the row.</summary>
    private void DescribeRoadEffect(ActiveBuff buff, IEnumerable<ClientSession> to)
    {
        if (Overland.Book.Effects.Find(buff.Definition.Key) is not { } effect) return;
        string json = JsonSerializer.Serialize(new { effect.Key, effect.Debuff, effect.Title, effect.Text, buff.Why, effect.Icon, buff.Road });
        foreach (ClientSession session in to) session.SendJson("RoadEffect", "Effect", json);
    }
}
