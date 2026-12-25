using OpenVCO.Client;
using OpenVCO.Formats.Audio;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Who greets in words (docs/voices.md): everybody only in the language he speaks by birth, and nobody in another's instead.</summary>
[Collection("server")]
public sealed class TownVoicesTests(ServerFixture fixture)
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

    [ClientInstallFact]
    public async Task The_client_is_told_the_tongues_of_a_scene()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "townvoicea", Password = "secret" });
        await client.JoinAsync("townvoicea");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        string? reply = null;
        client.ScriptReceived += m => { if (m.Command == "TownVoices") reply = m.Text; };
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
    }
}
