using System.Globalization;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

public sealed class SocialCommands : ITextCommand
{
    public IEnumerable<string> Names => ["AddFriend", "RemoveFriend", "AddBlacklist", "RemoveBlacklist"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length < 2) return false;
        SortedSet<string> names = words[0].Contains("Friend") ? session.Character.Friends : session.Character.Blacklist;
        if (words[0].StartsWith("Add", StringComparison.Ordinal))
        {
            names.Add(words[1]);
            if (words[0] == "AddFriend") VoyageCentury.Core.Population.BotPopulation.Find(session.Context)?.Befriend(words[1]);
        }
        else names.Remove(words[1]);
        session.Save();
        session.SendSocialTables();
        session.SystemMessage($"{words[0]}: {words[1]}");
        return true;
    }
}

public sealed class GroupCommands : ITextCommand
{
    public IEnumerable<string> Names => ["TeamInvite", "JoinCons", "CreateCons", "KickOut", "TeamObj"];

    public bool Execute(ClientSession session, string[] words)
    {
        session.SystemMessage("Teams and guilds are not available on this server yet.");
        return true;
    }
}

public sealed class BankCommands : ITextCommand
{
    public IEnumerable<string> Names => ["DepositMoney", "EncashMoney"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length != 2 || !int.TryParse(words[1], out int amount) || amount < 0) return false;
        if (words[0] == "DepositMoney") session.Deposit(amount);
        else session.Withdraw(amount);
        return true;
    }
}

public sealed class DoActionCommand : ITextCommand
{
    public IEnumerable<string> Names => ["DoAction"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length is not (2 or 3)) return false;
        if (words[1] == ClientSession.SmokeEmote)
        {
            session.ToggleSmoking();
            return true;
        }
        int action = session.Context.Data.Actions.Resolve(words[1]);
        // "DoAction <code> <ms>" (QA, "/cmd DoAction 302 3000"): the timed form, 0x30 TimedAction
        if (action >= 0 && words.Length == 3 && int.TryParse(words[2], out int milliseconds)) session.PlayTimedAction(action, milliseconds, "(timed emote)");
        else if (action >= 0) session.PlayAction(action, "(emote)");
        Log.Debug(session.Tag, $"{session.Name} emote {words[1]} (action {action})");
        return true;
    }
}

public sealed class AdjShipSpeedCommand : ITextCommand
{
    public IEnumerable<string> Names => ["AdjShipSpeed"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length != 2) return false;
        if (float.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float fraction) && float.IsFinite(fraction))
        {
            session.SetSail(fraction);
            Log.Debug(session.Tag, $"{session.Name} sail {session.Sail:F2}");
        }
        return true;
    }
}

/// <summary>"SetTitle &lt;title&gt;" (the Society tab's title box): one of the titles the captain holds; "SetTitle" alone is
/// the box's first entry and shows no title [RE wn_3dwnd CDlgRole: entry 0 sends an empty name].</summary>
public sealed class SetTitleCommand : ITextCommand
{

    public IEnumerable<string> Names => ["SetTitle"];

    public bool Execute(ClientSession session, string[] words)
    {
        string title = string.Join(' ', words.Skip(1));
        if (title.Length > 0 && !session.Character.Titles.Contains(title))
        {
            session.SystemMessage("You do not hold this title.");
            return true;
        }
        session.Character.Title = title;
        session.SetProperty("Title", title, visibleToOthers: true);
        session.Save();
        return true;
    }
}

public sealed class GetPlayerInfoCommand : ITextCommand
{
    public IEnumerable<string> Names => ["GetPlayerInfo"];

    public bool Execute(ClientSession session, string[] words)
    {
        ClientSession? other = words.Length > 1 ? session.Context.World.FindPlayer(words[1]) : session;
        if (other == null) session.SystemMessage($"{words[1]} is not online.");
        else if (other == session) session.SystemMessage($"{session.Name}: total skill level {session.TotalSkillLevel}, {session.Money:N0} silver, reputation {session.Character.Reputation}, rank {session.Character.Rank}");
        else session.SystemMessage($"{other.Name}: total skill level {other.TotalSkillLevel}, in scene {other.Scene}");
        return true;
    }
}

public sealed class ShipCommands : ITextCommand
{
    public IEnumerable<string> Names => ["BuySailor", "FireSailor", "Repair"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words[0] == "Repair")
        {
            session.RepairShip();
            return true;
        }
        if (words.Length != 2 || !int.TryParse(words[1], out int count) || count <= 0) return false;
        if (words[0] == "BuySailor") session.HireSailors(count);
        else session.FireSailors(count);
        return true;
    }
}

