using OpenVCO.Client;
using OpenVCO.Formats.Models;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// "Bots running naked" (rc8 tester report): every kind of bot must be drawn dressed with the stock 0.70 client. A character
/// is drawn with its BodyType model (WornLook: the base body of its creation role, or the worn garment's WearModel /
/// WearModelF), whose 0.70 recipe (ini/objects/&lt;model&gt;.ini) puts the garment's textures (TEXTURES/object/actor/body/
/// &lt;TexColor&gt;/) on the body; a missing recipe, model or texture, or a garment of the other sex's rig, would leave it bare.
/// Checked for the whole wardrobe and for each kind of bot: the town crowd grown in the background, a headless playerbot
/// provisioned at login, a throwaway PvP bot (arena, cup, siege) and the throwaway crowd made around a player in town.
/// "Drawn dressed" also means covered: the 0.70 tables have two bare-chested bodies (3401003 / 3402003, the dock workers'
/// shorts: torso, arms and feet on the skin texture hand.bmp) that every check above passes, and population men were given
/// them at random (rc10: two crowd bots running naked through Bordeaux). <see cref="Bare"/> measures that on the model.
/// </summary>
[Collection("server")]
public sealed class BotClothesTests
{
    private readonly ITestOutputHelper _output;

    public BotClothesTests(ITestOutputHelper output) => _output = output;

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    private static bool FileIn(string dir, string name)
        => Directory.Exists(dir) && Directory.EnumerateFiles(dir).Any(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Why the body model would be drawn bare, or null when it is covered: the share of the chest (the body's centre between
    /// 55 % and 80 % of its height) and of the feet (below 6 %) drawn with the skin texture (hand*.bmp). Measured on the 0.70
    /// wardrobe: every garment and clothed creation body has at most 16 % skin on the chest (short sleeves, open collars) and
    /// 5 % on the feet; the bare-chested 3401003 / 3402003 have 36 % and 100 %.
    /// </summary>
    private static string? Bare(string gmPath)
    {
        GmModel gm = GmModel.Load(gmPath);
        float top = gm.Buffers.SelectMany(b => b.Positions).Max(p => p.Y);
        int chest = 0, chestSkin = 0, feet = 0, feetSkin = 0;
        foreach (GmObject part in gm.Objects)
        {
            if (part.VertexCount == 0 || part.TriangleCount == 0) continue;
            int texture = part.MaterialIndex >= 0 && part.MaterialIndex < gm.Materials.Length ? gm.Materials[part.MaterialIndex].DiffuseTexture : -1;
            bool skin = texture >= 0 && texture < gm.Textures.Length
                        && Path.GetFileName(gm.Textures[texture].Replace('\\', '/')).StartsWith("hand", StringComparison.OrdinalIgnoreCase);
            System.Numerics.Vector3[] positions = gm.Buffers[part.BufferIndex].Positions;
            for (int v = part.FirstVertex; v < part.FirstVertex + part.VertexCount; v++)
            {
                System.Numerics.Vector3 p = positions[v];
                if (p.Y <= top * 0.06f) { feet++; if (skin) feetSkin++; }
                else if (p.Y >= top * 0.55f && p.Y <= top * 0.8f && Math.Abs(p.X) <= 0.2f) { chest++; if (skin) chestSkin++; }
            }
        }
        if (chest > 0 && chestSkin > chest / 4) return $"bare-chested ({chestSkin * 100 / chest} % skin on the chest)";
        if (feet > 0 && feetSkin > feet / 2) return $"barefoot ({feetSkin * 100 / feet} % skin on the feet)";
        return null;
    }

    /// <summary>Why the body model would not be drawn dressed with this texture colour, or null when it is.</summary>
    private static string? Undressed(int model, int texColor)
    {
        string resource = Path.Combine(TestEnvironment.ClientPath!, "resource");
        if (StandIn(model) is var plain && plain != model) (model, texColor) = (plain, 0);
        if (model == 0) return "no body model";
        if (!FileIn(Path.Combine(resource, "ini", "objects"), model + ".ini")) return $"{model}: no ini/objects/{model}.ini";
        string gm = Directory.EnumerateFiles(Path.Combine(resource, "MODELS", "object", "actor", "body"))
            .FirstOrDefault(f => Path.GetFileName(f).Equals(model + ".GM", StringComparison.OrdinalIgnoreCase)) ?? "";
        if (gm.Length == 0) return $"{model}: no MODELS/object/actor/body/{model}.GM";
        string textures = Path.Combine(resource, "TEXTURES", "object", "actor", "body", texColor.ToString());
        foreach (string texture in GmModel.Load(gm).Textures.Select(t => Path.GetFileName(t.Replace('\\', '/'))).Where(t => t.StartsWith("34", StringComparison.Ordinal)))
            if (!FileIn(textures, texture + ".tx")) return $"{model}: no body texture {texColor}/{texture}";
        return Bare(gm) is { } bare ? $"{model}: {bare}" : null;
    }

    /// <summary>
    /// Shoulder height of a body model: the highest vertex off the body's centre line (|x| &gt; 0.15, so not a hood or a tall
    /// collar). The men's rig is the taller one: in every garment pair of the 0.70 wardrobe the men's cut is higher here.
    /// </summary>
    private static float Shoulders(int model)
    {
        model = StandIn(model);
        string dir = Path.Combine(TestEnvironment.ClientPath!, "resource", "MODELS", "object", "actor", "body");
        string gm = Directory.EnumerateFiles(dir).First(f => Path.GetFileName(f).Equals(model + ".GM", StringComparison.OrdinalIgnoreCase));
        return GmModel.Load(gm).Buffers.SelectMany(b => b.Positions).Where(p => Math.Abs(p.X) > 0.15f).Max(p => p.Y);
    }

    private static readonly Lazy<ItemModelFallbacks> Fallbacks = new(() => ItemModelFallbacks.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", ItemModelFallbacks.File)));

    /// <summary>For an outfit of our own the 0.70 body an original client is sent, undyed (the client's ItemModelCheck looks at our
    /// own models); any other body is itself.</summary>
    private static int StandIn(int model) => Fallbacks.Value.For(model);

    private static string? Undressed(CharacterRecord record, CreationData creation)
    {
        // the starter clothes are an article for real players only: a bot that had received them could be undressed
        if (record.HasStarterClothes) return "counts as having received the starter clothes as an article";
        WornLook look = WornLook.Of(record);
        bool female = CharacterSex.IsFemale(record);
        // the rig (role) is of the head's sex, and the drawn body is its creation body or a worn garment's cut for that sex
        CreationChoice? role = creation.Roles.FirstOrDefault(r => r.Id == record.Role && r.Sex == (female ? 1 : 0));
        if (role == null) return $"role {record.Role} is not a {(female ? "woman's" : "man's")} rig";
        bool garment = record.Bags != null && record.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)
                       && worn.Values.Any(i => ItemCatalog.Text(i.Name, "WearProp") == "BodyType" && ItemCatalog.Number(i.Name, female ? "WearModelF" : "WearModel") == look.Body);
        if (!garment && creation.Bodies.All(b => b.Id != look.Body)) return $"body {look.Body} is neither a creation body nor a worn garment";
        if (Undressed(look.Body, look.TexColor) is { } drawn) return drawn;
        // what shows when the garment comes off (sold, broken, swapped): the character's own body must be clothes too
        return Undressed(record.Body, 0) is { } own ? $"own body under the garment: {own}" : null;
    }

    /// <summary>
    /// Every archetype and sex (the four creation roles): the bodies a character can be given (DressedBodies: the population's
    /// draw; BodyFor: players, playerbots, starter clothes) are all drawn dressed; the bodies flagged Bare are the ones the
    /// model measures bare and no clothed one is flagged; a record on a bare body is put into its starter clothes.
    /// </summary>
    [Client070InstallFact]
    public void Bots_are_only_given_clothed_creation_bodies()
    {
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        CreationData creation = GameData.Load(settings).Creation;
        var bad = new List<string>();
        Assert.Equal(4, creation.Roles.Count);
        foreach (CreationChoice role in creation.Roles)
        {
            string who = $"role {role.Id} ({(role.Sex == 1 ? "woman" : "man")}, group {role.Group})";
            List<CreationChoice> bodies = creation.DressedBodies(role);
            if (bodies.Count == 0) bad.Add($"{who}: no clothed body");
            foreach (CreationChoice body in bodies.Append(creation.BodyFor(role)))
                if (Undressed(body.Id, 0) is { } why) bad.Add($"{who} may be given {why}");
        }
        foreach (CreationChoice body in creation.Bodies)
        {
            string dir = Path.Combine(TestEnvironment.ClientPath!, "resource", "MODELS", "object", "actor", "body");
            string gm = Directory.EnumerateFiles(dir).First(f => Path.GetFileName(f).Equals(body.Id + ".GM", StringComparison.OrdinalIgnoreCase));
            bool bare = Bare(gm) != null;
            if (bare != body.Bare) bad.Add($"creation body {body.Id} is {(bare ? "bare" : "clothed")} but flagged Bare = {body.Bare}");
            var record = new CharacterRecord { Body = body.Id };
            bool changed = creation.Dress(record);
            if (changed != body.Bare || creation.IsBare(record.Body)) bad.Add($"Dress({body.Id}) gave {record.Body}");
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    [Client070InstallFact]
    public void Every_garment_and_creation_body_is_drawn_dressed()
    {
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        GameData data = GameData.Load(settings);
        ItemCatalog.Load(settings);
        var bad = new List<string>();
        foreach (CreationChoice role in data.Creation.Roles)
            if (Undressed(data.Creation.BodyFor(role).Id, 0) is { } why) bad.Add($"creation body of role {role.Id}: {why}");
        int garments = 0;
        foreach (string item in ItemCatalog.Names.Where(n => ItemCatalog.Text(n, "WearProp") == "BodyType"))
        {
            garments++;
            int color = ItemCatalog.Number(item, "WearColor");
            int man = ItemCatalog.Number(item, "WearModel"), woman = ItemCatalog.Number(item, "WearModelF");
            if (Undressed(man, color) is { } whyMan) bad.Add($"{item} WearModel: {whyMan}");
            else if (Undressed(woman, color) is { } whyWoman) bad.Add($"{item} WearModelF: {whyWoman}");
            // the men's cut has the higher shoulders (a swapped pair would put a woman's garment on a man's rig)
            else if (man != woman && Shoulders(man) <= Shoulders(woman))
                bad.Add($"{item}: men's body {man} (shoulders {Shoulders(man):F2}) is not above women's {woman} ({Shoulders(woman):F2})");
        }
        Say($"{garments} garments checked");
        Assert.True(garments > 100, "the wardrobe did not load");
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    [Client070InstallFact]
    public async Task Every_kind_of_bot_spawns_dressed()
    {
        string work = TestFolders.New("clothes");
        Directory.CreateDirectory(work);
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.Admin.AllAccountsAreAdmins = true;
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.ListPort = 0;
        settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.Bots.AutoProvision = true;
        settings.PlayerBots.Count = 0;
        settings.SeaCombat.Encounters = false;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        settings.Population.Enabled = true;
        settings.Population.Size = 24;
        settings.Population.MinBotsAroundPlayer = 6;
        settings.Population.Seed = 4242;
        settings.Population.Guilds = false;
        await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
        BotPopulation population = server.Population!;
        await population.WarmUp.WaitAsync(TimeSpan.FromMinutes(3));
        DateTime deadline = DateTime.UtcNow.AddSeconds(60);
        while (population.Host == null && DateTime.UtcNow < deadline) await Task.Delay(100);
        Assert.NotNull(population.Host);
        var bad = new List<string>();
        void Check(string kind, CharacterRecord? record)
        {
            Assert.NotNull(record);
            WornLook look = WornLook.Of(record);
            Say($"{kind} {record.Name}: body {look.Body}/{look.TexColor}, role {record.Role}, face {record.Face}, pack {(string.IsNullOrEmpty(record.CharModel) ? "-" : record.CharModel)}");
            if (Undressed(record, server.Context.Data.Creation) is { } why) bad.Add($"{kind} {record.Name}: {why}");
        }

        // the town crowd, grown in the background (shop gear bought on the way)
        List<PopulationBot> crowd;
        lock (server.Context.World.Sync) crowd = population.Bots.ToList();
        Assert.NotEmpty(crowd);
        foreach (PopulationBot bot in crowd)
        {
            CharacterRecord? record;
            lock (server.Context.World.Sync) record = population.Record(bot);
            Check("crowd", record);
        }

        // a headless playerbot, provisioned at login
        var client = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = settings.Bots.AccountPrefix + "77", Password = "pw" });
        await client.JoinAsync();
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(15)), "playerbot not in the world");
        string playerbot = client.World.Self.Name;
        lock (server.Context.World.Sync) Check("playerbot", server.Context.World.FindPlayer(playerbot)?.Character);

        // throwaway PvP bots of a low and a high level band
        foreach (int level in new[] { 1, 60 })
        {
            var made = new TaskCompletionSource<PopulationBot?>(TaskCreationOptions.RunContinuationsAsynchronously);
            population.SpawnEphemeral(new BotPopulation.EphemeralOrder
            {
                For = playerbot,
                Level = level,
                Place = () => (settings.World.StartScene, settings.World.StartX, settings.World.StartY, settings.World.StartZ),
                Done = bot => made.TrySetResult(bot),
            });
            PopulationBot? pvp = await made.Task.WaitAsync(TimeSpan.FromMinutes(3));
            Assert.NotNull(pvp);
            lock (server.Context.World.Sync) Check($"pvp (level {level})", population.Record(pvp));
            lock (server.Context.World.Sync) population.Dismiss(pvp.Name);
        }
        client.Dispose();

        // the throwaway crowd grown around a real player in town (HangAround: the rc10 Bordeaux bots)
        using var townsman = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "clothes1", Password = "pw" });
        await townsman.JoinAsync("Townsman");
        Assert.True(await townsman.PumpUntilAsync(() => townsman.World.Self.MoveCount > 0, TimeSpan.FromSeconds(15)), "player not in the world");
        int scene = townsman.World.SceneId;
        List<PopulationBot> Crowd()
        {
            lock (server.Context.World.Sync)
                return population.Bots.Where(b => b.Ephemeral && b.CrowdFor == "Townsman" && server.Context.World.FindPlayer(b.Name) is { InWorld: true }).ToList();
        }
        deadline = DateTime.UtcNow.AddMinutes(3);
        while (Crowd().Count < 6 && DateTime.UtcNow < deadline) { townsman.Pump(); await Task.Delay(200); }
        List<PopulationBot> town = Crowd();
        Assert.True(town.Count >= 6, $"{town.Count} crowd bot(s) made around the player in scene {scene}");
        foreach (PopulationBot bot in town)
            lock (server.Context.World.Sync)
            {
                ClientSession session = server.Context.World.FindPlayer(bot.Name)!;
                Check("town crowd", session.Character);
                // and what the session shows the others is that look
                WornLook look = WornLook.Of(session.Character!);
                if (session.Properties.Int("BodyType", -1) != look.Body) bad.Add($"town crowd {bot.Name}: shows body {session.Properties.Int("BodyType", -1)}, wears {look.Body}");
            }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }
}
