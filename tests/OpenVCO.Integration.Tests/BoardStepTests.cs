using System.Text;
using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Board steps in play (a player sank several Crete Iron Hands for quest 990104 and stood at 0/1, 2026-12-27): every way a
/// boarding is won counts, sinking tells him why it doesn't, and the journal says what he lacks.</summary>
public sealed partial class BoardingDeckTests
{
    private const int AgiaEleni = 990104;
    private const string IronHand = "Crete Iron Hand Armed Ship";

    private SeaNpcState IronHandNear(ClientSession session, int id, float off)
        => OnServer(context =>
        {
            SeaWorld sea = SeaWorld.Of(context);
            (float x, float z) = session.Mover!.Now();
            SeaNpcDefinition d = SeaContent.Pirate(sea.Combat, id, session.Scene, "Crete", 2, "Armed", x + off, z);
            Assert.Equal(IronHand, d.Name);
            (d.Copy, d.Ai, d.RespawnSeconds, d.Boards, d.FleePercent) = (session.Copy, "", 0, false, 0);
            SeaNpcState ship = sea.Spawn(d);
            ship.HeldUntil = GameClock.TickCount64 + 120_000;
            return ship;
        });

    private QuestProgress Take(ClientSession session, int quest) => OnServer(context =>
    {
        session.StartQuest(QuestBook.For(context.Settings).Find(quest)!);
        return session.Character.Quests.First(q => q.Id == quest);
    });