public sealed class SendMoneyCommand : ITextCommand
{
    public IEnumerable<string> Names => ["SendMoney"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length != 3) return false;
        string name = words[1];
        if (!int.TryParse(words[2], out int amount))
        {
            if (!int.TryParse(words[1], out amount)) return false;
            name = words[2];
        }
        ClientSession? receiver = session.Context.World.FindPlayer(name);
        if (receiver == null || receiver == session)
        {
            session.SystemMessage($"{name} is not online.");
        }
        else if (amount <= 0 || amount > session.Money)
        {
            session.SystemMessage("Not enough money.");
        }
        else
        {
            session.SetMoney(session.Money - amount);
            receiver.SetMoney(receiver.Money + amount);
            session.Save();
            receiver.Save();
            session.SystemMessage($"You sent {amount} gold to {receiver.Name}.");
            receiver.SystemMessage($"{session.Name} sent you {amount} gold.");
            Log.Info(session.Tag, $"{session.Name} sends {amount} gold to {receiver.Name}");
        }
        return true;
    }
}

public sealed class UnlayCommand : ITextCommand
{
    public IEnumerable<string> Names => ["Unlay"];

    public bool Execute(ClientSession session, string[] words)
        => words.Length == 2 && int.TryParse(words[1], out int slot) && session.MoveGear(ViewId.Equipped, slot);
}

/// <summary>[OpenVCO] "WearHand view slot hand article": a weapon dropped on the cell of one hand; "SwapHands": the weapons of both hands
/// change places (ClientSession.DualWield.cs).</summary>
public sealed class HandsCommand : ITextCommand
{
    public IEnumerable<string> Names => ["WearHand", "SwapHands"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words[0] == "SwapHands")
        {
            session.SwapHands();
            return true;
        }
        return words.Length == 5 && Arguments.Numbers(words[..4], 3, out int[] values) && session.WearInHand(values[0], values[1], values[2], words[4]);
    }
}

public sealed class ChannelChatCommand : ITextCommand
{
    private static readonly Dictionary<string, string> Channels = new()
    {
        ["c1"] = "Channel 1", ["c2"] = "Channel 2", ["c4"] = "Channel 4", ["c6"] = "Channel 6",
        ["c7"] = "Channel 7", ["c8"] = "Channel 8", ["c9"] = "Channel 9",
    };

    public IEnumerable<string> Names => [.. Channels.Keys, "c5"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length < 2) return true;
        if (words[0] == "c5")
        {
            if (words.Length < 3) return true;
            string whisper = string.Join(' ', words.Skip(2));
            ClientSession? receiver = session.Context.World.FindPlayer(words[1]);
            if (receiver == null)
            {
                session.SystemMessage($"{words[1]} is not online.");
                return true;
            }
            receiver.SystemMessage($"[Whisper] {session.Name}: {whisper}", SystemMessageKind.Prompt);
            session.SystemMessage($"[Whisper to {receiver.Name}] {whisper}", SystemMessageKind.Prompt);
            Log.Info(session.Tag, $"{session.Name} whispers to {receiver.Name}: {whisper}");
            return true;
        }
        string text = string.Join(' ', words.Skip(1));
        string line = $"[{Channels[words[0]]}] {session.Name}: {text}";
        foreach (ClientSession other in session.Context.World.Sessions.ToList())
            other.SystemMessage(line, SystemMessageKind.Prompt);
        Log.Info(session.Tag, $"{session.Name} on {words[0]}: {text}");
        return true;
    }
}

public sealed class MotionCommands : ITextCommand
{
    public IEnumerable<string> Names => ["3DWALK", "3DRUN", "3DST", "3DCS"];

    public bool Execute(ClientSession session, string[] words)
    {
        switch (words[0])
        {
            case "3DWALK":
                session.SetWalking(true);
                return true;
            case "3DRUN":
                session.SetWalking(false);
                return true;
            case "3DST" when words.Length == 3
                && float.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                && float.TryParse(words[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z)
                && float.IsFinite(x) && float.IsFinite(z):
                session.StopAt(x, z);
                return true;
            case "3DCS":
                // The client's combat target (named by 3DCO) left the scene.
                session.StopAutoAttack();
                return true;
            default:
                return false;
        }
    }
}

public sealed class TakeUpCommand : ITextCommand
{
    public IEnumerable<string> Names => ["TakeUp"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length != 4 || !int.TryParse(words[1], out int view) || !int.TryParse(words[2], out int index)
            || !int.TryParse(words[3], out int count)) return false;
        if (view == ViewId.Warehouse)
        {
            session.WarehouseTake(index, count);
            return true;
        }
        if (!session.TryBagStack(view, index, out var item)) return true;
        Persistence.ItemStack taken = item.Clone();
        taken.Amount = Math.Clamp(count, 1, item.Amount);
        session.SetHand(taken, view, index);
        return true;
    }
}

public sealed class WorldActionCommands : ITextCommand
{
    public IEnumerable<string> Names => ["VoyageLog", "Talk", "Bounty", "Search", "Gather", "Fish", "GoHome", "AutoDrive", "Helm", "scan", "AskSit", "SwiftStride", "WeaponsAway"];

