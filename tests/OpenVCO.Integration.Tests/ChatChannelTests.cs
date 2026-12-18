using System.Collections.Concurrent;
using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Soldier96 2026-12-18 CHAT-01 ("the chats also dont seem to work for example private or publics"): every chat channel of
/// the 0.70 chat bar reaches the other client as a channel line: Public (c4), Private (c5 whisper and its echo), Inter-city
/// (c2), Team (c1) and Guild (c6).
/// </summary>
[Collection("server")]
public sealed class ChatChannelTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public ChatChannelTests(ServerFixture fixture) => _fixture = fixture;

    private ServerContext Context => _fixture.Server!.Context;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return client;
    }

    private ClientSession Session(GameClient client)
        => Context.World.Sessions.Last(s => s.InWorld && s.Name.Equals(client.Options.Account, StringComparison.OrdinalIgnoreCase));

    private static async Task<ChatLine> Expect(GameClient client, ConcurrentQueue<ChatLine> heard, Func<ChatLine, bool> match, string what)
    {
        ChatLine? found = null;
        Assert.True(await client.PumpUntilAsync(() => (found = heard.FirstOrDefault(match)) != null, Wait),
            $"{what} not received; heard: {string.Join(" | ", heard.Select(l => $"{l.Kind}/{l.Channel} {l.Speaker}: {l.Text}"))}");
        return found!;
    }

    [ClientInstallFact]
    public async Task Every_chat_channel_reaches_the_other_player()
    {
        using GameClient a = await JoinAsync("itchatalpha");
        using GameClient b = await JoinAsync("itchatbravo");
        var heardA = new ConcurrentQueue<ChatLine>();
        var heardB = new ConcurrentQueue<ChatLine>();
        a.ChatReceived += heardA.Enqueue;
        b.ChatReceived += heardB.Enqueue;
        ClientSession alpha, bravo;
        lock (Context.World.Sync)
        {
            alpha = Session(a);
            bravo = Session(b);
        }

        a.SayOn(ChatChannel.Public, "hello world");
        await Expect(b, heardB, l => l.Kind == ChatKind.Channel && l.Channel == (int)ChatChannel.Public && l.Text == "hello world" && l.Speaker == alpha.Name, "public chat");

        a.Whisper(bravo.Name, "psst bravo");
        await Expect(b, heardB, l => l.Kind == ChatKind.Channel && l.Channel == (int)ChatChannel.Private && l.Text == "psst bravo" && l.Speaker == alpha.Name, "whisper");
        await Expect(a, heardA, l => l.Kind == ChatKind.Whisper && l.Text == "psst bravo" && l.Speaker == bravo.Name, "whisper echo");

        a.SayOn(ChatChannel.City, "trade in Athens");
        await Expect(b, heardB, l => l.Kind == ChatKind.Channel && l.Channel == (int)ChatChannel.City && l.Text == "trade in Athens", "inter-city chat");

        PropertyInfo teamProperty = typeof(ClientSession).GetProperty(nameof(ClientSession.Team))!;
        lock (Context.World.Sync)
        {
            var team = new Team(994, alpha);
            team.Members.Add(bravo);
            teamProperty.SetValue(alpha, team);
            teamProperty.SetValue(bravo, team);
        }
        try
        {
            a.SayOn(ChatChannel.Team, "team ahoy");
            await Expect(b, heardB, l => l.Kind == ChatKind.Channel && l.Channel == (int)ChatChannel.Team && l.Text == "team ahoy", "team chat");
        }
        finally
        {
            lock (Context.World.Sync)
            {
                teamProperty.SetValue(alpha, null);
                teamProperty.SetValue(bravo, null);
            }
        }

        lock (Context.World.Sync)
        {
            var guild = Research070Helpers.FoundGuild(Context, alpha, "ChatTestGuild");
            guild.Members.Add(new GuildMember { Name = bravo.Name, Duty = GuildDuty.Member });
        }
        a.SayOn(ChatChannel.Guild, "guild ahoy");
        await Expect(b, heardB, l => l.Kind == ChatKind.Channel && l.Channel == (int)ChatChannel.Guild && l.Text == "guild ahoy", "guild chat");
    }
}
