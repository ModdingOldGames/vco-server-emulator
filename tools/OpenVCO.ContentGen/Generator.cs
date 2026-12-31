using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Scenes;

namespace OpenVCO.ContentGen;

public sealed partial class Generator
{
    private const int FirstLinkId = 50000;
    private const int FirstNpcId = 20000;
    private const int FirstMonsterId = 100000;

    private readonly ClientData _client;
    private readonly string _gameFolder;
    private readonly string _fanFolder;
    private readonly string _output;
    private readonly Dictionary<int, SceneInfo> _scenes = new();
    private readonly List<LinkOut> _links = new();
    private readonly List<NpcOut> _npcs = new();
    private readonly List<MonsterOut> _monsters = new();
    private readonly List<string> _notes = new();

    private FanGameFaqs? _faq;
    private FanFandomGoods? _fandom;
    private JsonElement _handNpcs;
    private JsonElement _handLinks;
    private JsonElement _handMonsters;
    private JsonElement _handGoods;
    private JsonElement _handProps;

    public Generator(string client, string gameFolder, string fanFolder, string output)
    {
        _client = new ClientData(client);
        _gameFolder = gameFolder;
        _fanFolder = fanFolder;
        _output = output;
    }

    public void Run()
    {
        LandHpFit.Load(_gameFolder, _notes);
        LoadHandMade();
        LoadFan();
        ReadScenes();
        ClassifyMarks();
        BuildLinks();
        ApplyResearchEntrances();
        AddInstancePortals070();
        RemoveBoardingDeckDoors();
        PlaceMadagascarCaveDoor();
        KeepDoorsOnOpenGround();
        BuildItems();
        if (Is070) ApplyWorld070TraderGoods();
        AddGoodsOnSale070();
        BuildNpcs();
        BuildMonsters();
        if (Is070)
        {
            Build070Monsters();
            Build070Npcs();
        }
        BuildGameplay();
        if (Is070)
        {
            BuildJournal070();
            Build070Loot();
            ApplyResearch070Monsters();
            ApplyDocumentedHp();
            ApplyResearch070Items();
            FinishJournal070();
            Add070RescuePrisoners();
        }
        ApplyGaps3();
        ApplyGaps3Quests();
        if (Is070) ApplyBboSpawns070();
        AssignKillExp();
        AssignRespawn();
        if (Is070)
        {
            ApplyWorld070();
            ApplyResearchV3070();
            ApplyResearchV4070();
            ApplyResearchV5070();
            ApplyResearchRu070();
            ApplyResearchForumsEn070();
            ApplyResearchWeb070();
            AuditQuestBoard070();
        }
        ApplyItemResearch070();
        ApplyResearchV4070Items();
        if (Is070)
        {
            ApplyResearchV6070();
            ApplyResearchSfvc070();
            ApplyResearchIggSite070();
            ApplyResearchIggForum070();
            ApplyResearchWoniu070();
            ApplyResearchV7070();
            ApplyResearchVcWiki070();
            ApplyBbo070();
            RefitEstimates070();
            CalibrateLoneBboStoryChains070();
            CalibrateNoviceGuide070();
            RescaleTutorialVocation070();
            RebuildLabourQuests070();
            ApplyCityTaskObjectives070();
            ApplySwappedMonsterNames070();
            SwapMummyStats070();
            ApplyTreasureGuide2008();
            ApplyPlantingVideo2007();
            ApplyGearBboWiki070();
            FitTelescopeQuests();
            AddDiscoveryIdentifiers();
            ApplyDiscoveryDirectory();
            ApplyGatheringDistricts();
            ApplyAlmanac109();
            ApplySkeletonTrophies070();
            ApplyTrophies070();
            ApplyBboLandDrops1229();
            PlaceQuestNpcsAtWorldPins070();
            // Append the port officials after quest NPCs to preserve their assigned ids.
            AddPracticeFields070();
            PlaceCityLeaders();
            PlaceServiceNpcsAtWorldPins070();
            // last of the NPC passes: the stand-in taverns' guests get new ids after every other NPC
            PlaceStandInGuests070();
            ApplyNpcPortraitModels070();
            CapGuessedQuestRewards070();
            RebuildStoryChains070();
            ApplyAresJournal070();
            GateShortenedSourcedQuests070();
            ApplyGuildQuests070();
            ApplyQuestLines070();
            ApplyQuestNpcNames070();
            ApplyQuestRewrites070();
            ApplyQuestOrder070();
            ApplyQuestAmounts070();
            ApplyRebornChains();
            ApplyRebornSlots();
            FitNoviceWeaponsToBlacksmith070();
        }
        if (Is070)
        {
            ApplyBboNpcs070();
            MergeDoubledPersons070();
            ApplyBboMonsterHp070();
            ApplyBboGuardsAndPlants070();
            AddQuestTargetSpawns070();
        }
        KeepNpcsOnOpenGround();
        KeepMonstersOnGround();
        RetryCraftRecipes();
        BuildRecipeFamilies();
        BuildDrawings();
        if (Is070)
        {
            ApplyBboLiveShops070();
            ApplyBboSurveyShops070();
            TakeUselessDrawingsOffShelves();
            SellQuestDrawings();
        }
        FillLabourTwinArticles();
        ApplyBotEconomyGatherables();
        if (Is070) ApplyRebornClothes();
        if (Is070) ApplyCompanyArticles();
        if (Is070) ApplyPairWeapons();
        if (Is070) ApplyOverlandArticles();
        if (Is070) SellShipbuilderHammers();
        ApplyWearableAppearance070();
        ApplyItemModelAudit070();
        ApplyShopIconAudit070();
        ApplyBboAtlas070();
        ApplyPictureFixes070();
        ApplyDiscoveryPictures070();
        if (Is070) ApplyNpcLooks070();
        // personal names and titles, after every NPC pass (docs/npc-names.md)
        NameNpcs070();
        // the owner's pacing trims, after every pass that writes quests and item stats (docs/design/quest-gaps.md)
        ApplyRebornPacing();
        ApplyAresGates();
        // nothing placed above depends on it: people and monsters keep their places when an exit moves to its 0.70 pin
        PlaceExitsAtWorldPins070();
        // last: nothing placed above depends on the metre or two a marker steps out of its wall
        StandMarkersOnTheGround();
        if (Is070) AddJejudoWolves070();
        if (Is070) AddQuestMonsters070();
        if (Is070) FillEmptyGround070();
        if (Is070) ApplyQuestFoes070();
        if (Is070) ApplyRepeatableTaskPay070();
        if (Is070) ApplyBboSilver1230();
        if (Is070) GradeMonsterDrops(); // every loot table is final
        if (Is070) AddPartnerReward(752, "ZZB001846", "ZZB001352"); // Carol Robe (Ordinary): the reward text names the woman's only
        if (Is070) AddPartnerReward(848, "ZZB001398", "ZZB001482"); // Sapphire Headdress: the other lines of this choice have both cuts, this one the man's only
        if (Is070) ApplyOutfitProfessions070();
        if (Is070) ApplyDecidedPrices();
        if (Is070) ApplyCreatureLooks070(); // the look alone: everything above went by the old numbers
        MarkTwoHandedWeapons(); // every weapon's model is final
        WriteAll();
    }

