using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Pets (docs/pets.md, data/game/pets.json): the tame places and Pet Merchants, taming with a capture food (cast, moving
/// breaks it, the roll), whistles, care and growth by the IGG 2008 rules, death, gear and skills, the pet fighting beside
/// its owner and seen by others.
/// </summary>
[Collection("server")]
public sealed class PetTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int AthensSuburb = 1024999;
    private const string RedFox = "IDName_Pet0030";
    private const string CanineFood = "IDName_feed0040";

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<ScriptMessage>> _scripts = new();
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public PetTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private PetCatalog Pets => PetCatalog.For(_fixture.Server!.Settings);

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070,
        });
        var scripts = new List<ScriptMessage>();
        var notices = new List<string>();
        client.ScriptReceived += message => { lock (scripts) scripts.Add(message); };
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        _scripts[client] = scripts;
        _notices[client] = notices;
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        Assert.True(await client.PumpUntilAsync(() => Find(account) != null, Wait), "no session");
        return client;
    }

    private ClientSession? Find(string account)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private T OnServer<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(Find(client.Options.Account)!);
    }

    private bool Got(GameClient client, Func<ScriptMessage, bool> match)
    {
        lock (_scripts[client]) return _scripts[client].Any(match);
    }

    private Task<bool> GetAsync(GameClient client, Func<ScriptMessage, bool> match) => client.PumpUntilAsync(() => Got(client, match), Wait);

    private async Task<bool> HearAsync(GameClient client, string fragment)
        => await client.PumpUntilAsync(() => { lock (_notices[client]) return _notices[client].Any(t => t.Contains(fragment, StringComparison.OrdinalIgnoreCase)); }, Wait);

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task GoAsync(GameClient client, int scene)
    {
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 300);
    }

    /// <summary>A live tamable Red Fox of Athens Suburb and where it stands.</summary>
    private (MonsterDefinition Monster, float X, float Z) Fox()
    {
        lock (World.Sync)
        {
            foreach ((int id, PetSpecies species) in Pets.ByTamable.Where(p => p.Value.Key == RedFox).OrderBy(p => p.Key))
            {
                MonsterDefinition monster = Context.Data.Monsters[id];
                MonsterState state = World.Monster(monster, 0);
                if (state.Dead) continue;
                // it stands still for the test: one that wandered off meanwhile is out of the food's reach
                (state.WalkingUntil, state.NextWanderAt) = (0, GameClock.TickCount64 + 120_000);
                return (monster, state.X, state.Z);
            }
        }
        throw new InvalidOperationException("no live tamable fox");
    }

    private int BagSlotOf(GameClient client, string item) => OnServer(client, s => s.Items.FirstOrDefault(p => p.Value.Name == item).Key);

    // ---------------------------------------------------------------- data

    [ClientInstallFact]
    public void The_client_guide_tame_places_merchants_and_goods_are_installed()
    {
        Assert.Equal(18, Pets.Species.Count);
        foreach (PetSpecies species in Pets.Species)
        {
            List<MonsterDefinition> tamable = Pets.ByTamable.Where(p => p.Value == species).Select(p => Context.Data.Monsters[p.Key]).ToList();
            Assert.Equal(Pets.Rules.TamablesPerSpot, tamable.Count);
            Assert.All(tamable, m => Assert.Equal(species.Scene, m.Scene));
            Assert.All(tamable, m => Assert.False(m.Aggressive));
            Assert.All(tamable, m => Assert.StartsWith("Tamable ", m.Name));
            Assert.True(Context.Data.Items.Goods.ContainsKey(species.Whistle), species.Whistle);
            Assert.True(Context.Data.Items.Goods.ContainsKey(species.Bait), species.Bait);
        }
        // the four petnpc01 markers of the client minimaps: Seville, Athens, Cape Town port, Zhigu port
        Assert.Equal([1012001, 1024001, 1041002, 1057002], Pets.Merchants.Select(m => m.Scene).ToArray());
        foreach (PetMerchant merchant in Pets.Merchants)
        {
            NpcDefinition npc = Context.Data.Npcs[merchant.Id];
            Assert.Equal("Pet Merchant", npc.Name);
            Assert.Contains(CanineFood, npc.Shop![17]);
            Assert.Contains("Pet_SB0010", npc.Shop![17]);
            Assert.Contains("Seawhistle001", npc.Shop[17]);
            Assert.Contains("Seawhistle002", npc.Shop[17]);
            Assert.Contains("PetRosterSlot", npc.Shop[17]);
            Assert.Contains("PetArm6305", npc.Shop[17]);
            Assert.Contains("IDName_Vet0010", npc.Shop![17]);
        }
        // EXP to the next level = level x 12 + 6 [IGG 2008]
        Assert.Equal(18, Pets.Rules.ExperienceToNext(1));
        Assert.Equal(1194, Pets.Rules.ExperienceToNext(99));
        Assert.Equal("Pet", ItemCatalog.Text(CanineFood, "GoodsType"));
    }

    /// <summary>A pet is shown by its own portrait, never by the whistle; the whistle as an article keeps its icon.</summary>
    [Client070InstallFact]
    public void Every_species_has_a_portrait_and_every_whistle_its_own_icon()
    {
        string icons = Path.Combine(TestEnvironment.ClientPath!, "resource", "TEXTURES", "interface", "icon");
        HashSet<int> articles = Pets.Items.Select(i => i.Photo).ToHashSet();
        Assert.Equal(20, Pets.ByKey.Count);
        foreach (PetSpecies species in Pets.ByKey.Values)
        {
            Assert.True(species.Photo == MonsterPortraits.Of(species.Model), $"{species.Name}: photo {species.Photo}, model {species.Model}");
            Assert.True(Directory.EnumerateFiles(icons, species.Photo + ".*").Any(), $"{species.Name}: no icon {species.Photo}");
            Assert.DoesNotContain(species.Photo, articles);
            PetItem whistle = Pets.ItemsByKey[species.Whistle];
            Assert.InRange(whistle.Photo, 190000, 199999);
            Assert.Equal(whistle.Photo, Context.Data.PhotoOf(species.Whistle));
        }
    }

    /// <summary>A Jackal tamed and put on the bar when its photo was the whistle's icon shows its portrait without any action.</summary>
    [ClientInstallFact]
    public async Task An_old_shortcut_shows_the_portrait_of_today()
    {
        using var client = await JoinAsync("petoldbar");
        (string pet, string stranger, int whistle) = OnServer(client, s =>
        {
            PetRecord jackal = s.GivePet("IDName_Pet0040")!;
            s.Character.Shortcuts.Clear();
            s.Character.Shortcuts[4] = new ShortcutEntry { Kind = ClientSession.PetShortcutKind, Name = jackal.Id + ":190841" };
            s.Character.Shortcuts[5] = new ShortcutEntry { Kind = ClientSession.PetShortcutKind, Name = "gone:190841" };
            s.SendShortcuts();
            var inBag = s.PetWhistles().Single();
            Assert.Equal(Context.Data.PhotoOf(inBag.Whistle.Name), inBag.Whistle.Photo);
            s.ManagePets("add", inBag.Slot.ToString(), [inBag.Whistle.Name]);
            s.SendShortcuts();
            return (jackal.Id + ":3300058", "gone:190841", inBag.Whistle.Photo);
        });
        Assert.NotEqual(3300058, whistle);
        List<string> Names() => client.World.Table("Shortcut")?.Rows.Select(r => Convert.ToString(r[2])!).ToList() ?? [];
        Assert.True(await client.PumpUntilAsync(() => Names().Contains(pet), Wait), string.Join(",", Names()));
        Assert.Contains(stranger, Names());
        Assert.True(await GetAsync(client, m => m.Text.StartsWith("scPetRoster ") && m.Text.Contains(",0,3300058,")));
    }

    // ---------------------------------------------------------------- taming

    [ClientInstallFact]
    public async Task A_red_fox_is_tamed_with_canine_food_and_called_with_its_whistle()
    {
        using GameClient client = await JoinAsync("pettamer");
        await GoAsync(client, AthensSuburb);
        (MonsterDefinition fox, float x, float z) = Fox();
        int catchSeconds = Pets.Rules.CatchSeconds;
        try
        {
            Pets.Rules.CatchSeconds = 2;
            OnServer(client, s =>
            {
                s.CaptureRoll = () => 0;
                s.GiveItem(CanineFood, 3);
                s.TeleportTo(x + 2, z);
                return 0;
            });
            await Pump(client, 600);
            int food = BagSlotOf(client, CanineFood);
            client.UseItem(ViewId.BagItems, food);
            Assert.True(await GetAsync(client, m => m.Text.StartsWith($"scUseTarget {ViewId.BagItems} {food}", StringComparison.Ordinal)), "no use cursor");
            client.Command($"UseTo {ViewId.BagItems} {food}", fox.Id);
            Assert.True(await GetAsync(client, m => m.Text.StartsWith("scPetCatch 2", StringComparison.Ordinal)), "no capture bar");
            Assert.True(await HearAsync(client, "Don't move when you arrest the monster"));
            Assert.True(await HearAsync(client, "You tamed a Red Fox"), "not tamed");
            Assert.True(await GetAsync(client, m => m.Text == "scPetCatchEnd"), "capture bar not closed");
        }
        finally
        {
            Pets.Rules.CatchSeconds = catchSeconds;
        }
        Assert.Equal(2, OnServer(client, s => s.Items.Values.Where(i => i.Name == CanineFood).Sum(i => i.Amount)));
        Assert.True(OnServer(client, s => World.Monster(fox, 0).Dead), "the tamed animal stayed in the wild");
        (int whistle, PetRecord? pet) = OnServer(client, s => s.PetWhistles().Select(w => (w.Slot, w.Whistle.Pet)).FirstOrDefault());
        Assert.NotNull(pet);
        Assert.Equal(RedFox, pet!.Kind);
        Assert.Equal("IDName_call0030", OnServer(client, s => s.Items[whistle].Name));
        Assert.InRange(pet.HpGrowth, Pets.Rules.HpGrowthMin, Pets.Rules.HpGrowthMax);

        client.UseItem(ViewId.BagItems, whistle);
        int petId = OnServer(client, s => s.PetObjectId);
        Assert.True(await GetAsync(client, m => m.Text == "scPetShow" && m.ObjectId == petId), "no pet bar");
        Assert.True(await client.PumpUntilAsync(() => client.World.Find(petId)?.Int("gorge") == Pets.Rules.StartGorge, Wait), "pet object");
        Assert.Equal(3320205, client.World.Find(petId)!.Int("Model"));
        client.UseItem(ViewId.BagItems, whistle);
        Assert.True(await GetAsync(client, m => m.Text == "scPetHide"), "not recalled");
        Assert.Null(OnServer(client, s => s.ActivePet));
    }

    /// <summary>A click attacks the fox and he walks up to it; the food used on that way holds him where he stands.</summary>
    [ClientInstallFact]
    public async Task A_capture_begun_while_walking_up_to_attack_is_not_broken_by_the_attack()
    {
        using GameClient client = await JoinAsync("petwalker");
        await GoAsync(client, AthensSuburb);
        (MonsterDefinition fox, float x, float z) = Fox();
        int catchSeconds = Pets.Rules.CatchSeconds;
        try
        {
            Pets.Rules.CatchSeconds = 3;
            (float X, float Z) from = OnServer(client, s =>
            {
                s.CaptureRoll = () => 0;
                s.GiveItem(CanineFood, 1);
                s.TeleportTo(x + 8, z);
                s.StartAutoAttack(fox);
                Assert.True(s.Mover!.SecondsLeft > 0f, "he did not set out");
                int slot = s.Items.First(i => i.Value.Name == CanineFood).Key;
                Assert.True(s.StartCapture(fox, Pets.ByTamable[fox.Id], slot, Pets.Item(CanineFood)!), "no capture");
                return s.Mover.Now();
            });
            Assert.True(await HearAsync(client, "You tamed a Red Fox"), "not tamed");
            Assert.Equal(from, OnServer(client, s => s.Mover!.Now()));
        }
        finally
        {
            Pets.Rules.CatchSeconds = catchSeconds;
        }
    }

    [ClientInstallFact]
    public async Task Moving_breaks_a_capture_and_a_failed_roll_uses_up_the_food()
    {
        using GameClient client = await JoinAsync("petmover");
        await GoAsync(client, AthensSuburb);
        (MonsterDefinition fox, float x, float z) = Fox();
        int catchSeconds = Pets.Rules.CatchSeconds;
        try
        {
            Pets.Rules.CatchSeconds = 30;
            OnServer(client, s =>
            {
                s.GiveItem(CanineFood, 2);
                s.TeleportTo(x + 2, z);
                return 0;
            });
            await Pump(client, 600);
            client.Command($"UseTo {ViewId.BagItems} {BagSlotOf(client, CanineFood)}", fox.Id);
            Assert.True(await GetAsync(client, m => m.Text.StartsWith("scPetCatch", StringComparison.Ordinal)), "no capture");
            OnServer(client, s => { s.TeleportTo(x + 8, z); return 0; });
            Assert.True(await HearAsync(client, "You moved: the capture failed"), "moving did not break it");
            Assert.False(OnServer(client, s => s.Capturing));

            Pets.Rules.CatchSeconds = 1;
            OnServer(client, s =>
            {
                s.CaptureRoll = () => 99;
                s.TeleportTo(x + 2, z);
                return 0;
            });
            await Pump(client, 600);
            client.Command($"UseTo {ViewId.BagItems} {BagSlotOf(client, CanineFood)}", fox.Id);
            Assert.True(await HearAsync(client, "breaks free"), "no failed roll");
        }
        finally
        {
            Pets.Rules.CatchSeconds = catchSeconds;
        }
        Assert.Equal(0, OnServer(client, s => s.Items.Values.Where(i => i.Name == CanineFood).Sum(i => i.Amount)));
        Assert.Empty(OnServer(client, s => s.PetWhistles().ToList()));
        // the wrong food: a pheasant wants bird food
        OnServer(client, s => s.GiveItem("IDName_feed0030", 1));
        client.Command($"UseTo {ViewId.BagItems} {BagSlotOf(client, "IDName_feed0030")}", fox.Id);
        Assert.True(await HearAsync(client, "does not care for that food"));
    }

    // ---------------------------------------------------------------- care and growth

    [ClientInstallFact]
    public async Task Growth_feeding_medicine_and_death_follow_the_IGG_rules()
    {
        using GameClient client = await JoinAsync("petkeeper");
        await GoAsync(client, AthensSuburb);
        OnServer(client, s =>
        {
            PetRecord pet = s.GivePet(RedFox)!;
            Assert.True(s.SummonPet(pet));
            int fealty = pet.Fealty;
            int hp = s.PetStats(pet).MaxHp;
            s.PetGainExperience(17);
            Assert.Equal(1, pet.Level);
            s.PetGainExperience(1);
            Assert.Equal(2, pet.Level);                       // 1 x 12 + 6 = 18 EXP
            Assert.Equal(fealty + 10, pet.Fealty);            // +10 loyalty a level
            Assert.Equal(hp + pet.HpGrowth, s.PetStats(pet).MaxHp);
            // satiation: full 120% attack, hungry 80%
            pet.Gorge = 60;
            int normal = s.PetStats(pet).Attack;
            pet.Gorge = 80;
            Assert.Equal(normal * 120 / 100, s.PetStats(pet).Attack);
            pet.Gorge = 10;
            Assert.Equal(normal * 80 / 100, s.PetStats(pet).Attack);
            // food: +1 a portion
            s.GiveItem(CanineFood, 5);
            Assert.Equal(5, s.FeedPet());
            Assert.Equal(15, pet.Gorge);
            // a first-aid kit: +10 health
            pet.Health = 50;
            s.GiveItem("IDName_Vet0010", 1);
            Assert.True(s.UseItem(s.Items.First(p => p.Value.Name == "IDName_Vet0010").Key));
            Assert.Equal(60, pet.Health);
            // 15 minutes out: -1 health, -15 satiation, +15 EXP
            pet.Gorge = 80;
            int exp = pet.Experience;
            s.PetMinutes(15);
            Assert.Equal(59, pet.Health);
            Assert.Equal(65, pet.Gorge);
            Assert.Equal(exp + 15, pet.Experience);
            // death: -12 loyalty, 5 minutes before it can be called again
            fealty = pet.Fealty;
            pet.Health = 1;
            s.PetMinutes(15);
            Assert.Null(s.ActivePet);
            Assert.Equal(fealty - 12, pet.Fealty);
            Assert.False(s.SummonPet(pet));
            pet.DeadUntil = GameClock.UtcNow.AddSeconds(-1).Ticks;
            Assert.True(s.SummonPet(pet));
            Assert.Equal(s.PetStats(pet).MaxHp, pet.Hp);
            return 0;
        });
        Assert.True(await HearAsync(client, "has died"));
        Assert.True(await HearAsync(client, "still recovering"));
    }

    /// <summary>Soldier96, 2026-12-26: "pet equipment gives no stats". It did, and nothing said so: each kind of piece reaches
    /// the pet's values and the window at once, the window is told the gear's part, and the article itself says what it gives.</summary>
    [ClientInstallFact]
    public async Task Pet_gear_counts_at_once_and_says_what_it_gives()
    {
        using GameClient client = await JoinAsync("petgear");
        await GoAsync(client, AthensSuburb);
        string[] info = OnServer(client, s =>
        {
            PetRecord fox = s.GivePet(RedFox)!;
            fox.Level = 100;
            s.SummonPet(fox);
            fox.Gorge = Pets.Rules.FullFrom;
            var bare = s.PetStats(fox);
            var expected = new Dictionary<string, int>();
            foreach (int slot in new[] { 0, 1, 2, 4 })
            {
                PetItem piece = Pets.Items.First(i => i.Kind == PetItemKind.Equipment && i.Slot == slot && i.Sold);
                foreach ((string stat, int add) in piece.Stats) expected[stat] = expected.GetValueOrDefault(stat) + add;
                s.GiveItem(piece.Key, 1);
                (int index, ItemStack stack) = s.Items.First(p => p.Value.Name == piece.Key);
                Assert.Equal(piece.GearText, ClientSession.ItemProperties(stack, index)["PetGear"]);
                Assert.True(s.EquipPet(index));
            }
            var worn = s.PetStats(fox);
            Assert.Equal(expected["MaxHp"], worn.MaxHp - bare.MaxHp);
            Assert.Equal(expected["Hit"], worn.Hit - bare.Hit);
            Assert.Equal(expected["Dodge"], worn.Dodge - bare.Dodge);
            Assert.True(worn.Attack > bare.Attack && worn.Defence > bare.Defence);
            Assert.Equal(bare, s.PetStats(fox, gear: false));
            // the nameplate's HP goes with it
            fox.Hp = worn.MaxHp;
            Assert.True(s.UnequipPet(2));
            Assert.Equal(bare.MaxHp, fox.Hp);
            return new[] { "0", (worn.Attack - bare.Attack).ToString(), (worn.Defence - bare.Defence).ToString(), expected["Hit"].ToString(), expected["Dodge"].ToString() };
        });
        Assert.True(await GetAsync(client, m => m.Text.StartsWith("scPetInfo ") && m.Text.Split('\b') is { Length: 43 } f
            && f[37..42].SequenceEqual(info) && f[42].Split('|').Length == 3 && f[42].Contains("0=0:")), "the window is not told the gear's part");
    }

    [ClientInstallFact]
    public async Task Skill_books_gear_and_the_pet_bar_slots()
    {
        using GameClient client = await JoinAsync("petteacher");
        await GoAsync(client, AthensSuburb);
        PetRecord pet = OnServer(client, s =>
        {
            PetRecord fox = s.GivePet(RedFox)!;
            s.SummonPet(fox);
            s.GiveItem("Pet_SB0010", 1);
            s.GiveItem("Pet_SB0031", 1);
            s.GiveItem("PetArm0302", 1);
            Assert.True(s.UseItem(s.Items.First(p => p.Value.Name == "Pet_SB0010").Key));
            Assert.Equal("1*Pet_A", fox.Skills["1*Pet_A"]);
            s.UseItem(s.Items.First(p => p.Value.Name == "Pet_SB0031").Key);   // yelling L2 needs L1
            Assert.False(fox.Skills.ContainsKey("2*Hanhua"));
            fox.Level = 5;
            s.UseItem(s.Items.First(p => p.Value.Name == "PetArm0302").Key);  // Cotton Collar: level 10
            Assert.Empty(fox.Equipment);
            fox.Level = 10;
            s.UseItem(s.Items.First(p => p.Value.Name == "PetArm0302").Key);
            Assert.Equal("PetArm0302", fox.Equipment[ClientSession.PetEquipCollar].Name);
            return fox;
        });
        Assert.True(await HearAsync(client, "must learn level 1 first"));
        Assert.True(await HearAsync(client, "not fit for the pet equipment"));
        client.Command("csAddAutoSkill 1*Pet_A 0");
        Assert.True(await GetAsync(client, m => m.Text == "scSkillUpdate 1*Pet_A,,,"), "slot not set");
        // the slot releases Frenzy on the next second
        Assert.True(await client.PumpUntilAsync(() => OnServer(client, s => pet.StateUntil.ContainsKey("1*Pet_A")), Wait), "auto release");
        Assert.True(await HearAsync(client, "is enraged"));
        client.Command("PetSkill 1*Pet_A");
        Assert.True(await HearAsync(client, "cooling down"));
        client.Command("PetUnequip 0");
        Assert.True(await client.PumpUntilAsync(() => OnServer(client, s => pet.Equipment.Count == 0 && s.Items.Values.Any(i => i.Name == "PetArm0302")), Wait));
    }

    // ---------------------------------------------------------------- the pet in the world

    [ClientInstallFact]
    public async Task A_pet_goes_round_a_wall_to_its_owner()
    {
        using GameClient owner = await JoinAsync("petwalker");
        await GoAsync(owner, AthensSuburb);
        // two open places with something in between and a way round it of at most 30 m
        (float X, float Z, float ToX, float ToZ) spot = OnServer(owner, s =>
        {
            var grid = s.MovementGrid!;
            (float px, float pz) = s.Mover!.Now();
            (int cx, int cz) = grid.Cell(px, pz);
            for (int r = 0; r < 120; r++)
                for (int k = 0; k < 8 * r; k++)
                {
                    double angle = 2 * Math.PI * k / (8 * r);
                    (float x, float z) = grid.Center(cx + (int)(r * Math.Cos(angle)), cz + (int)(r * Math.Sin(angle)));
                    if (!grid.IsWalkable(x, z) || !grid.IsWalkable(x + 1.5f, z)) continue;
                    foreach ((float dx, float dz) in new[] { (12f, 0f), (-12f, 0f), (0f, 12f), (0f, -12f) })
                    {
                        (float tx, float tz) = (x + dx, z + dz);
                        if (!grid.IsWalkable(tx, tz) || grid.LineOfSight(x, z, tx, tz) || grid.LineOfSight(x + 1.5f, z, tx, tz)) continue;
                        if (grid.FindPath(x, z, tx, tz, maxExpanded: 1024) is not { Count: > 1 } path) continue;
                        float way = 0f;
                        (float ax, float az) = (x, z);
                        foreach ((float bx, float bz) in path) { way += MathF.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az)); (ax, az) = (bx, bz); }
                        if (way < 30f) return (x, z, tx, tz);
                    }
                }
            return default;
        });
        Assert.NotEqual(default, spot);
        OnServer(owner, s => { s.TeleportTo(spot.X, spot.Z); s.SummonPet(s.GivePet(RedFox)!); return 0; });
        OnServer(owner, s => { s.TeleportTo(spot.ToX, spot.ToZ); return 0; });
        (float X, float Z) last = OnServer(owner, s => s.PetPosition);
        int legs = 0;
        Assert.True(await owner.PumpUntilAsync(() => OnServer(owner, s =>
        {
            (float X, float Z) now = s.PetPosition;
            if (now != last)
            {
                Assert.True(s.MovementGrid!.LineOfSight(last.X, last.Z, now.X, now.Z), $"the pet went through a wall from {last} to {now}");
                last = now;
                legs++;
            }
            return (now.X - spot.ToX) * (now.X - spot.ToX) + (now.Z - spot.ToZ) * (now.Z - spot.ToZ) < 9f;
        }), TimeSpan.FromSeconds(25)), $"the pet did not come round to its owner ({legs} legs, stands at {last})");
        Assert.True(legs > 1);
    }

    /// <summary>Along the rocks beside London's gate the way has a corner every few steps: the pet took a second for each and fell behind.</summary>
    [ClientInstallFact]
    public async Task A_pet_does_not_dawdle_beside_a_rock()
    {
        using GameClient owner = await JoinAsync("petrock");
        await GoAsync(owner, 1007999);
        OnServer(owner, s => { s.TeleportTo(96.5f, 89f); s.SummonPet(s.GivePet(RedFox)!); return 0; });
        OnServer(owner, s => { s.TeleportTo(112.1f, 88.2f); return 0; });
        (float X, float Z) last = OnServer(owner, s => s.PetPosition);
        int legs = 0;
        Assert.True(await owner.PumpUntilAsync(() => OnServer(owner, s =>
        {
            (float X, float Z) now = s.PetPosition;
            if (now != last) { last = now; legs++; }
            return (now.X - 112.1f) * (now.X - 112.1f) + (now.Z - 88.2f) * (now.Z - 88.2f) < 9f;
        }), TimeSpan.FromSeconds(20)), $"the pet stands at {last} after {legs} legs");
        Assert.True(legs <= 5, $"{legs} seconds for 16 m");
    }

    /// <summary>Without a chosen target the order takes the nearest enemy, never a soldier: that ended in prison for the owner.</summary>
    [ClientInstallFact]
    public async Task An_attack_order_without_a_target_spares_the_guards()
    {
        using GameClient owner = await JoinAsync("petguard");
        MonsterDefinition guard = _fixture.Server!.Context.Data.Monsters.Values.First(m => m.Guard && m.Scene == 1007001);
        await GoAsync(owner, guard.Scene);
        OnServer(owner, s =>
        {
            s.TeleportTo(guard.X + 1f, guard.Z);
            PetRecord pet = s.GivePet(RedFox)!;
            s.SummonPet(pet);
            s.OrderPetAttack(pet);
            Assert.Null(s.PetTarget);
            return 0;
        });
        // to an honest name a guard is no enemy at all (ClientSession.SkillTarget, Soldier96 2026-12-26)
        Assert.True(await HearAsync(owner, "There is no enemy within reach"), "the order was not refused");
    }

    [ClientInstallFact]
    public async Task A_healthy_pet_keeps_up_with_an_owner_at_eight_metres_a_second()
    {
        using GameClient owner = await JoinAsync("petrunner");
        await GoAsync(owner, AthensSuburb);
        // a straight open run of 72 m
        (float X, float Z, float ToX, float ToZ) run = OnServer(owner, s =>
        {
            var grid = s.MovementGrid!;
            for (int cz = 0; cz < grid.Height; cz += 4)
                for (int cx = 0; cx < grid.Width; cx += 4)
                {
                    (float x, float z) = grid.Center(cx, cz);
                    if (!grid.IsWalkable(x, z)) continue;
                    foreach ((float dx, float dz) in new[] { (72f, 0f), (0f, 72f) })
                        if (grid.IsWalkable(x + dx, z + dz) && grid.LineOfSight(x, z, x + dx, z + dz)) return (x, z, x + dx, z + dz);
                }
            return default;
        });
        Assert.NotEqual(default, run);
        var world = _fixture.Server!.Settings.World;
        float usual = world.RunSpeed;
        world.RunSpeed = 8f;
        try
        {
            OnServer(owner, s => { s.TeleportTo(run.X, run.Z); s.SummonPet(s.GivePet(RedFox)!); s.MoveTo(run.ToX, run.ToZ); return 0; });
            Assert.True(OnServer(owner, s => s.Mover!.Speed) > 7.9f, "the owner does not run at 8 m/s");
            float farthest = 0f;
            bool there = await owner.PumpUntilAsync(() => OnServer(owner, s =>
            {
                (float x, float z) = s.Mover!.Now();
                float gap = MathF.Sqrt((x - s.PetPosition.X) * (x - s.PetPosition.X) + (z - s.PetPosition.Z) * (z - s.PetPosition.Z));
                farthest = Math.Max(farthest, gap);
                return s.Mover.SecondsLeft <= 0f;
            }), TimeSpan.FromSeconds(20));
            _output.WriteLine($"farthest {farthest:F1} m");
            Assert.True(there, "the owner did not arrive");
            Assert.True(farthest < 15f, $"the pet fell {farthest:F1} m behind");
            Assert.True(await owner.PumpUntilAsync(() => OnServer(owner, s => MathF.Abs(run.ToX - s.PetPosition.X) + MathF.Abs(run.ToZ - s.PetPosition.Z) < 4f), TimeSpan.FromSeconds(5)), "the pet did not come to its owner");
        }
        finally
        {
            world.RunSpeed = usual;
        }
    }

    /// <summary>A pack animal walks behind on the left (client, World/PackTrail): the pet keeps to the right of the way.</summary>
    [ClientInstallFact]
    public async Task With_a_pack_animal_out_the_pet_runs_on_the_right()
    {
        using GameClient owner = await JoinAsync("petandpack");
        await GoAsync(owner, AthensSuburb);
        (float X, float Z, float ToX) run = OnServer(owner, s =>
        {
            var grid = s.MovementGrid!;
            for (int cz = 4; cz < grid.Height - 4; cz += 4)
                for (int cx = 0; cx < grid.Width; cx += 4)
                {
                    (float x, float z) = grid.Center(cx, cz);
                    if (new[] { -2f, 0f, 2f }.All(side => grid.IsWalkable(x, z + side) && grid.IsWalkable(x + 40f, z + side) && grid.LineOfSight(x, z + side, x + 40f, z + side))) return (x, z, x + 40f);
                }
            return default;
        });
        Assert.NotEqual(default, run);
        OnServer(owner, s =>
        {
            s.Character.PackTrain = new PackTrain { Owned = ["donkey"], Active = "donkey" };
            s.TeleportTo(run.X, run.Z);
            s.SummonPet(s.GivePet(RedFox)!);
            s.MoveTo(run.ToX, run.Z);
            return 0;
        });
        List<float> sides = [];
        Assert.True(await owner.PumpUntilAsync(() => OnServer(owner, s =>
        {
            // heading +x, the right hand is -z
            if (s.Mover!.SecondsLeft > 0f && s.Mover.Now().X > run.X + 12f) sides.Add(run.Z - s.PetPosition.Z);
            return s.Mover.SecondsLeft <= 0f;
        }), TimeSpan.FromSeconds(30)), "the owner did not arrive");
        Assert.NotEmpty(sides);
        Assert.All(sides, side => Assert.InRange(side, 0.8f, 1.6f));
    }

    [ClientInstallFact]
    public async Task The_pet_fights_beside_its_owner_and_others_see_it()
    {
        using GameClient owner = await JoinAsync("petfighter");
        using GameClient other = await JoinAsync("petwatcher");
        await GoAsync(owner, AthensSuburb);
        await GoAsync(other, AthensSuburb);
        // a wild (not tamable) monster of the suburb
        (MonsterDefinition prey, float x, float z) = OnServer(owner, s =>
        {
            MonsterDefinition m = Context.Data.Monsters.Values.Where(d => d.Scene == AthensSuburb && !Pets.ByTamable.ContainsKey(d.Id) && !World.Monster(d, 0).Dead)
                .OrderBy(d => d.Level).First();
            MonsterState state = World.Monster(m, 0);
            return (m, state.X, state.Z);
        });
        OnServer(owner, s =>
        {
            PetRecord fox = s.GivePet(RedFox)!;
            s.TeleportTo(x + 3, z);
            s.SummonPet(fox);
            return 0;
        });
        OnServer(other, s => { s.TeleportTo(x + 5, z + 2); return 0; });
        int petId = OnServer(owner, s => s.PetObjectId);
        Assert.True(await other.PumpUntilAsync(() => other.World.Find(petId) != null, Wait), "the other player does not see the pet");
        // with its portrait: a pet whose model has no icon of its own (Jackal, tigers) had an empty target frame for others
        Assert.True(await other.PumpUntilAsync(() => other.World.Find(petId)!.Int("Photo") == Pets.ByKey[RedFox].Photo, Wait), "no portrait for the other player");
        Assert.True(OnServer(owner, s => s.SendPetAt(prey)));
        Assert.True(await owner.PumpUntilAsync(() => OnServer(owner, s => World.Monster(prey, 0) is { } st && (st.Dead || st.Hp < prey.Hp)), TimeSpan.FromSeconds(20)), "the pet did not hurt the monster");
        // battle EXP: (monster EXP + 1000) / 250 - level a second, 0-5 [IGG 2008]
        Assert.True(OnServer(owner, s => s.ActivePet!.Experience > 0 || s.ActivePet.Level > 1), "no battle EXP");
        // the monster turns on the pet that struck it
        Assert.True(OnServer(owner, s => World.Monster(prey, 0) is { } st && (st.Dead || st.TargetsPet)), "the monster ignores the pet");
        OnServer(owner, s => { s.DismissPet(); return 0; });
        Assert.True(await other.PumpUntilAsync(() => other.World.Find(petId) == null, Wait), "the pet stayed for the other player");
    }

    [ClientInstallFact]
    public async Task Roster_moves_one_whistle_without_losing_its_pet_and_checks_the_selected_id()
    {
        using var client = await JoinAsync("petroster");
        OnServer(client, s =>
        {
            var a = s.GivePet(RedFox)!;
            var b = s.GivePet(RedFox)!;
            var first = s.PetWhistles().First();
            s.ManagePets("add", first.Slot.ToString(), [first.Whistle.Name]);
            Assert.Single(s.PetWhistles());
            Assert.Same(first.Whistle, Assert.Single(s.Character.PetRoster));
            Assert.False(a.Revealed);
            s.ManagePets("call", a.Id, []);
            Assert.Same(a, s.ActivePet);
            Assert.True(a.Revealed);
            s.ManagePets("take", a.Id, []);
            Assert.Single(s.Character.PetRoster);
            s.ManagePets("order", b.Id, ["Pet_Dismiss"]);
            Assert.Same(a, s.ActivePet);
            s.ManagePets("recover", a.Id, ["65", "45", "33"]);
            s.ManagePets("call", a.Id, []);
            s.ManagePets("rename", a.Id, ["First", "Fox"]);
            s.ManagePets("take", a.Id, []);
            Assert.Empty(s.Character.PetRoster);
            Assert.Equal(2, s.PetWhistles().Count());
            Assert.Equal("First Fox", a.Name);
            Assert.Equal(65, a.AutoFeedBelow);
            var pair = s.PetWhistles().Single(w => w.Whistle.Pet == a);
            Assert.Same(first.Whistle, pair.Whistle);
            a.Bag[1] = new ItemStack { Name = CanineFood, Amount = 2 };
            Assert.False(s.ThrowAway(pair.Slot));
            Assert.Same(a, s.Items[pair.Slot].Pet);
            return 0;
        });
        Assert.True(await GetAsync(client, m => m.Text.StartsWith("scPetRoster 10")));
    }

    [ClientInstallFact]
    public async Task Roster_sea_pets_use_one_whistle_follow_and_level_only_at_sea()
    {
        using var client = await JoinAsync("petsea");
        OnServer(client, s =>
        {
            Assert.True(s.GiveItem("Seawhistle002", 2));
            int slot = s.Items.First(i => i.Value.Name == "Seawhistle002").Key;
            s.ManagePets("add", slot.ToString(), []);
            Assert.Equal(1, s.Items[slot].Amount);
            var pet = Assert.Single(s.Character.PetRoster).Pet!;
            Assert.True(s.SpeciesOf(pet)!.Sea);
            Assert.False(s.SummonPet(pet));
            s.ForceLand = false;
            s.EnterScene(1000001);
            Assert.True(s.SummonPet(pet));
            s.CommandPet("Pet_Attack");
            Assert.Null(s.PetTarget);
            s.PetMinutes(18);
            Assert.Equal(2, pet.Level);
            Assert.True(pet.Gorge < Pets.Rules.StartGorge);
            s.EnterScene(AthensSuburb);
            Assert.Null(s.ActivePet);
            return 0;
        });
    }

    [ClientInstallFact]
    public async Task A_whistle_keeps_its_pet_through_the_warehouse_and_never_stacks()
    {
        using GameClient client = await JoinAsync("petstorer");
        OnServer(client, s =>
        {
            PetRecord a = s.GivePet(RedFox)!;
            PetRecord b = s.GivePet(RedFox)!;
            Assert.NotEqual(a.Id, b.Id);
            Assert.Equal(2, s.PetWhistles().Count());
            ItemStack whistle = s.Items.First(p => p.Value.Pet == a).Value;
            ItemStack copy = whistle.Clone();
            Assert.NotSame(a, copy.Pet);
            Assert.Equal(a.Id, copy.Pet!.Id);
            Assert.True(s.WarehouseStore(copy));
            Assert.True(s.WarehouseStore(s.Items.First(p => p.Value.Pet == b).Value.Clone()));
            Assert.Equal(2, s.Character.Warehouse.Values.Count(i => i.Name == "IDName_call0030"));
            return 0;
        });
    }
}
