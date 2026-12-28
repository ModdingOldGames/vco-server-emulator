using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>A piece of ship equipment exchanged with the Equip page and the bag full was lost.</summary>
[Collection("server")]
public sealed class ShipRoomTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int Athens = 1024001, Genoa = 1018001;

    private sealed record Captain(GameClient Client, string Name, List<string> Said, List<string> Scripts);

    private async Task<Captain> JoinAsync(string account, int scene = Athens)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        var captain = new Captain(client, account[..1].ToUpperInvariant() + account[1..], [], []);
        client.SystemMessageReceived += m => { lock (captain.Said) captain.Said.Add(m.Text); };
        client.ScriptReceived += m => { lock (captain.Scripts) captain.Scripts.Add(m.Text); };
        await client.JoinAsync(captain.Name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        await GoAsync(captain, scene);
        return captain;
    }

    private static async Task GoAsync(Captain captain, int scene)
    {
        captain.Client.Say("/go " + scene);
        Assert.True(await captain.Client.PumpUntilAsync(() => captain.Client.World.SceneId == scene && captain.Client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await captain.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
    }

    private T On<T>(Captain captain, Func<ClientSession, T> action)
    {
        ServerContext context = fixture.Server!.Context;
        lock (context.World.Sync) return action(context.World.FindPlayer(captain.Name)!);
    }

    private static async Task HearAsync(Captain captain, string words)
        => Assert.True(await captain.Client.PumpUntilAsync(() => { lock (captain.Said) return captain.Said.Any(t => t.Contains(words, StringComparison.Ordinal)); }, Wait),
            $"not said: {words}; heard: {string.Join(" | ", captain.Said)}");

    private static ItemStack One(string name, int wear = 0) => new() { Name = name, Amount = 1, Wear = wear };

    private static void Full(ClientSession s)
    {
        foreach (var page in new[] { s.Bags[ViewId.ShipEquip], s.Bags[ViewId.BagEquip], s.Items })
            for (int slot = 1; slot <= 99; slot++) page[slot] = One("NEW_001", 1);
    }

    [ClientInstallTheory]
    [InlineData("Figurehead"), InlineData("Armour"), InlineData("Net")]
    public async Task With_no_room_left_a_new_piece_is_refused_and_the_old_one_stays(string kind)
    {
        Captain captain = await JoinAsync("itroom" + kind.ToLowerInvariant());
        using GameClient owner = captain.Client;
        string oldOne = kind == "Figurehead" ? "IDName00003992" : kind == "Armour" ? "IDName00004052" : "IDName00003395";
        string Worn(ClientSession s) => (kind == "Figurehead" ? s.Character.ShipFigurehead : kind == "Armour" ? s.Character.ShipArmour : s.Character.ShipNet) is { } i ? $"{i.Name}/{i.Wear}" : "-";
        On(captain, s =>
        {
            s.EnsureFleet();
            s.EnsureShipState();
            if (kind == "Figurehead") s.Character.ShipFigurehead = One(oldOne, 5);
            else if (kind == "Armour") s.Character.ShipArmour = One(oldOne, 5);
            else s.Character.ShipNet = One(oldOne, 5);
            Full(s);
            s.Bags[ViewId.BagArticle][1] = One(oldOne);
            s.FitShipArm(ViewId.BagArticle, 1);
            return 0;
        });
        await HearAsync(captain, "There is no room for the");
        Assert.Equal((oldOne + "/5", oldOne), On(captain, s => (Worn(s), s.Bags[ViewId.BagArticle][1].Name)));

        // the slot the new piece leaves is room enough
        On(captain, s => { s.Bags[ViewId.BagArticle].Remove(1); s.Bags[ViewId.ShipEquip][1] = One(oldOne); s.FitShipArm(ViewId.ShipEquip, 1); return 0; });
        Assert.Equal((oldOne + "/0", 5), On(captain, s => (Worn(s), s.Bags[ViewId.ShipEquip][1].Wear)));
    }

    [ClientInstallFact]
    public async Task With_no_room_left_the_shipyard_sells_no_arm_in_the_place_of_another()
    {
        Captain captain = await JoinAsync("itroombuy");
        using GameClient owner = captain.Client;
        NpcDefinition boss = On(captain, s => s.Context.Data.Npcs.Values.First(npc => npc.Name == "Shipyard Boss" && npc.Scene / 1000 == Athens / 1000 && npc.Shop != null && npc.Shop.Values.SelectMany(list => list).Any(ClientSession.IsShipArm)));
        await GoAsync(captain, boss.Scene);
        On(captain, s => { s.EnsureFleet(); s.EnsureShipState(); s.SetMoney(1_000_000); s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_BUMP", Level = 10 }); s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_HOOK", Level = 10 }); s.TalkingTo = boss.Id; s.OpenShipyard(); return 0; });
        Assert.True(await captain.Client.PumpUntilAsync(() => captain.Client.World.View(SeaPackets.YardEquipmentView)?.Items.Count > 0, Wait), "no shelf");
        var hook = captain.Client.World.View(SeaPackets.YardEquipmentView)!.Items.First(i => ClientSession.IsShipArm(Convert.ToString(i.Value["Name"])!));
        string name = Convert.ToString(hook.Value["Name"])!;
        int cell = ClientSession.ArmSlotOf(name);
        string Worn(ClientSession s) => cell == 2 ? $"{s.Character.ShipRam}/{s.Character.ShipRamWear}" : cell == 7 ? $"{s.Character.ShipThrower}/{s.Character.ShipThrowerWear}" : $"{s.Character.ShipHook}/{s.Character.ShipHookWear}";
        On(captain, s =>
        {
            if (cell == 2) (s.Character.ShipRam, s.Character.ShipRamWear) = (name, 3);
            else if (cell == 7) (s.Character.ShipThrower, s.Character.ShipThrowerWear) = (name, 3);
            else (s.Character.ShipHook, s.Character.ShipHookWear) = (name, 3);
            Full(s);
            s.ShipyardBuy(SeaPackets.YardEquipmentView, hook.Key, 1);
            return 0;
        });
        await HearAsync(captain, "There is no room for the");
        Assert.Equal((name + "/3", 1_000_000), On(captain, s => (Worn(s), s.Money)));
        On(captain, s => { s.Bags[ViewId.ShipEquip].Remove(1); s.ShipyardBuy(SeaPackets.YardEquipmentView, hook.Key, 1); return 0; });
        Assert.Equal((name + "/0", name, 3), On(captain, s => (Worn(s), s.Bags[ViewId.ShipEquip][1].Name, s.Bags[ViewId.ShipEquip][1].Wear)));
        Assert.True(On(captain, s => s.Money) < 1_000_000);
    }

    /// <summary>One free slot is enough on whichever page of the bag it is: the ram, hook or thrower taken off went to one page
    /// only, and was lost when just the other had room.</summary>
    [ClientInstallTheory]
    [InlineData("IDName00000922", ViewId.BagEquip), InlineData("IDName00000922", ViewId.BagItems)]
    [InlineData("IDName00003584", ViewId.BagEquip), InlineData("IDName00003584", ViewId.BagItems)]
    [InlineData("IDName00003604", ViewId.BagEquip), InlineData("IDName00003604", ViewId.BagItems)]
    public async Task An_arm_bought_in_the_place_of_another_leaves_the_old_one_on_either_page_of_the_bag(string name, int page)
    {
        Captain captain = await JoinAsync("itpage" + name[^3..] + (page == ViewId.BagEquip ? "e" : "i"));
        using GameClient owner = captain.Client;
        NpcDefinition boss = On(captain, s => s.Context.Data.Npcs.Values.First(npc => npc.Name == "Shipyard Boss" && npc.Scene / 1000 == Athens / 1000));
        await GoAsync(captain, boss.Scene);
        On(captain, s =>
        {
            s.EnsureFleet();
            s.EnsureShipState();
            s.SetMoney(1_000_000);
            s.TalkingTo = boss.Id;
            foreach (string key in new[] { "US_BUMP", "US_HOOK" }) s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = 10 });
            CharacterRecord c = s.Character;
            if (ClientSession.ArmSlotOf(name) == 2) (c.ShipRam, c.ShipRamWear) = (name, 3);
            else if (ClientSession.ArmSlotOf(name) == 7) (c.ShipThrower, c.ShipThrowerWear) = (name, 3);
            else (c.ShipHook, c.ShipHookWear) = (name, 3);
            Full(s);
            Page(s).Remove(1);
            typeof(ClientSession).GetMethod("BuyShipArm", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(s, [name]);
            return 0;
        });
        Dictionary<int, ItemStack> Page(ClientSession s) => page == ViewId.BagEquip ? s.Bags[ViewId.BagEquip] : s.Items;
        Assert.True(On(captain, s => s.Money) < 1_000_000, string.Join(" | ", captain.Said));
        Assert.Equal((name, 3), On(captain, s => (Page(s)[1].Name, Page(s)[1].Wear)));
        Assert.Equal(0, On(captain, s => s.Character.ShipRamWear + s.Character.ShipHookWear + s.Character.ShipThrowerWear));
    }
}