    private void LoadHandMade()
    {
        _handNpcs = ReadJson("npcs.json");
        _handLinks = ReadJson("scenelinks.json").GetProperty("Links");
        _handMonsters = ReadJson("monsters.json");
        _handGoods = ReadJson("items.json").GetProperty("Goods");
        _handProps = ReadJson("itemprops.json");
    }

    private JsonElement ReadJson(string file)
    {
        string path = Path.Combine(_gameFolder, file);
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return document.RootElement.Clone();
    }

    private void LoadFan()
    {
        string faq = Path.Combine(_fanFolder, "gamefaqs-vken85.json");
        if (File.Exists(faq))
        {
            _faq = Json.Read<FanGameFaqs>(faq);
            foreach (FanPort port in _faq?.Ports ?? new List<FanPort>())
                foreach (FanEntry good in port.Goods)
                    if (Curated.FaqPriceSlips.TryGetValue((port.Name, good.Name), out int price)) good.Price = price;
        }
        else _notes.Add("fan table gamefaqs-vken85.json missing: shops, goods prices and enemies fall back to defaults");
        string fandom = Path.Combine(_fanFolder, "fandom-trade-goods.json");
        if (File.Exists(fandom)) _fandom = Json.Read<FanFandomGoods>(fandom);
    }

    // ---------------------------------------------------------------- text helpers

    public static string Norm(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        string lower = text!.ToLowerInvariant().Replace("&amp;", " ").Replace("'s", "s");
        lower = Regex.Replace(lower, "[^a-z0-9]+", " ").Trim();
        return Regex.Replace(lower, " +", " ");
    }

    private static readonly HashSet<string> PlaceSuffixWords = new()
        { "city", "port", "dock", "offshore", "suburb", "suburbs", "inland", "beach", "island", "isle", "village", "bandit", "camp", "tavern", "yard", "church", "caves", "cave" };

    private static string PlaceFromName(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        while (words.Count > 1 && PlaceSuffixWords.Contains(words[^1].ToLowerInvariant())) words.RemoveAt(words.Count - 1);
        return string.Join(' ', words);
    }

    private static readonly string[] Unwanted = { "IDName", "Other_", "CTEXT_" };