    public bool Execute(ClientSession session, string[] words)
    {
        switch (words[0])
        {
            case "VoyageLog":
                session.VoyageLog(words);
                return true;
            case "Talk":
                session.TalkCommand(words);
                return true;
            case "Bounty":
                session.BountyCommand(words);
                return true;
            case "Gather":
                if (!session.TryGather()) session.SystemMessage("There is nothing to gather here. Look for a mining, timber-felling or agricultural district.");
                return true;
            case "Fish":
                // the Command window's At Sea "Fish" (bots and the Harvest script keep sending "Gather")
                session.FishHere();
                return true;
            case "Search":
            case "scan":
                // "scan": the On Land magnifier (window fun.ini fun20 "Left-click to search for treasures"); the client has no
                // handler of its own for it [RE]. At a cross it digs, near one it gives the hint; else it works the district the
                // player stands in when he has the trade and its tool, else searches around.
                if ((session.AtACross() || session.NearACross()) && session.TreasureExplore(always: false)) return true;
                if (session.TryGather(onlyIfAble: true)) return true;
                // with a treasure map: the land Explore skill (ClientSession.Treasure)
                if (session.TreasureExplore(always: false)) return true;
                // ActGroup 315 "search" (search0, search9 ...), not 216 (wave0_1)
                session.PlayAction(session.Context.Data.Actions.IndexOf("315") is >= 0 and int search ? search : 0, "(search)");
                session.SystemMessage("You search the area but find nothing. A treasure map shows where to look.");
                return true;
            case "GoHome":
                // 0.70 "Teleport Back" after a sinking: the respawn in the last port (not the start city).
                if (session.TeleportBackAfterDefeat() || session.TeleportBackAfterSinking()) return true;
                if (words.Length > 1 && words[1] == "Dead") return true; // delayed click after a teammate's revival
                if (session.SceneLocked()) return true;
                session.ReturnHome();
                return true;
            case "AskSit":
                // The On Land "Rest" icon (window/fun.ini fun12); audit 3 logged it as MISSING.
                session.AskSit();
                return true;
            case "SwiftStride":
                // ours (ClientSession.SwiftStride.cs): "SwiftStride" switches, "SwiftStride 1" / "SwiftStride 0" set it
                session.ToggleSwiftStride(words.Length > 1 ? words[1] == "1" : null);
                return true;
            case "WeaponsAway":
                // ours (ClientSession.WeaponsAway.cs, the Z key): "WeaponsAway" switches, "WeaponsAway 1" / "WeaponsAway 0" set it
                session.PutWeaponsAway(words.Length > 1 ? words[1] == "1" : null);
                return true;
            case "Helm":
                // ours (ClientSession.Helm.cs, the arrow keys at sea): "Helm -1" port, "Helm 1" starboard, "Helm 0" amidships
                session.SetHelm(words.Length > 1 && int.TryParse(words[1], out int helm) ? helm : 0);
                return true;
            case "AutoDrive":
                session.SetSailOrAnchor(words.Length > 1 && words[1] == "1");
                return true;
            default:
                return false;
        }
    }
}

