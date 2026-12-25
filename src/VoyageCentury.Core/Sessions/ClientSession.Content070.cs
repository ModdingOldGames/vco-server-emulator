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
    public const int PirateLairOption = 608;
    public const int ColonyVisitOption = 610;
    public const int ColonyStatusOption = 611;
    public const int ColonyLevelOption = 612;
    /// <summary>Found a colony of style n: option FirstColonyStyleOption + n (1-4).</summary>
    public const int FirstColonyStyleOption = 620;

    public int OwnedAnywhereOf(string name) => OwnedAnywhere(name);

    public void TakeOwnedAnywhere(string name, int count) => TakeOwned(name, count, "(handed over)");

    private static string TodayKey => GameClock.Now.ToString("yyyy-MM-dd");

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

    private bool IsLairEntrance(NpcDefinition npc) => IsV070 && npc.Scene == 1601002 && npc.Name == "Hell Messenger";
    private bool IsHiddenVaultChest(NpcDefinition npc) => npc.Scene == InstanceDirectory.Vault &&
        InstanceDirectory.Of(Context).IsLair(Copy) && npc.Extra.Any(e => e.Option == TreasureChestOption);

    /// <summary>Hurricane Island, 6F. The entrance chest starts the chain. The four numbered
    /// chests must be opened in order. Progress belongs to the party copy, not the player.</summary>
    public string OpenTreasureChest(int chest)
    {
        KeyRule070 keys = Context.Data.Research070.Keys;
        var copy = InstanceDirectory.Of(Context).Copy(Copy);
        if (Scene != keys.ChestScene || copy?.Definition.Key != "hurricane" ||
            !Context.Data.Npcs.TryGetValue(chest, out var npc) || npc.Scene != Scene ||
            !npc.Extra.Any(e => e.Option == TreasureChestOption)) return "There is no chest here.";
        var opened = copy.OpenedChests;
        if (opened.Contains(chest)) return "The chest is empty.";
        if (npc.Name == "Treasure Chest (entrance)")
        {
            if (!GiveItem(keys.ChestKey, 1)) return "Your bag is full.";
            opened.Add(chest);
            return $"The chest opens by itself. Take the {Context.Data.NameOf(keys.ChestKey)} to Treasure Chest 1. Open the others in order.";
        }
        if (opened.Count == 0 || OwnedAnywhereOf(keys.ChestKey) <= 0)
            return $"The chest is locked. It needs a {Context.Data.NameOf(keys.ChestKey)}.";
        if (npc.Name != $"Treasure Chest {opened.Count}")
        {
            TakeOwnedAnywhere(keys.ChestKey, 1);
            return "The wrong lock breaks the key. The chest stays shut.";
        }
        opened.Add(chest);
        // All links use the same inventory icon and name. Retain the key between locks so
        // a full bag cannot strand the party when a chest replaces it with the next key.
        bool last = opened.Count == keys.Chests;
        if (last) TakeOwnedAnywhere(keys.ChestKey, 1);
        DropLoot(new MonsterDefinition { Name = "Treasure Chest", Loot = "hurricane-6f-chest", Scene = Scene });
        return last ? "You have opened the last treasure chest." :
            $"You find treasure and the key to Treasure Chest {opened.Count}.";
    }

    /// <summary>After an arena match and between its rounds: full health; at sea hull and sails repaired and the wounded sailors
    /// fit again, else the loser of a round had no gunner for the next (nobody dies in the arena).</summary>
    public void RestoreAfterArena()
    {
        SetHp(MaxHp);
        if (!AtSea) return;
        if (ShipHull < ShipHullMax) SetShipHull(ShipHullMax);
        if (ShipSail < FleetSailMax) SetShipSail(FleetSailMax);
        if (Character.SailorsWounded > 0) SetSailors(Character.Sailors + Character.SailorsWounded, 0);
    }

    private ArenaDirectory Arenas => ArenaDirectory.Of(Context);

    private ColonyDirectory ColonyBook => ColonyDirectory.Of(Context);

    /// <summary>Options of the 0.70 NPCs (instance envoys, arena manager, colonial ministers); true when handled.</summary>
    public bool HandleContent070Option(int target, int option)
    {
        if (HandleFeeds070Option(target, option)) return true;
        if (HandleEventOption(target, option)) return true;
        if (HandleTreasureOption(target, option)) return true;
        if (HandleJewelExchangeOption(target, option)) return true;
        string reply;
        switch (option)
        {
            case InstanceInfoOption:
                reply = string.Join(" ", InstanceDirectory.Of(Context).Data.Instances.Select(i =>
                    $"{i.Name}: {(i.Skill.Length > 0 ? "Bare-handed Fighting" : "profession")} level {i.MinLevel}{(i.MaxLevel > 0 ? "-" + i.MaxLevel : "+")}"
                    + (i.EntryItem.Length > 0 ? $", {Context.Data.NameOf(i.EntryItem)}" : "") + (i.TeamRequired ? ", a team" : "") + (i.TeamMax > 0 ? $", up to {i.TeamMax} players" : "") + "."));
                break;
            case InstanceResetOption:
                reply = InstanceDirectory.Of(Context).Reset(this);
                break;
            case GraveKeyOption:
                reply = ExchangeGuardianHearts();
                break;
            case PirateLairOption:
                if (TalkingTo != target || !Context.Data.Npcs.TryGetValue(target, out var messenger) ||
                    Scene != messenger.Scene || !IsLairEntrance(messenger)) return true;
                if (!InstanceDirectory.Of(Context).AdmitLair(this)) return true;
                CloseMenu();
                Travel(InstanceDirectory.Vault);
                return true;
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
                    : $"Heroes of the arena: {string.Join(", ", top.Select((r, i) => $"{i + 1}. {r.Name} {r.Points} ({r.Wins}-{r.Losses})"))}";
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
        Send(NpcMenuPacket(target,
        [
            (DialogueEntry.Text, 0, reply),
            (DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"),
        ]), "(0.70 dialogue)");
        return true;
    }
}