    private string MarkText(string key)
    {
        string? name = _client.Name(key);
        if (name == null || name.Any(c => c > 0x7e)) return "";
        return name.Trim();
    }

    private static float F(IniSection section, string key) => section.GetFloat(key) ?? float.NaN;

    // ---------------------------------------------------------------- scenes

    private void ReadScenes()
    {
        IniFile? pictures = _client.Exists("ini/window/switchscene.ini") ? _client.Ini("ini/window/switchscene.ini") : null;
        // the scene inis, then the taverns and churches 0.70 names without one, built from their template's ini
        // (OpenVCO.Formats.Scenes.SceneStandIns: same room, own id, name, minimap and NPC pins) [our addition]
        var sceneFiles = new List<(int Id, string File)>();
        foreach (string file in _client.Files("ini/scenes", "*.ini"))
            if (int.TryParse(Path.GetFileNameWithoutExtension(file), out int fileId)) sceneFiles.Add((fileId, file));
        foreach ((int standIn, int template) in OpenVCO.Formats.Scenes.SceneStandIns.Templates)
            if (sceneFiles.All(s => s.Id != standIn) && sceneFiles.FirstOrDefault(s => s.Id == template) is { File: not null } t)
                sceneFiles.Add((standIn, t.File));
        foreach ((int id, string file) in sceneFiles)
        {
            SceneDefinition definition = SceneDefinition.Parse(IniFile.Parse(ClientData.Clean(File.ReadAllBytes(file)), null, true), id);
            var scene = new SceneInfo
            {
                Id = id,
                Sea = definition.IsSea,
                City = definition.IsCity,
                Island = definition.IsIsland,
                LoadingPicture = pictures?.Get("selectpic", id.ToString()) ?? definition.ScenePicture,
            };
            foreach ((string model, _) in definition.PreloadModels)
            {
                Match m = Regex.Match(model, @"(33\d{5})$");
                if (m.Success) scene.PreloadCreatures.Add(int.Parse(m.Value));
            }
            scene.PreloadCreatures = scene.PreloadCreatures.Distinct().ToList();

            if (definition.WalkPatch is { } walk && _client.Resources.FindModel(walk.ModelFile) is { } walkFile)
            {
                try
                {
                    scene.Surface = new Surface(GmModel.Load(walkFile));
                    scene.WalkPatch = scene.Surface.TriangleCount > 0;
                }
                catch (Exception exception) when (exception is FormatException or IOException or ArgumentException)
                {
                    _notes.Add($"scene {id}: walk patch unreadable ({exception.Message})");
                }
            }

            if (scene.Sea && !scene.City && definition.Models.FirstOrDefault(m => m.IsMainModel && m.Visible) is { } land
                && _client.Resources.FindModel(land.ModelFile) is { } landFile)
            {
                try
                {
                    GmModel landModel = GmModel.Load(landFile);
                    scene.LandCenterX = landModel.BoundsCenter.X;
                    scene.LandCenterZ = landModel.BoundsCenter.Z;
                }
                catch (Exception exception) when (exception is FormatException or IOException or ArgumentException)
                {
                    _notes.Add($"scene {id}: main model unreadable ({exception.Message})");
                }
            }

            string mapPath = $"ini/window/map/{id}.ini";
            // a stand-in without its own minimap (the Barcelona and Venice churches) takes the template's marks
            bool ownMap = _client.Exists(mapPath);
            if (!ownMap) mapPath = $"ini/window/map/{OpenVCO.Formats.Scenes.SceneStandIns.FilesOf(id)}.ini";
            if (_client.Exists(mapPath))
            {
                IniSection map = _client.Ini(mapPath).Global;
                // (a borrowed minimap names the template: the stand-in keeps its default "<place> Tavern / Church")
                scene.NameKey = ownMap ? map.Get("name")?.Trim() : null;
                scene.Name = ownMap ? _client.Name(scene.NameKey) ?? "" : "";
                float cx = F(map, "centerx"), cz = F(map, "centerz"), w = F(map, "width");
                if (!float.IsNaN(cx)) scene.MapCenterX = cx;
                if (!float.IsNaN(cz)) scene.MapCenterZ = cz;
                if (!float.IsNaN(w)) scene.MapWidth = w;
                int count = map.GetInt("mark_count", 0);
                for (int i = 0; i < count; i++)
                {
                    string key = map.Get($"mark{i}.name")?.Trim() ?? "";
                    float x = F(map, $"mark{i}.x"), z = F(map, $"mark{i}.y");
                    if (float.IsNaN(x) || float.IsNaN(z)) continue;
                    scene.Marks.Add(new Mark { Index = i, Key = key, Text = MarkText(key), X = x, Z = z });
                }
                if (OpenVCO.Formats.Scenes.SceneStandIns.IsStandIn(id) && ownMap) StandInMapFromTemplate(scene, id);
            }
            if (Curated.SceneNames.TryGetValue(id, out string? fixedName)) scene.Name = fixedName;

            Vector3 spawn = scene.Surface?.Center() ?? new Vector3(scene.MapCenterX ?? 0f, 0f, scene.MapCenterZ ?? 0f);
            scene.SpawnX = spawn.X;
            scene.SpawnY = spawn.Y;
            scene.SpawnZ = spawn.Z;
            _scenes[id] = scene;
        }

        foreach (SceneInfo scene in _scenes.Values) scene.Kind = KindOf(scene);

        // Places: from scene names of the main kinds; others inherit the group's place.
        var groupPlace = new Dictionary<int, string>();
        foreach (IGrouping<int, SceneInfo> group in _scenes.Values.Where(s => s.Group != 1000 && s.Id < 1900000).GroupBy(s => s.Group))
        {
            string? place = group.Where(s => s.Name.Length > 0 && s.Kind is "city" or "dock" or "offshore" or "suburb" or "island")
                .Select(s => PlaceFromName(s.Name)).GroupBy(p => p).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
            if (place != null) groupPlace[group.Key] = place;
        }
        foreach (SceneInfo scene in _scenes.Values)
        {
            scene.Place = Curated.PlaceOverride(scene.Id)
                ?? (scene.Group == 1000 ? "High Seas" : scene.Id >= 1900000 ? "Prologue" : groupPlace.GetValueOrDefault(scene.Group, "Unknown"));
            if (scene.Name.Length == 0) scene.Name = DefaultName(scene);
        }
    }

