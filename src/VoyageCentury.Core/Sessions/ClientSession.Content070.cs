using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// 0.70 systems on the player's side: instance entries, arena matches and colonies (InstanceDirectory, ArenaDirectory,
/// ColonyDirectory) and the dialogue options their NPCs offer. docs/instances-colonies-arenas.md.
/// </summary>
public sealed partial class ClientSession
{
    // Raw option numbers 600-649 (shipyard 120-179, guild 200-239 and fleet 240-279 options are taken).
    public const int InstanceInfoOption = 600;
    public const int ArenaLandOption = 601;
    public const int ArenaSeaOption = 602;
    public const int ArenaLeaveOption = 603;
    public const int ArenaRankingOption = 604;
    public const int InstanceResetOption = 605;
    /// <summary>Hurricane 3F: 4 Guardian's Hearts for a Key to grave (research secC #3 [high]).</summary>
    public const int GraveKeyOption = 606;
    /// <summary>Hurricane 6F: open a treasure chest (research secC #6 [high]: the entrance chest is free and yields a key).</summary>
    public const int TreasureChestOption = 607;
    public const int ColonyVisitOption = 610;
    public const int ColonyStatusOption = 611;
    public const int ColonyLevelOption = 612;
    /// <summary>Found a colony of style n: option FirstColonyStyleOption + n (1-4).</summary>
    public const int FirstColonyStyleOption = 620;

    public int OwnedAnywhereOf(string name) => OwnedAnywhere(name);

    public void TakeOwnedAnywhere(string name, int count) => TakeOwned(name, count, "(handed over)");

    private static string TodayKey => DateTime.Now.ToString("yyyy-MM-dd");

    public int InstanceEntriesToday(string key)
        => Character.InstanceRuns.TryGetValue(key, out string? value) && value.StartsWith(TodayKey + ":", StringComparison.Ordinal)
            && int.TryParse(value[(TodayKey.Length + 1)..], out int count) ? count : 0;

    public void CountInstanceEntry(string key)
    {
        Character.InstanceRuns[key] = $"{TodayKey}:{InstanceEntriesToday(key) + 1}";
        Save();
    }