public sealed class SlashCommands
{
    public void Execute(ClientSession session, string[] words, CommandRouter router)
    {
        switch (words[0])
        {
            case "/help" or "/cheats":
                CommandHelp.Show(session, words);
                break;
            case "/giveship" when words.Length >= 2:
                session.GiveShip(string.Join(' ', words[1..]));
                break;
            case "/company":
                if (words.Length != 3 || !int.TryParse(words[2], out int companyRank) || !session.GiveCompanyRank(words[1], companyRank)) CommandHelp.Show(session, ["/help", "company"]);
                break;
            case "/companyship":
                if (words.Length != 3 || !int.TryParse(words[2], out int shipGrade) || !session.GiveCompanyShip(words[1], shipGrade)) CommandHelp.Show(session, ["/help", "companyship"]);
                break;
            case "/prologue":
                session.StartPrologue();
                break;
            case "/room" when words.Length == 3 && words[1] == "use":
                session.UseInRoom(words[2]);
                break;
            case "/room" when words.Length == 2 && words[1] == "nocamps":
                session.ShowsCamps = false; // his files are damaged: what he does not see must not stop him
                break;
            case "/overland":
                session.OverlandCommand(words);
                break;
            case "/roomstate" when words.Length is 1 or 3:
                session.SetRoomState(words.Length > 1 ? words[1] : "", words.Length > 1 ? words[2] : "");
                break;
            case "/room" when words.Length == 2 && words[1] == "out":
                session.LeaveUnreadableRoom();
                break;
            case "/charmodel" when words.Length == 2:
                session.SetCharacterModel(words[1]);
                break;
            case "/talk" when words.Length == 2 && int.TryParse(words[1], out int npcId)
                && session.Context.Data.FindNpc(npcId) is { } npc:
                if (npc.Board.Length > 0) { session.OpenBountyBoard(npc); break; }
                session.OnNpcTalked(npc.Id);
                session.Talk(npc);
                break;
            case "/opt" when words.Length >= 2 && int.TryParse(words[1], out int option):
                session.ChooseOption(words.Length > 2 && int.TryParse(words[2], out int optionTarget) ? optionTarget : session.TalkingTo,
                    (DialogueAction)option);
                break;
            case "/tp" when words.Length is 3 or 4
                && float.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float tpX)
                && float.TryParse(words[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float tpZ):
                session.TeleportTo(tpX, tpZ);
                // "/tp x z hold": a ship put down inside a sea exit stays (held like an arrival point) until it sails out.
                if (words.Length == 4 && words[3] == "hold") session.HoldSeaExits();
                break;
            case "/cmd" when words.Length >= 2:
                if (!router.Execute(session, words[1..])) session.SystemMessage("not handled: " + string.Join(' ', words[1..]));
                break;
            case "/as" when words.Length >= 3:
                ClientSession? puppet = session.Context.World.FindPlayer(words[1]);
                if (puppet == null) session.SystemMessage($"{words[1]} is not online.");
                else
                {
                    puppet.ExchangeTargetId = session.ObjectId;
                    // "/as Marco /buff AT1 600": a slash command runs as the puppet (QA: buffed second players, etc.)
                    if (words[2].StartsWith('/') && words[2] != "/as") Execute(puppet, words[2..], router);
                    else if (!router.Execute(puppet, words[2..]))
                    {
                        string line = string.Join(' ', words[2..]);
                        puppet.Send(Protocol.Packets.ChatPackets.Chat(ProtocolConstants.SelfObjectId, line), "(puppet chat)");
                        puppet.ToOthers(Protocol.Packets.ChatPackets.Chat(puppet.ObjectId, line), "(puppet chat)");
                    }
                }
                break;
            case "/bring" when words.Length == 2:
                ClientSession? brought = session.Context.World.FindPlayer(words[1]);
                if (brought == null || brought.Scene != session.Scene) session.SystemMessage($"{words[1]} is not here.");
                else
                {
                    (float bringX, float bringZ) = session.Mover!.Now();
                    brought.TeleportTo(bringX + 2f, bringZ + 2f);
                }
                break;
            case "/go" or "/ship" when words.Length == 2 && int.TryParse(words[1], out int scene):
                if (!session.Context.Data.Scenes.Exists(scene))
                {
                    session.SystemMessage($"no such scene {scene}");
                    return;
                }
                // The 0.70 Sea Battle Arena has no ground to stand on: always arrive there with a ship.
                session.ForceLand = words[0] != "/ship" && scene != ArenaDirectory.SeaArena;
                session.Travel(scene);
                break;
            case "/sail" or "/land":
                session.SailOff();
                break;
            case "/pk":
                session.SetPk(words.Length > 1 ? words[1] == "on" || words[1] == "1" : !session.PkEnabled);
                break;
            case "/duel" when words.Length == 2:
                session.RequestDuel(words[1]);
                break;
            case "/bounty" when words.Length == 3 && int.TryParse(words[2], out int bounty):
                session.OfferBounty(words[1], bounty);
                break;
            case "/pvp":
                session.ReportPvpStatus();
                break;
            case "/confess":
                session.Confess();
                break;
            case "/guilddonate" when words.Length == 2 && long.TryParse(words[1].Replace(",", ""), out long donation):
                session.SystemMessage(GuildProgress.Donate(session, donation));
                break;
            case "/guildtask":
                session.SystemMessage(GuildProgress.HandInTask(session));
                break;
            case "/guild":
                session.SystemMessage(session.Guild is { } playerGuild ? GuildProgress.Status(session.Context, playerGuild) : "You belong to no guild.");
                break;
            case "/guildwar" or "/siege" or "/sieges" or "/siegestart":
            {
                string verb = words[0] switch { "/guildwar" => "GuildWar", "/siege" => "SiegeDeclare", "/sieges" => "SiegeInfo", _ => "SiegeStart" };
                if (!router.Execute(session, [verb, .. words[1..]])) session.SystemMessage("usage: /guildwar <guild>, /siege <port>, /sieges, /siegestart <port>");
                break;
            }
            case "/notoriety" when words.Length == 2 && int.TryParse(words[1], out int notoriety) && notoriety >= 0:
                session.Character.Notoriety = notoriety;
                session.SetProperty("Notoriety", notoriety, visibleToOthers: true);
                session.Save();
                break;
            case "/give" when words.Length >= 2:
            {
                // Soldier96 rc8 UI-04: "/give ship" made a bag article of the unknown key "ship" (no name, no icon: a plain
                // gold circle). Only real articles are given: an item key, or an article's name ("/give Old Cutlass 2").
                bool counted = words.Length > 2 && int.TryParse(words[^1], out _);
                int giveAmount = counted ? int.Parse(words[^1]) : 1;
                string asked = string.Join(' ', words[1..(counted ? ^1 : ^0)]);
                string? key = ArticleKey(session, asked);
                if (key == null) session.SystemMessage($"No article is called '{asked}'. Use an item key or the article's name.");
                else if (!session.GiveItem(key, giveAmount)) session.SystemMessage("Your bag has no room for it.");
                break;
            }
            case "/release":
                session.Release("A pardon arrives: you are free.");
                break;
            case "/explore":
                session.Explore(words.Length > 1 && int.TryParse(words[1], out int sailors) ? sailors : 0);
                break;
            case "/authenticate":
                session.Authenticate();
                break;
            case "/version":
                session.SystemMessage("Server: Voyage Century Online: Reborn " + VoyageCentury.Core.Hosting.ServerVersion.Text);
                break;
            case "/where":
                (float x, float z) = session.Mover!.Now();
                session.SystemMessage($"scene {session.Scene} at {x:F1}, {z:F1}");
                break;
            case "/vocation":
            {
                // "/vocation" shows it, "/vocation 30" sets the level, "/vocation exp 5000" grants experience (as a quest does)
                if (words.Length == 3 && words[1] == "exp" && long.TryParse(words[2], out long vocationExperience)) session.GainVocationExperience(vocationExperience);
                else if (words.Length == 2 && int.TryParse(words[1], out int vocationLevel)) session.SetVocationLevel(vocationLevel);
                (int level, long into, long next) = session.Context.Data.Rules.Vocation.Progress(session.VocationExperience);
                session.SystemMessage($"Vocation level {level}: {into}/{next} EXP ({session.VocationExperience} in all).");
                break;
            }
            case "/exp" when words.Length == 2 && int.TryParse(words[1], out int fightExperience) && fightExperience > 0:
            {
                // AUDIT 60: "/exp 60" printed the help. One number goes to the skill of the weapon in hand.
                string skill = session.FightingSkill();
                session.GainSkillExperience(skill, fightExperience);
                session.SystemMessage($"+{fightExperience} experience to {session.Context.Data.NameOf(skill)} (level {session.SkillLevel(skill)}).");
                break;
            }
            case "/exp" when words.Length == 3 && int.TryParse(words[2], out int experience) && experience > 0:
            {
                string skill = SkillKey(session, words[1]);
                if (session.SkillLevel(skill) <= 0)
                {
                    session.SystemMessage($"no skill {skill} (use a key like SKILL_SWORD)");
                    break;
                }
                session.GainSkillExperience(skill, experience);
                session.SystemMessage($"+{experience} experience to {session.Context.Data.NameOf(skill)} (level {session.SkillLevel(skill)}).");
                break;
            }
            case "/skill" when words.Length is 2 or 3:
            {
                // GM: learn / set a skill without tutor or price (QA: weapon stances and their cursors, gathering tools).
                string skill = SkillKey(session, words[1]);
                int skillLevel = words.Length == 3 && int.TryParse(words[2], out int parsedLevel) ? parsedLevel : Math.Max(1, session.SkillLevel(skill));
                if (session.Context.Data.Creation.Skills.IndexOf(skill) < 0 && ClientSession.LessonCatalog.All(lesson => lesson.Key != skill))
                {
                    session.SystemMessage($"no skill {skill} (e.g. SKILL_SWORD, SKILL_SHOT, SKILL_MINING)");
                    break;
                }
                // Past the phase-one cap the skill is promoted first (phase two, as the tutor's promotion), e.g. level 100 for
                // the Honor Arena cups.
                if (skillLevel > session.SkillCap(skill) && !session.Character.AdvancedSkills.Contains(skill)) session.Character.AdvancedSkills.Add(skill);
                session.GrantSkill(skill, Math.Clamp(skillLevel, 1, Math.Max(1, session.SkillCap(skill))));
                session.Save();
                session.SendSkillState();
                session.RefreshStats();
                session.RefreshActionSet();
                session.SystemMessage($"{session.Context.Data.NameOf(skill)} is now level {session.SkillLevel(skill)}.");
                break;
            }
            case "/stunt" when words.Length is 2 or 3 && (words[1].StartsWith("US_", StringComparison.OrdinalIgnoreCase) || words[1].StartsWith("WORK_USKILL_", StringComparison.OrdinalIgnoreCase)):
                // GM: learn a special skill or a route stunt (QA: Ramming / Grappling without the Sea Battle grind; the firing arc
                // bonus of Cannon Frame Improvement, WORK_USKILL_PJGL)
                session.GmStunt(words[1].ToUpperInvariant(), words.Length == 3 && int.TryParse(words[2], out int stuntLevel) ? stuntLevel : 1);
                break;
            case "/shiparm" when words.Length >= 2:
                // GM: fit a ram or grappling hook (by name or key) at sea or in port, no shipyard (QA: ram charge, grapple)
                string arm = string.Join(' ', words[1..]);
                session.GmFitShipArm(ArticleKey(session, arm, ClientSession.IsShipArm) ?? arm);
                break;
            case "/buff" when words.Length >= 2:
                if (words[1] == "off" && words.Length == 3) session.SystemMessage(session.RemoveBuff(words[2]) ? $"{words[2]} removed" : $"no buff {words[2]}");
                else if (words[1] == "list") session.SystemMessage("buffs: " + string.Join(", ", session.BuffKeys.Select(k => $"{k} {session.BuffSecondsLeft(k)}s")));
                else if (!session.ApplyBuff(words[1], words.Length > 2 && int.TryParse(words[2], out int buffSeconds) ? buffSeconds : 0, "GM"))
                    session.SystemMessage($"no buff {words[1]} (Buffs.ini key, e.g. AT1, BF0511, ZhongDu1)");
                break;
            case "/guildlevel" when words.Length == 2 && int.TryParse(words[1], out int guildLevel) && guildLevel is >= 1 and <= 10:
                // GM: skip the guild grind (playthroughs: colony founding needs a level-5 guild)
                if (session.Guild is not { } ownGuild) { session.SystemMessage("You are not in a guild."); break; }
                ownGuild.Level = guildLevel;
                GuildDirectory.RefreshLater(session, 100);
                session.SystemMessage($"{ownGuild.Name} is now a level-{guildLevel} guild.");
                break;
            case "/questdone" when words.Length == 2 && int.TryParse(words[1], out int doneQuest):
                // GM: mark a quest done (journal prerequisites such as the colony line 145-150)
                if (!session.Character.CompletedQuests.Any(q => q.Id == doneQuest))
                    session.Character.CompletedQuests.Add(new Persistence.QuestProgress { Id = doneQuest });
                session.SystemMessage($"quest {doneQuest} marked done.");
                break;
            case "/rep" when words.Length == 2 && int.TryParse(words[1], out int reputation) && reputation > 0:
                session.GainReputation(reputation);
                break;
            case "/prop" when words.Length >= 3:
                object? value = Protocol.PropertyTable.Parse(words[1], string.Join(' ', words.Skip(2)));
                if (value == null) session.SystemMessage($"unknown property or bad value: {words[1]}");
                else session.SetProperty(words[1], value, visibleToOthers: true);
                break;
            case "/script" when words.Length >= 2:
                session.Send(Protocol.Packets.ChatPackets.Script(ProtocolConstants.SelfObjectId,
                    string.Join(' ', words.Skip(1)).Replace("\\n", "\n")), "(script test)");
                break;
            case "/storm":
            {
                // GM: /storm (one drifts 25 units ahead) | /storm now (caught at once) | /storm off (out of it)
                SeaWorld sea = SeaWorld.Of(session.Context);
                if (session.InStorm)
                {
                    if (words.Length > 1 && words[1] == "off") sea.LeaveStorm(session, "storm off");
                    break;
                }
                if (!session.OnOcean || session.Mover == null) { session.SystemMessage("Storms happen on the high seas (world map) only."); break; }
                if (words.Length > 1 && words[1] == "now") sea.CatchInStorm(session);
                else if (words.Length == 1)
                {
                    (float shipX, float shipZ) = session.Mover.Now();
                    double bow = session.Mover.HeadingNow() * Math.PI / 1800.0;
                    float cloudX = shipX + (float)Math.Sin(bow) * 25f, cloudZ = shipZ + (float)Math.Cos(bow) * 25f;
                    sea.RaiseStorm(session.Scene, cloudX, cloudZ, cloudX + 60f, cloudZ, SeaWorld.Now);
                }
                break;
            }
            case "/weather" when words.Length == 1 || words[1] is "auto" or "hour" || words[1].Length > 0 && char.IsLetter(words[1][0]) && words[1] != "off":
            {
                // GM: /weather (show) | /weather <state> [city] (held for everybody in the city) | /weather auto [city] (its
                // calendar again) | /weather hour <0-23|off> (this player's clock only)
                CityWeather sky = CityWeather.Of(session.Context);
                if (words.Length > 1 && words[1] == "hour")
                {
                    session.HourOverride = words.Length > 2 && int.TryParse(words[2], out int shownHour) ? Math.Clamp(shownHour, 0, 23) : null;
                    session.SendSceneState(session.Context.World.Time);
                    session.SystemMessage($"hour {session.HourOverride?.ToString() ?? "clock"}");
                    break;
                }
                string named = string.Join(' ', words.Skip(2));
                int? city = named.Length > 0 ? sky.Find(named) : sky.ReachOf(session.Scene, session.Copy) != CityWeather.Reach.None ? session.Scene / 1000 : null;
                if (city is not { } group)
                {
                    session.SystemMessage(named.Length > 0 ? $"unknown city: {named}" : "no city weather here; name a city: /weather <state> <city>");
                    break;
                }
                if (words.Length > 1)
                {
                    if (words[1] == "auto") sky.Release(group);
                    else if (!sky.Hold(group, words[1]))
                    {
                        session.SystemMessage($"/weather {string.Join('|', CityWeather.Words)}|auto [city], /weather hour <0-23|off>, /weather <type|off> [wind] [hour] (this player only)");
                        break;
                    }
                    session.WeatherOverride = null;
                    sky.Tell(session.Context.World, group);
                }
                session.SystemMessage(sky.Describe(group));
                break;
            }
            case "/weather" when words.Length >= 2:
                if (words[1] == "off")
                {
                    session.WeatherOverride = null;
                    session.WindLevelOverride = null;
                    session.HourOverride = null;
                }
                else
                {
                    if (int.TryParse(words[1], out int weatherType)) session.WeatherOverride = weatherType;
                    if (words.Length > 2 && float.TryParse(words[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float wind))
                        session.WindLevelOverride = wind;
                    if (words.Length > 3 && int.TryParse(words[3], out int weatherHour)) session.HourOverride = Math.Clamp(weatherHour, 0, 23);
                }
                session.SendSceneState(session.Context.World.Time);
                session.SystemMessage($"weather {session.WeatherOverride?.ToString() ?? "world"}, wind {session.WindLevelOverride?.ToString(CultureInfo.InvariantCulture) ?? "world " + session.Wind.Level}, hour {session.HourOverride?.ToString() ?? "clock"}");
                break;
            case "/wind":
            {
                // GM: /wind (show) | /wind <level> [degrees]: the high seas' wind (SeaWind), which then drifts on from there
                SeaWind wind = SeaWind.Of(session.Context);
                if (words.Length > 1 && int.TryParse(words[1], out int windLevel))
                {
                    if (!SeaWind.IsOcean(session.Scene)) { session.SystemMessage("Only the high seas' wind changes; offshore it is fixed."); break; }
                    float degrees = words.Length > 2 && float.TryParse(words[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float d) ? d : session.Wind.Degrees;
                    wind.Set(session.Scene, windLevel, degrees);
                    foreach (ClientSession other in session.Context.World.Sessions.Where(s => s.InWorld && s.AtSea && s.Scene == session.Scene).ToList())
                        other.OnWindChanged(session.Context.World.Time);
                }
                (int level, float toward) = session.Wind;
                int heading = session.Mover?.Heading ?? 0;
                session.SystemMessage(FormattableString.Invariant($"wind level {level} towards {toward:F0} deg; your course {heading / 10} deg: speed x{(session.AtSea ? wind.SpeedFactor(session.Scene, heading) : 1f):F2}"));
                break;
            }
            case "/who":
            {
                // Sessions, then the population's characters that are online without one (abstract tier, docs/bots.md).
                List<string> online = session.Context.World.Sessions.Select(other => other.Name)
                    .Concat(VoyageCentury.Core.Population.BotPopulation.Find(session.Context)?.OnlineAbstractNames() ?? []).Distinct().ToList();
                session.SystemMessage("Online: " + string.Join(", ", online.Take(12)));
                for (int shown = 12; shown < online.Count; shown += 12) session.SystemMessage(string.Join(", ", online.Skip(shown).Take(12)));
                if (online.Count > 12) session.SystemMessage($"{online.Count} online.");
                break;
            }
            case "/heal":
                // QA: full HP and SP (SP so special skills can be tried one after another); who lies knocked out gets up
                if (session.Fallen) session.StandUp(session.MaxHp); else session.SetHp(session.MaxHp);
                session.SetSp(session.MaxSp);
                break;
            case "/growcrops":
            {
                // GM: move the own plants on (default: a third of the growing time, one growth stage)
                int seconds = words.Length == 2 && int.TryParse(words[1], out int grow) ? grow : FarmDirectory.GrowSeconds / 3 + 1;
                int moved = FarmDirectory.Of(session.Context).Advance(session.Name, seconds);
                session.SystemMessage($"{moved} plant(s) grew {seconds} s.");
                break;
            }
            case "/devstate" when words.Length >= 2:
            {
                var state = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string word in words.Skip(1))
                {
                    int eq = word.IndexOf('=');
                    if (eq > 0) state[word[..eq]] = word[(eq + 1)..];
                }
                session.SystemMessage(session.DevState(state));
                break;
            }
            case "/helm" when words.Length == 2 && (words[1] == "arcs" || words[1] == "straight"):
                // QA: ship manoeuvres (arcs at the rate of turn, way gathered and lost) or the old straight legs
                session.ShipManoeuvres = words[1] == "arcs";
                session.SystemMessage($"Helm: {(session.ShipManoeuvres ? "manoeuvres (arcs)" : "straight legs")}, rate of turn {session.ManoeuvreSettings().TurnRate} (tenths/s), speed {session.ShipSpeed:F1}.");
                break;
            case "/event" when words.Length >= 2:
            {
                // GM: 2008-2009 events out of season: /event force <key>, /event off <key>, /event clear (calendar), /event list
                EventDirectory events = EventDirectory.Of(session.Context);
                string sub = words[1].ToLowerInvariant();
                session.SystemMessage(sub switch
                {
                    "force" or "on" when words.Length >= 3 => events.Force(string.Join(' ', words.Skip(2)), true),
                    "off" or "stop" when words.Length >= 3 => events.Force(string.Join(' ', words.Skip(2)), false),
                    "clear" or "calendar" => events.Calendar(),
                    _ => "events: " + string.Join(", ", session.Context.Data.Events.Events.Select(e => $"{e.Key}{(events.Active(e) ? " (on)" : "")}")) + "; /event force|off <key>, /event clear",
                });
                break;
            }
            case "/roman" when words.Length == 2:
                // GM: the Roman Arena outside its Friday-Sunday 20:00-22:00 window
                session.SystemMessage(words[1].Equals("close", StringComparison.OrdinalIgnoreCase) ? ArenaDirectory.Of(session.Context).CloseRoman() : ArenaDirectory.Of(session.Context).OpenRoman(true));
                break;
            case "/fleetbattle" when words.Length == 2:
                // GM: the Oslo Fleet Contention now (start), its end (stop) or the standings (status)
                session.SystemMessage(words[1].ToLowerInvariant() switch
                {
                    "start" => FleetBattleDirectory.Of(session.Context).Start(true),
                    "stop" => FleetBattleDirectory.Of(session.Context).Stop(),
                    _ => FleetBattleDirectory.Of(session.Context).Status(),
                });
                break;
            case "/hull" when words.Length == 2 && int.TryParse(words[1], out int hullPoints):
                // QA: the ship's hull; 0 at sea sinks her through the normal sinking path (Dead, flotsam, respawn)
                if (hullPoints <= 0 && session.AtSea && !session.SeaSunk) session.SinkByGm();
                else session.SetShipHull(Math.Clamp(hullPoints, 1, session.ShipHullMax));
                break;
            case "/money" when words.Length == 2 && int.TryParse(words[1], out int amount) && amount >= 0:
                session.SetMoney(amount);
                session.Save();
                session.SystemMessage($"Silver set to {amount}.");
                break;
            case "/points" when words.Length == 2 && int.TryParse(words[1], out int points) && points >= 0:
                session.Character.GamePoints = points;
                session.Save();
                session.SystemMessage($"Remaining Point: {points}");
                break;
            default:
                if (CommandHelp.Find(words[0]) is { } typed) CommandHelp.Explain(session, typed);
                else CommandHelp.Unknown(session, words[0]);
                break;
        }
    }

    /// <summary>The article a GM means: its key, or its name in English or in his language.</summary>
    private static string? ArticleKey(ClientSession session, string asked, Func<string, bool>? fits = null)
        => session.Context.Data.Items.Goods.ContainsKey(asked) || VoyageCentury.Core.Data.ItemCatalog.Find(asked) != null ? asked
            : session.Context.Data.Items.Goods.Keys.FirstOrDefault(k => (fits == null || fits(k)) && session.ArticleIs(k, asked));

    /// <summary>Weapon words QA reaches for that are no skill key: every gun (Short Gun to the Long-barrel Gun, musket
    /// model 4001350) asks for SKILL_SHOT (itemprops NeedSkill).</summary>
    private static readonly Dictionary<string, string> SkillAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["GUN"] = "SKILL_SHOT", ["GUNS"] = "SKILL_SHOT", ["LONGGUN"] = "SKILL_SHOT", ["MUSKET"] = "SKILL_SHOT",
        ["RIFLE"] = "SKILL_SHOT", ["SHOOT"] = "SKILL_SHOT", ["SHOOTING"] = "SKILL_SHOT", ["FIST"] = "SKILL_HAND",
        ["BLADE"] = "SKILL_FALCHION", ["SABRE"] = "SKILL_FALCHION",
    };

    /// <summary>The skill key of a /skill or /exp argument: "SKILL_SHOT", "shot", an alias above ("gun", "SKILL_MUSKET")
    /// or the skill's display name ("Shooting").</summary>
    private static string SkillKey(ClientSession session, string word)
    {
        string bare = word.StartsWith("SKILL_", StringComparison.OrdinalIgnoreCase) ? word[6..] : word;
        string key = "SKILL_" + bare.ToUpperInvariant();
        if (session.Context.Data.Creation.Skills.Contains(key) || ClientSession.LessonCatalog.Any(lesson => lesson.Key == key)) return key;
        if (SkillAliases.TryGetValue(bare, out string? alias)) return alias;
        return session.Context.Data.Creation.Skills.FirstOrDefault(skill => skill.Length > 0
            && string.Equals(session.Context.Data.NameOf(skill), bare.Replace('_', ' '), StringComparison.OrdinalIgnoreCase)) ?? key;
    }
}
