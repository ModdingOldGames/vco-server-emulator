using OpenVCO.Bots.Behaviours;
using OpenVCO.Client.World;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit.Abstractions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Founding a guild with the original rule of four supporters switched on, and bots as the supporters (Soldier96 2026-12-27).</summary>
public sealed partial class PartySummonTests
{
    private const int GuildManager = 103;

    private static async Task<string> TalkAsync(GameClient client, Action ask)
    {
        NpcDialogueMessage? heard = null;
        void Hear(NpcDialogueMessage message) => heard = message;
        client.DialogueOpened += Hear;
        try
        {
            ask();
            Assert.True(await WaitAsync(() => heard != null, PartyWait, client), "the Guild Manager says nothing");
            return string.Join(" ", heard!.Entries.Select(entry => entry.Text));
        }
        finally { client.DialogueOpened -= Hear; }
    }

    [ClientInstallFact]
    public async Task Four_bots_found_a_guild_with_their_captain_also_from_a_guild_of_bots()
    {
        (EmbeddedServer server, GameClient client, ClientSession leader, ClientSession[] bots) = await InviteCrew(4);
        await using EmbeddedServer owner = server;
        using GameClient player = client;
        ServerContext context = server.Context;
        var rules = context.Data.Rules.Guild;
        Assert.True(rules.RequireSupporters);
        Assert.Equal((4, TeamDirectory.MaxMembers), (rules.Supporters, leader.Team!.Members.Count));
        var heard = new List<(string Speaker, string Text)>();
        client.ChatReceived += line => { if (line.Kind == ChatKind.Channel && line.Channel == (int)ChatChannel.Team) lock (heard) heard.Add((line.Speaker, line.Text)); };
        var manager = context.Data.Npcs[GuildManager];
        client.Say("/go " + manager.Scene);
        Assert.True(await WaitAsync(() => client.World.SceneId == manager.Scene && Locked(server, () => leader.InWorld), PartyWait, client), "not in Athens");
        Locked(server, () => { leader.TeleportTo(manager.X + 2, manager.Z + 2); return 0; });

        // two of them serve a guild of bots, one a guild with a player in it
        Locked(server, () =>
        {
            Guild own = GuildDirectory.Found(context, "ItBotGuild", new GuildMember { Name = bots[0].Name, Duty = GuildDuty.Leader }, "", 0)!;
            own.Members.Add(new GuildMember { Name = bots[1].Name });
            GuildDirectory.Found(context, "ItMixedGuild", new GuildMember { Name = "Realcaptain", Duty = GuildDuty.Leader }, "", 0)!.Members.Add(new GuildMember { Name = bots[2].Name });
            leader.Character.HasEveryAchievement(context); // else the skill granted below pays the missing silver
            leader.SetMoney(rules.CreationFee - 1);
            return 0;
        });

        string menu = await TalkAsync(client, () => client.Interact(GuildManager));
        if (!menu.Contains("Founding a guild needs")) menu = await TalkAsync(client, () => client.ChooseOption(GuildManager, ClientSession.GuildMenuOption));
        Assert.Contains("a team of 4 supporters led by you", menu);
        Task<string> Ask() => TalkAsync(client, () => client.ChooseOption(GuildManager, ClientSession.GuildCreateOption));

        // each thing missing is named
        Assert.Contains($"must reach Level {rules.FounderSkillLevel}", await Ask());
        Locked(server, () => { leader.GrantSkill("SKILL_HAND", rules.FounderSkillLevel); return 0; });
        Assert.Contains("You carry only", await Ask());
        Locked(server, () => { leader.SetMoney(rules.CreationFee + 500); return 0; });
        Assert.Contains($"you have 3. Bound to another guild: {bots[2].Name}.", await Ask());
        Locked(server, () => { leader.Language = "de"; return 0; });
        Assert.Contains($"Ihr habt 3. An eine andere Gilde gebunden: {bots[2].Name}.", await Ask());
        Locked(server, () => { leader.Language = "en"; TeamDirectory.ChangeLeader(leader, bots[3].Name); return 0; });
        Assert.Contains("Bring them in your team as its leader", await Ask());

        // the window opens with four who may sign; one bound in the meantime stops it, and nothing is paid
        Locked(server, () =>
        {
            TeamDirectory.ChangeLeader(leader.Team!.Leader, leader.Name);
            Guild mixed = GuildDirectory.Find(context, "ItMixedGuild")!;
            mixed.Members.RemoveAll(member => member.Name == bots[2].Name);
            return 0;
        });
        client.ChooseOption(GuildManager, ClientSession.GuildCreateOption);
        Assert.True(await WaitAsync(() => Locked(server, () => leader.GuildFounding), PartyWait, client), "the founding window does not open");
        Locked(server, () => { GuildDirectory.Find(context, "ItMixedGuild")!.Members.Add(new GuildMember { Name = bots[2].Name }); return 0; });
        client.CreateGuild("ItSoldiers", 3, "Fair\u0003winds");
        Assert.False(await WaitAsync(() => Locked(server, () => GuildDirectory.Find(context, "ItSoldiers") != null), TimeSpan.FromSeconds(2), client));
        Assert.Equal(rules.CreationFee + 500, Locked(server, () => leader.Money));
        Locked(server, () => { GuildDirectory.Find(context, "ItMixedGuild")!.Members.RemoveAll(member => member.Name == bots[2].Name); return 0; });
        // the manager's open page then offers what a member can do, not the founding again
        string after = await TalkAsync(client, () => client.CreateGuild("ItSoldiers", 3, "Fair\u0003winds"));
        Assert.True(await WaitAsync(() => Locked(server, () => GuildDirectory.Find(context, "ItSoldiers") != null), PartyWait, client), "guild not founded");
        Assert.Contains("You serve the guild ItSoldiers", after);
        Assert.DoesNotContain("Found a guild", after);
        Assert.DoesNotContain("Join a guild", after);
        Assert.Equal("Fair winds", Locked(server, () => GuildDirectory.Find(context, "ItSoldiers")!.Tenet.Replace('\u0003', ' ')));

        // the two without a guild are members, the two others signed and stayed
        Locked(server, () =>
        {
            Guild guild = GuildDirectory.Find(context, "ItSoldiers")!;
            Assert.Equal(new[] { leader.Name, bots[2].Name, bots[3].Name }.Order(), guild.Members.Select(member => member.Name).Order());
            Assert.Equal(GuildDuty.Leader, guild.Member(leader.Name)!.Duty);
            Assert.All(bots[2..], bot => { Assert.Equal(GuildDuty.Member, guild.Member(bot.Name)!.Duty); Assert.Equal("ItSoldiers", bot.Character.Guild); });
            Assert.All(bots[..2], bot => Assert.Equal("ItBotGuild", GuildDirectory.Of(context, bot.Name)!.Name));
            Assert.Equal((500, rules.CreationFee), (leader.Money, guild.Fund));
            return 0;
        });
        for (int i = 0; i < bots.Length; i++)
        {
            string name = bots[i].Name;
            string[] lines = Enumerable.Range(0, 4).Select(place => GuildSupport.Line(i >= 2, place)).ToArray();
            Assert.True(await WaitAsync(() => { lock (heard) return heard.Any(h => h.Speaker == name && lines.Contains(h.Text.Replace('\u0003', ' '))); }, PartyWait, client), $"{name} does not sign: {string.Join(" | ", heard)}");
        }

        // dismissed by the usual rules
        client.Command("ConsFireOut " + bots[3].Name);
        Assert.True(await WaitAsync(() => Locked(server, () => GuildDirectory.Of(context, bots[3].Name) == null && bots[3].Character.Guild == ""), PartyWait, client), "not dismissed");
        Assert.Equal(2, Locked(server, () => GuildDirectory.Find(context, "ItSoldiers")!.Members.Count));
    }

    /// <summary>A bot of the crowd around a player is thrown away when it leaves; one that joined a guild stays in the world.</summary>
    [ClientInstallFact]
    public async Task A_crowd_bot_with_a_guild_stays_in_the_world()
    {
        (EmbeddedServer server, _) = await StartAsync(p => { p.Size = 2; p.InitialAgeDaysMax = 0; });
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        Locked(server, () =>
        {
            PopulationBot bot = population.Bots[0];
            bot.Ephemeral = true;
            Assert.True(population.Keep(bot.Name, "joined the guild X"));
            Assert.False(bot.Ephemeral);
            Assert.False(population.Keep(bot.Name, "again"));
            return 0;
        });
    }
}