    /// <summary>Four Guardian's Hearts (one Cliff Valley Guardian a copy) make a Key to grave for the 4th floor.</summary>
    public string ExchangeGuardianHearts()
    {
        KeyRule070 keys = Context.Data.Research070.Keys;
        int hearts = OwnedAnywhereOf(keys.HeartItem);
        if (hearts < keys.HeartsPerKey)
            return $"Bring me {keys.HeartsPerKey} {Context.Data.NameOf(keys.HeartItem)} (you have {hearts}): only one Cliff Valley Guardian lives in each copy of the valley.";
        TakeOwnedAnywhere(keys.HeartItem, keys.HeartsPerKey);
        if (!GiveItem(keys.KeyItem, 1)) return "Your bag is full.";
        return $"Here is the {Context.Data.NameOf(keys.KeyItem)}: it opens the Ancient Grave.";
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ServerContext, HashSet<(int Copy, int Chest)>> OpenedChests = new();

    /// <summary>
    /// Hurricane 6F chests (research secC #6 [high]): five a copy; the one at the entrance opens without a key and holds a
    /// second Key to Treasure Chest, each of the four platform chests takes a key, and an attempt can fail and still use the key
    /// (ChestFailPercent [server]). A chest opens once per copy.
    /// </summary>
    public string OpenTreasureChest(int chest)
    {
        KeyRule070 keys = Context.Data.Research070.Keys;
        if (Scene != keys.ChestScene) return "There is no chest here.";
        HashSet<(int Copy, int Chest)> opened = OpenedChests.GetValue(Context, _ => []);
        if (opened.Contains((Copy, chest))) return "The chest is empty.";
        bool entrance = Context.Data.Npcs.TryGetValue(chest, out NpcDefinition? npc) && npc.Name.Contains("entrance", StringComparison.OrdinalIgnoreCase);
        if (entrance)
        {
            opened.Add((Copy, chest));
            return GiveItem(keys.ChestKey, 1) ? $"The chest opens by itself: inside lies a {Context.Data.NameOf(keys.ChestKey)}." : "Your bag is full.";
        }
        if (OwnedAnywhereOf(keys.ChestKey) <= 0) return $"The chest is locked: it needs a {Context.Data.NameOf(keys.ChestKey)}.";
        TakeOwnedAnywhere(keys.ChestKey, 1);
        if (Random.Shared.Next(100) < keys.ChestFailPercent) return "The lock jams and the key breaks. The chest stays shut.";
        opened.Add((Copy, chest));
        var loot = new MonsterDefinition { Name = "Treasure Chest", Loot = "hurricane-6f-chest", Scene = Scene };
        List<(string Item, int Amount)> found = DropLoot(loot);
        return found.Count == 0 ? "The chest opens: it is empty." : "The chest opens.";
    }

    /// <summary>After an arena match: full health, the ship repaired (nobody dies in the arena).</summary>
    public void RestoreAfterArena()
    {
        SetHp(MaxHp);
        if (AtSea && ShipHull < ShipHullMax) SetShipHull(ShipHullMax);
    }

    private ArenaDirectory Arenas => ArenaDirectory.Of(Context);

    private ColonyDirectory ColonyBook => ColonyDirectory.Of(Context);

    /// <summary>Options of the 0.70 NPCs (instance envoys, arena manager, colonial ministers); true when handled.</summary>
    public bool HandleContent070Option(int target, int option)
    {
        if (HandleFeeds070Option(target, option)) return true;
        if (HandleEventOption(target, option)) return true;
        if (HandleTreasureOption(target, option)) return true;
        string reply;
        switch (option)
        {
            case InstanceInfoOption:
                reply = string.Join(" ", InstanceDirectory.Of(Context).Data.Instances.Select(i =>
                    $"{i.Name}: {(i.Skill.Length > 0 ? "Bare-handed Fighting" : "profession")} level {i.MinLevel}{(i.MaxLevel > 0 ? "-" + i.MaxLevel : "+")}"
                    + (i.EntryItem.Length > 0 ? $", {Context.Data.NameOf(i.EntryItem)}" : "") + (i.TeamMax > 0 ? $", up to {i.TeamMax} players" : "") + "."));
                break;
            case InstanceResetOption:
                reply = InstanceDirectory.Of(Context).Reset(this);
                break;
            case GraveKeyOption:
                reply = ExchangeGuardianHearts();
                break;
            case TreasureChestOption:
                reply = OpenTreasureChest(target);
                break;
            case ArenaLandOption:
            case ArenaSeaOption:
                CloseMenu();
                reply = Arenas.Join(this, option == ArenaSeaOption);
                if (reply.Length == 0) return true;
                SystemMessage(reply, SystemMessageKind.Prompt);
                break;
            case ArenaLeaveOption:
                reply = Arenas.Leave(this);
                break;
            case ArenaRankingOption:
                if (IsV070) ShowArenaHistory(0);
                var top = Arenas.Ranking().Take(5).ToList();
                reply = top.Count == 0 ? "Nobody has fought in the arena yet."
                    : "Arena heroes: " + string.Join(", ", top.Select((r, i) => $"{i + 1}. {r.Name} {r.Points} pts ({r.Wins}-{r.Losses})")) + ".";
                break;
            case ColonyVisitOption:
                ColonyRecord? own = GuildDirectory.Of(Context, Name) is { } guild ? ColonyBook.OfGuild(guild.Name) : null;
                if (own == null)
                {
                    reply = "Your guild has no colony.";
                    break;
                }
                CloseMenu();
                reply = ColonyBook.Visit(this, own);
                if (reply.Length == 0) return true;
                break;
            case ColonyStatusOption:
                ColonyRecord? mine = GuildDirectory.Of(Context, Name) is { } g ? ColonyBook.OfGuild(g.Name) : null;
                reply = mine == null ? "Your guild has no colony." : string.Join(" ", ColonyBook.Requirements(mine));
                break;
            case ColonyLevelOption:
                reply = ColonyBook.LevelUp(this);
                break;
            case > FirstColonyStyleOption and <= FirstColonyStyleOption + 4:
                reply = ColonyBook.Found(this, option - FirstColonyStyleOption, 0, "");
                break;
            default:
                return false;
        }
        Send(ChatPackets.NpcDialogue(target,
        [
            (DialogueEntry.Text, 0, reply),
            (DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"),
        ]), "(0.70 dialogue)");
        return true;
    }
}