    private static string KindOf(SceneInfo scene)
    {
        int s = scene.Suffix;
        string name = Norm(scene.Name);
        if (scene.Group == 1000) return "ocean";
        if (scene.Id >= 1900000 || scene.Id == 1999001) return "instance";
        if (s == 3) return "offshore";
        if (s == 999) return "suburb";
        if (s == 2 || s == 12) return "dock";
        if (s == 1 || s == 11)
        {
            if (scene.Group >= 1500 && scene.Group != 1521)
                return name.EndsWith("inland") ? "suburb" : "island";
            return "city";
        }
        if (s is 4 or 5 or 6 or 7) return scene.Group >= 1500 && s != 4 ? "instance" : "interior";
        return "instance";
    }

    private static string DefaultName(SceneInfo scene)
    {
        string label = scene.Kind switch
        {
            "interior" => scene.Suffix switch { 4 => "Tavern", 6 => "Church", 7 => "Tavern Yard", _ => "Interior" },
            "instance" when scene.LoadingPicture?.Contains("cave", StringComparison.OrdinalIgnoreCase) == true => "Cave",
            "instance" when scene.Id >= 1900000 => "Prologue Scene " + scene.Id,
            "instance" => "Instance " + scene.Suffix,
            "offshore" => "Offshore",
            _ => scene.Kind,
        };
        return scene.Id >= 1900000 ? label : scene.Place + " " + label;
    }

    private IEnumerable<SceneInfo> InPlace(string place) => _scenes.Values.Where(s => s.Place == place && s.Group != 1000).OrderBy(s => s.Id);

    private SceneInfo? OfKind(string place, params string[] kinds)
    {
        foreach (string kind in kinds)
        {
            SceneInfo? hit = InPlace(place).Where(s => s.Kind == kind).OrderBy(s => s.Suffix is 1 or 2 or 3 or 999 ? 0 : 1).FirstOrDefault();
            if (hit != null) return hit;
        }
        return null;
    }

    private SceneInfo? MainOf(string place) => OfKind(place, "city", "dock", "island", "suburb");

    private SceneInfo? DockOf(string place)
        => InPlace(place).Where(s => s.Marks.Any(m => m.Role == "Docker")).OrderBy(s => s.Kind == "dock" ? 0 : 1).FirstOrDefault()
           ?? OfKind(place, "dock")
           ?? InPlace(place).FirstOrDefault(s => s.Marks.Any(m => Norm(m.Text) == "sail off"))
           ?? OfKind(place, "island", "city");

    private SceneInfo? OffshoreOf(string place) => OfKind(place, "offshore");

    private string? FindPlace(string text)
    {
        string wanted = Norm(text);
        wanted = Regex.Replace(wanted, " (adventure island|island|isle)$", "");
        if (Curated.PlaceAliases.TryGetValue(wanted, out string? alias)) wanted = alias;
        foreach (string place in _scenes.Values.Select(s => s.Place).Distinct())
            if (Norm(place) == wanted) return place;
        return null;
    }
}
