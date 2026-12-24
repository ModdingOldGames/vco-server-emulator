using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The "Smoke" emote (ClientSession.Smoking): who sees it, what ends it and where it is refused.</summary>
[Collection("server")]
public sealed class SmokeEmoteTests(ServerFixture fixture)
{
    private const int Athens = 1024001, IstanbulTavern = 1026004;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private ServerContext Context => fixture.Server!.Context;

    private async Task<GameClient> JoinAsync(string account, int scene = Athens)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && Find(account) != null, Wait), "not in the world");
        On(account, s => { s.EnterScene(scene); return 0; });
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene, Wait), "not in the scene");
        return client;
    }

    private ClientSession? Find(string account)
    {
        lock (Context.World.Sync) return Context.World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private T On<T>(string account, Func<ClientSession, T> action)
    {
        lock (Context.World.Sync) return action(Find(account)!);
    }

    private static int Pipe(GameClient viewer, string name)
        => viewer.World.Entities.Values.FirstOrDefault(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Int("Smoking") ?? -1;

    private async Task Light(GameClient client, string name)
    {
        client.Command("DoAction smoke");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("Smoking") > 0, Wait), "no pipe");
        Assert.True(On(name, s => s.Smoking));
    }

    private static Task<bool> Out(GameClient client) => client.PumpUntilAsync(() => client.World.Self.Int("Smoking") == 0, Wait);

    [Fact]
    public void The_property_is_the_last_one_so_that_older_clients_keep_their_numbers()
    {
        string json = File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "properties.json"));
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var names = doc.RootElement.EnumerateArray().Select(e => e.GetProperty("Name").GetString()).ToList();
        Assert.Equal(names.IndexOf("CityWeather") + 1, names.IndexOf("Smoking"));
    }

    /// <summary>The Command window gives one of its six rows of land skills to the emotes (client CommandPanel): five rows, 45 places.</summary>
    [ClientInstallFact]
    public void Nobody_has_more_land_skills_than_the_command_window_shows()
    {
        int land = ClientSession.UniqueSkills.Count(s => ClientSession.CommandGrid(s.Key) == 1), work = VoyageCentury.Core.Data.WorkStuntCatalog.Stunts.Keys.Count(k => ClientSession.CommandGrid(k) == 1);
        Assert.True(land + work <= 45, $"{land} special skills and {work} work stunts on land");
    }

    [ClientInstallFact]
    public async Task Everyone_around_sees_it_also_who_comes_later()
    {
        using GameClient smoker = await JoinAsync("smokera"), beside = await JoinAsync("smokerb");
        await Light(smoker, "smokera");
        int pipe = smoker.World.Self.Int("Smoking");
        Assert.InRange(pipe, 1, 5);
        Assert.True(await beside.PumpUntilAsync(() => Pipe(beside, "smokera") == pipe, Wait), "the other does not see it");
        using GameClient late = await JoinAsync("smokerc");
        Assert.True(await late.PumpUntilAsync(() => Pipe(late, "smokera") == pipe, Wait), "who comes later does not see it");
        smoker.Command("DoAction smoke");
        Assert.True(await Out(smoker), "asking again does not end it");
        Assert.True(await beside.PumpUntilAsync(() => Pipe(beside, "smokera") == 0, Wait), "the other still sees the pipe");
        Assert.True(await late.PumpUntilAsync(() => Pipe(late, "smokera") == 0, Wait), "the late one still sees the pipe");
    }

    [ClientInstallFact]
    public async Task Moving_acting_blows_and_death_end_it_but_chat_does_not()
    {
        using GameClient c = await JoinAsync("smokerd");
        (string What, Action Do)[] ends =
        [
            ("a move", () => { (float x, float z) = On("smokerd", s => s.Mover!.Now()); On("smokerd", s => { s.MoveTo(x + 1, z); return 0; }); }),
            ("another emote", () => c.Command("DoAction nod")),
            ("sitting down", () => c.Command("AskSit")),
            ("death", () => On("smokerd", s => { s.SetHp(0); return 0; })),
        ];
        // people sit together, smoke and chat: every channel, and nobody around is sent an action for it
        using (GameClient beside = await JoinAsync("smokerf"))
        {
            await Light(c, "smokerd");
            Assert.True(await beside.PumpUntilAsync(() => Pipe(beside, "smokerd") > 0, Wait), "the other does not see it");
            int id = On("smokerd", s => s.ObjectId), gestures = 0;
            string[] lines = ["good day", "a fine evening", "good tobacco"];
            var heard = new List<string>();
            beside.ActionPlayed += a => { if (a.ObjectId == id) gestures++; };
            beside.ChatReceived += l => heard.Add(l.Text);
            c.Say("good day");
            c.SayOn(ChatChannel.City, "a fine evening");
            c.Whisper("smokerf", "good tobacco");
            await beside.PumpUntilAsync(() => lines.All(l => heard.Any(t => t.Contains(l))), Wait);
            await beside.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1.5));
            c.Pump();
            Assert.All(lines, l => Assert.Contains(heard, t => t.Contains(l)));
            Assert.True(On("smokerd", s => s.Smoking), "chat ends it");
            Assert.True(c.World.Self.Int("Smoking") > 0 && Pipe(beside, "smokerd") > 0, "chat takes the pipe away");
            Assert.Equal(0, gestures);
            c.Command("DoAction smoke");
            Assert.True(await Out(c));
        }
        foreach ((string what, Action end) in ends)
        {
            await Light(c, "smokerd");
            end();
            Assert.True(await Out(c), what + " does not end it");
        }
        // refused while dead and in a fight
        c.Command("DoAction smoke");
        await Task.Delay(500);
        c.Pump();
        Assert.False(On("smokerd", s => s.Smoking), "a dead man smokes");
        On("smokerd", s => { s.SetHp(s.MaxHp); return 0; });
        await Light(c, "smokerd");
        On("smokerd", s => { s.MarkInCombat(); return 0; });
        Assert.True(await Out(c), "a blow does not end it");
        c.Command("DoAction smoke");
        await Task.Delay(500);
        Assert.False(On("smokerd", s => s.Smoking), "smokes in a fight");
    }

    [ClientInstallFact]
    public async Task It_goes_on_the_ground_and_on_a_seat_and_leaves_the_sitter_seated()
    {
        var seat = SeatBoard.Of(Context).Seats(IstanbulTavern)[0];
        using GameClient c = await JoinAsync("smokere", IstanbulTavern);
        On("smokere", s => { s.EnterScene(IstanbulTavern, new System.Numerics.Vector3(seat.StandX, 0, seat.StandZ)); return 0; });
        await c.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        foreach (string sit in new[] { "AskSit", "TownLife Sit 0" })
        {
            c.Command(sit);
            Assert.True(await c.PumpUntilAsync(() => On("smokere", s => s.Resting), Wait), sit + ": not seated");
            await Light(c, "smokere");
            Assert.True(On("smokere", s => s.Resting), sit + ": stood up to smoke");
            c.Command("DoAction smoke");
            Assert.True(await Out(c));
            Assert.True(On("smokere", s => s.Resting), sit + ": stood up after smoking");
            c.Command("AskSit");
            Assert.True(await c.PumpUntilAsync(() => On("smokere", s => !s.Resting), Wait), sit + ": did not stand up");
        }
    }
}
