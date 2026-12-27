using OpenVCO.Client;
using OpenVCO.Formats.Audio;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Who greets in words (docs/voices.md): everybody only in the language he speaks by birth, and nobody in another's instead.</summary>
[Collection("server")]
public sealed class TownVoicesTests(ServerFixture fixture, Xunit.Abstractions.ITestOutputHelper output)
{
    private const int Barcelona = 1016001, Athens = 1024001, London = 1007001;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private ServerContext Context => fixture.Server!.Context;

    [ClientInstallFact]
    public void Everybody_speaks_the_language_of_his_people_or_none()
    {
        var table = OpenVCO.Formats.Misc.NpcNameTable.Read(NpcNames.TablePath(Context.Settings)).Where(r => r.Name.Length > 0).ToLookup(r => r.Id);
        int speakers = 0;
        foreach (int scene in Context.Data.Npcs.Values.Select(n => n.Scene).Distinct())
            foreach ((int npc, string tongue, bool _) in TownVoices.Speakers(Context, scene))
            {
                Assert.Equal(scene, Context.Data.Npcs[npc].Scene);
                if (tongue == "en") Assert.All(table[npc.ToString()], r => Assert.StartsWith("pool: English", r.Source));
                Assert.All(table[npc.ToString()], r => Assert.DoesNotMatch("Catalan|Icelandic|Javanese|Wolof|Akan|Kongo|Somali|Indian|Sinhalese|Maya|Nahua|Malagasy|missionary|Mixed", r.Source));
                speakers++;
            }
        Assert.InRange(speakers, 400, 900);
        Assert.NotEmpty(TownVoices.Speakers(Context, London));
        Assert.Equal("en", TownVoices.TongueOf(Context, London));
        // the tavern keeper bids welcome, the bank clerk does not
        Assert.True(Assert.Single(TownVoices.Speakers(Context, 1007004)).Seller);
        Assert.False(TownVoices.Speakers(Context, London).Single(s => s.Npc == 20046).Seller);
        foreach ((int city, string own) in new[] { (Athens, "el"), (1026001, "tr"), (1058001, "zh"), (1012001, "es"), (1032001, "ar"), (1041002, "nl"), (1056002, "ja"), (1054001, "ko"), (1052002, "vi"), (1050002, "ms"), (1042002, "sw"), (1003001, "de"), (1010001, "fr"), (1022001, "it"), (1011001, "pt"), (1001001, "no"), (1035001, "sv") })
        {
            Assert.Equal(own, TownVoices.TongueOf(Context, city));
            Assert.Contains(TownVoices.Speakers(Context, city), s => s.Tongue == own);
        }
        // Barcelona, Bombay, Sri Lanka, Semarang, Dakar, Mogadishu, Reykjavik: no voice speaks their languages
        foreach (int scene in new[] { 1016001, 1048002, 1049002, 1051002, 1038002, 1043002, 1004001 })
        {
            Assert.Equal("", TownVoices.TongueOf(Context, scene));
            Assert.Empty(TownVoices.Speakers(Context, scene));
        }
    }

    [ClientInstallFact]
    public void Most_NPCs_of_the_towns_have_a_voice_that_fits_their_name()
    {
        int voiced = 0, people = 0;
        var women = OpenVCO.Formats.Misc.NpcNameTable.Read(NpcNames.TablePath(Context.Settings)).ToDictionary(r => r.Id, r => r.Source.EndsWith("(woman)"));
        foreach (NpcDefinition npc in Context.Data.Npcs.Values.Where(n => n.PersonalName.Length > 0))
        {
            VoiceBody body = VoicePeople.Of(npc.Model);
            people++;
            if (body == VoiceBody.None) continue;
            voiced++;
            if (women.TryGetValue(npc.Id.ToString(), out bool woman) && woman) Assert.True(body is VoiceBody.Woman or VoiceBody.OldWoman, $"{npc.Id} {npc.PersonalName} {npc.Model} is a woman by name");
        }
        Assert.True(voiced * 10 > people * 6, $"only {voiced} of {people} have a voice");
    }

    /// <summary>In Quanzhou the weapon merchant sounded like the Docker (28 m off) and the general merchant (17 m).</summary>
    [ClientInstallFact]
    public void Neighbours_have_places_of_their_own()
    {
        Dictionary<int, int> quanzhou = TownVoices.Places(Context, Context.Data.Npcs[20461].Scene);
        Assert.NotEqual(quanzhou[20461], quanzhou[20467]);
        Assert.NotEqual(quanzhou[20462], quanzhou[20467]);
        int near = 0, alike = 0;
        foreach (var scene in Context.Data.Npcs.Values.Where(n => VoicePeople.InTalk(n.Model) != VoiceBody.None).GroupBy(n => n.Scene))
        {
            Dictionary<int, int> places = TownVoices.Places(Context, scene.Key);
            Dictionary<int, string> tongues = TownVoices.Speakers(Context, scene.Key).ToDictionary(s => s.Npc, s => s.Tongue);
            string town = TownVoices.TongueOf(Context, scene.Key) is { Length: > 0 } own ? own : "en";
            string Group(NpcDefinition n) => tongues.GetValueOrDefault(n.Id, town) + (VoicePeople.InTalk(n.Model) is VoiceBody.Woman or VoiceBody.OldWoman);
            NpcDefinition[] all = [.. scene];
            for (int i = 0; i < all.Length; i++)
                for (int j = 0; j < i; j++)
                    if (Group(all[i]) == Group(all[j]) && Math.Pow(all[i].X - all[j].X, 2) + Math.Pow(all[i].Z - all[j].Z, 2) <= 900)
                    {
                        near++;
                        if (places[all[i].Id] == places[all[j].Id]) alike++;
                    }
        }
        output.WriteLine($"{alike} of {near} pairs of neighbours share a place");
        Assert.True(alike * 20 <= near, $"{alike} of {near} pairs of neighbours share a place");
    }

    [ClientInstallFact]
    public async Task The_client_is_told_the_tongues_of_a_scene()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "townvoicea", Password = "secret" });
        await client.JoinAsync("townvoicea");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        string? reply = null, places = null;
        client.ScriptReceived += m => { if (m.Command == "TownVoices") reply = m.Text; else if (m.Command == "TownVoicePlaces") places = m.Text; };
        async Task<string[]> ask() { reply = null; client.Command("TownLife Voices"); await client.PumpUntilAsync(() => reply != null, Wait); return reply!.Split(' ', StringSplitOptions.RemoveEmptyEntries); }
        void go(int scene) { lock (Context.World.Sync) Context.World.Sessions.Last(s => s.InWorld && s.Name.Equals("townvoicea", StringComparison.OrdinalIgnoreCase)).EnterScene(scene); }
        go(Barcelona);
        await client.PumpUntilAsync(() => client.World.SceneId == Barcelona, Wait);
        Assert.Equal(["TownVoices", Barcelona.ToString(), "-", "0"], await ask());
        go(London);
        await client.PumpUntilAsync(() => client.World.SceneId == London, Wait);
        string[] w = await ask();
        Assert.Equal(["TownVoices", London.ToString(), "en"], w[..3]);
        Assert.Equal(4 + 3 * int.Parse(w[3]), w.Length);
        Assert.True(int.Parse(w[3]) > 5);
        string[] p = places!.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(["TownVoicePlaces", London.ToString()], p[..2]);
        Assert.Equal(3 + 2 * int.Parse(p[2]), p.Length);
        Assert.True(int.Parse(p[2]) >= int.Parse(w[3]) / 2);
    }
}
