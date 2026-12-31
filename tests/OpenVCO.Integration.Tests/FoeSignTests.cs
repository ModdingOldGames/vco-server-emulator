using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Who counts as a monster to fight (Entity.IsFoe): the server's sign decides, not the look (coordinator, 2026-12-30).</summary>
[Collection("server")]
public sealed class FoeSignTests(ServerFixture fixture, ITestOutputHelper output)
{
    [ClientInstallFact]
    public async Task Every_kind_of_monster_counts_and_no_guard_townsman_pet_or_own_sailor()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "foesign", Password = "secret" });
        await client.JoinAsync("foesign");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(15)), "not in the world");
        World world = fixture.Server.Context.World;
        GameData data = fixture.Server.Context.Data;
        MethodInfo sendNpc = typeof(ClientSession).GetMethod("SendNpc", BindingFlags.Instance | BindingFlags.NonPublic)!;
        // one of each kind: the name with the model
        List<MonsterDefinition> kinds = data.Monsters.Values.Where(m => m.Bounty == null).GroupBy(m => (m.Name, m.Model, m.Guard, Room: m.RoomEnemy != null)).Select(g => g.First()).ToList();
        List<NpcDefinition> people = data.Npcs.Values.GroupBy(n => (n.Name, n.Model)).Select(g => g.First()).ToList();
        const int pet = 700_001, sailor = 700_002, last = 700_003;
        ClientSession session;
        void Shown(int id, int model, PropertyBag properties)
        {
            session.Send(ScenePackets.CreateObject(id, ObjectKind.Npc, model), "(test)");
            session.Send(ScenePackets.ObjectProperties(id, properties), "(test)");
            session.Send(ScenePackets.ShowObject(id), "(test)");
        }
        lock (world.Sync)
        {
            session = world.Sessions.Last(s => s.InWorld && s.Name.Equals("foesign", StringComparison.OrdinalIgnoreCase));
            foreach (NpcDefinition npc in people) sendNpc.Invoke(session, [npc]);
            foreach (MonsterDefinition m in kinds) session.SendMonster(m, "(test)");
            // even one that fights: a guard who is after somebody carries the hostile sign
            foreach (MonsterDefinition g in kinds.Where(m => m.Guard)) session.Send(ScenePackets.ObjectProperties(g.Id, new PropertyBag { ["SelectState"] = ClientSession.HostileSelectState }), "(test)");
            Shown(pet, 3300028, new PropertyBag { ["Name"] = "Pet", ["PetLevel"] = 5 });
            Shown(sailor, 3205048, new PropertyBag { ["Name"] = "Own sailor", ["SelectState"] = BoardingDirectory.FriendlySelectState });
            Shown(last, 3205048, new PropertyBag { ["Name"] = "Last", ["SelectState"] = ClientSession.HostileSelectState });
        }
        Assert.True(await client.PumpUntilAsync(() => client.World.Find(last) is { IsFoe: true }, TimeSpan.FromSeconds(30)), "not all arrived");
        Assert.False(client.World.Find(pet)!.IsFoe);
        Assert.False(client.World.Find(sailor)!.IsFoe);
        Assert.False(client.World.Self.IsFoe);
        var wrong = new List<string>();
        foreach (MonsterDefinition m in kinds)
            if (client.World.Find(m.Id) is not { } seen) wrong.Add($"{m.Name} {m.Id} did not arrive");
            else if (seen.IsFoe == m.Guard) wrong.Add($"{m.Name} {m.Id}, model {m.Model}{(m.Guard ? ", a guard" : "")}: foe {seen.IsFoe}");
        foreach (NpcDefinition n in people.Where(n => data.Monsters.Values.All(m => m.Id != n.Id)))
            if (client.World.Find(n.Id) is { IsFoe: true }) wrong.Add($"townsman {n.Name} {n.Id}, model {n.Model}: a foe");
        var looks = kinds.Where(m => !m.Guard && client.World.Find(m.Id) is { Category: EntityCategory.Npc }).ToList();
        output.WriteLine($"{kinds.Count} kinds of monsters, {kinds.Count(m => m.Guard)} of them guards; {people.Count} kinds of townspeople");
        output.WriteLine($"{looks.Count} kinds look like people and count now; {looks.Count(m => !m.Aggressive)} of them never begin a fight");
        output.WriteLine("they are: " + string.Join(", ", looks.Select(m => m.Name + (m.Aggressive ? "" : " (peaceful)")).Distinct().Order()));
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
        Assert.True(looks.Count >= 90, $"only {looks.Count}");
    }
}