    [ClientInstallTheory]
    [InlineData("captain", false)]
    [InlineData("wheel", false)]
    [InlineData("captain", true)]
    [InlineData("wheel", true)]
    public async Task Every_way_to_win_the_deck_of_an_Iron_Hand_counts_among_several_ships(string how, bool sheBoards)
    {
        int exit = OnServer(context => { int e = context.Data.Rules.Boarding.ExitSeconds; context.Data.Rules.Boarding.ExitSeconds = 1; return e; });
        try
        {
            (GameClient client, ClientSession session) = await CaptainAsync("itstep" + how + (sheBoards ? "b" : "a"), openSea: true);
            using GameClient _ = client;
            QuestProgress progress = Take(session, AgiaEleni);
            int first = 987_300 + (how == "wheel" ? 10 : 0) + (sheBoards ? 20 : 0);
            SeaNpcState other = IronHandNear(session, first + 1, 60f), ship = IronHandNear(session, first, 15f);
            Assert.True(await client.PumpUntilAsync(() => client.World.Find(ship.Definition.Id) != null, Wait), "the pirate is not seen");

            // the other one is sunk: told why it doesn't count, once, and she was announced at the first hit
            OnServer(_ => session.SinkSeaNpcBy(other));
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "This task needs her taken"), Wait), "not told that sinking is no use");
            Assert.True(Heard(client, IronHand + ": this one is to be boarded, not sunk."));
            Assert.Equal(0, OnServer(_ => progress.Count));

            DeckEncounter encounter;
            if (sheBoards)
            {
                encounter = OnServer(_ => Decks.Start(session, ship, playerAttacks: false))!;
                Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Deck, TimeSpan.FromSeconds(15)), "not on the deck");
                await Pump(client, 600);
            }
            else
            {
                client.Interact(ship.Definition.Id);
                await Pump(client, 400);
                OnServer(_ => session.SetSp(session.MaxSp));
                encounter = await BoardAsync(client, session);
            }
            DeckSide mine = Mine(encounter, session), theirs = Theirs(encounter, session);
            OnServer(context =>
            {
                foreach (MonsterDefinition s in theirs.Sailors.Append(theirs.Captain!)) context.World.Monster(s, encounter.Deck.Id).StunnedUntil = long.MaxValue / 4;
                if (how == "wheel") { theirs.WheelHp = 1; return; }
                MonsterState state = context.World.Monster(theirs.Captain!, encounter.Deck.Id);
                state.Hp = 1;
                session.TeleportTo(state.X + 1f, state.Z);
                session.StartAutoAttack(theirs.Captain!);
            });
            if (how == "wheel") client.Command("SailorAi 1");
            Assert.True(await EndedAsync(client, encounter, TimeSpan.FromSeconds(60)), "the fight does not end");
            Assert.Equal(how == "wheel" ? BoardingOutcome.WheelDestroyed : BoardingOutcome.CaptainDefeated, encounter.Outcome);
            Assert.Equal(mine.Index, encounter.Winner);
            Assert.Equal(1, OnServer(_ => progress.Count));
            Assert.True(await BackAtSeaAsync(client, session, encounter), "not back at sea");
            Assert.Single(_messages[client], text => text.Contains("This task needs her taken"));
        }
        finally { OnServer(context => context.Data.Rules.Boarding.ExitSeconds = exit); }
    }

    /// <summary>The journal as the client gets it: "VoyageLog tasks offset length piece".</summary>
    private static async Task<JsonElement> TaskOfAsync(GameClient client, int quest)
    {
        var payload = new StringBuilder();
        JsonElement? page = null;
        void Hear(ScriptMessage message)
        {
            ScriptCommand line = ScriptCommand.Parse(message.Text);
            if (line.Verb != "VoyageLog" || line.Words[0] != "Tasks") return;
            if (line.Words[1] == "0") payload.Clear();
            payload.Append(line.Words[3]);
            if (payload.Length == int.Parse(line.Words[2])) page = JsonSerializer.Deserialize<JsonElement>(Convert.FromBase64String(payload.ToString()));
        }
        client.ScriptReceived += Hear;
        try
        {
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400)); // the server answers a journal request every 200 ms at most
            client.Command("VoyageLog refresh");
            Assert.True(await client.PumpUntilAsync(() => page != null, Wait), "no journal");
        }
        finally { client.ScriptReceived -= Hear; }
        return page!.Value.GetProperty("Tasks").EnumerateArray().First(task => task.GetProperty("Id").GetInt32() == quest);
    }

    [ClientInstallFact]
    public async Task The_journal_of_a_Board_step_names_what_the_captain_lacks()
    {
        using GameClient client = await JoinAsync("itstepneeds");
        ClientSession session = Session("Itstepneeds");
        OnServer(_ => { session.Character.ShipHook = ""; session.SetSailors(0, 0); });
        Take(session, AgiaEleni);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "Still missing: your ship has no grappling hook: a shipyard sells it."), Wait), "not told at the start");

        JsonElement task = await TaskOfAsync(client, AgiaEleni);
        string[] steps = task.GetProperty("Steps").EnumerateArray().Select(s => s.GetString()!).ToArray();
        _output.WriteLine(string.Join("\n", steps));
        Assert.Contains(steps, s => s.Contains("Sinking her doesn't count"));
        Assert.Contains(steps, s => s.Contains("the stunt Grappling"));
        Assert.Contains(steps, s => s.Contains("no grappling hook"));
        Assert.Contains(steps, s => s.Contains("only 0 healthy sailors"));
        Assert.StartsWith("Board", task.GetProperty("Objective").GetString());
        JsonElement[] hunts = task.GetProperty("Hunts").EnumerateArray().ToArray();
        JsonElement yard = hunts.First(h => h.GetProperty("Name").GetString() == "Grappling Hook");
        Assert.True(yard.GetProperty("Errand").GetBoolean() && yard.GetProperty("Spots").GetArrayLength() > 30);
        JsonElement ship = hunts[^1];
        Assert.Equal("Board: " + IronHand, ship.GetProperty("Line").GetString());

        // all there: only the rule is left
        OnServer(_ =>
        {
            session.Character.ShipHook = Hook;
            session.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_HOOK", Level = 1 });
            session.SetSailors(session.FleetSailorsMax, 0);
        });
        task = await TaskOfAsync(client, AgiaEleni);
        Assert.Single(task.GetProperty("Steps").EnumerateArray());
        Assert.Single(task.GetProperty("Hunts").EnumerateArray());

        OnServer(_ => { session.Language = "de"; session.Character.ShipHook = ""; });
        task = await TaskOfAsync(client, AgiaEleni);
        Assert.Contains(task.GetProperty("Steps").EnumerateArray(), s => s.GetString()!.StartsWith("Es fehlt noch: Euer Schiff hat keinen Enterhaken"));
        Assert.StartsWith("Entern: ", task.GetProperty("Hunts").EnumerateArray().Last().GetProperty("Line").GetString());
    }

    /// <summary>At the least level of every Board step a captain can learn Grappling at a tutor and buy the first hook.</summary>
    [ClientInstallFact]
    public void Every_Board_step_can_be_prepared_at_its_level()
        => OnServer(context =>
        {
            int yards = context.Data.Npcs.Values.Count(npc => npc.Shop?.Values.Any(shelf => shelf.Contains(Hook)) == true);
            Assert.True(yards > 30, $"{yards} shipyards sell the first hook");
            int needed = ClientSession.StuntSkillNeeded(context.Data.Rules.Skills, "US_HOOK", 1);
            Assert.InRange(needed, 1, 2);
            List<QuestDefinition> steps = QuestBook.For(context.Settings).Quests.Where(q => q.Kind == QuestKind.Board).ToList();
            Assert.True(steps.Count >= 12);
            Assert.All(steps, step => _output.WriteLine($"{step.Id} {step.Name}: {step.TargetName} x{step.Count}, level {step.MinLevel}, {string.Join(", ", step.MinSkills.Select(s => s.Key + " " + s.Value))}"));
        });
}
