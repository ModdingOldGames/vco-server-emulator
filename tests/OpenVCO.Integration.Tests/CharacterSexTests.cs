using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The sex of a player character comes from its look (CharacterSex, docs/models.md section 8): an even Face is a female head,
/// without a Face an even BodyType a female garment. Rig (role), base body, equipment models (WearModel / WearModelF),
/// event gifts by sex, creation, bots and older saved characters follow it.
/// </summary>
[Collection("server")]
public sealed class CharacterSexTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string OfficerUniform = "IDName00000675"; // WearModel 3401031, WearModelF 3401032 (item model audit)
    private readonly ServerFixture _fixture;

    public CharacterSexTests(ServerFixture fixture) => _fixture = fixture;

    private CreationData Creation => _fixture.Server!.Context.Data.Creation;

    [Fact]
    public void Sex_comes_from_the_face_and_without_one_from_the_garment()
    {
        Assert.True(CharacterSex.IsFemale(3101002, 3401001));   // female head on a male body: female (the old Body / 1000 rule said male)
        Assert.True(CharacterSex.IsFemale(3102004, 3402001));
        Assert.False(CharacterSex.IsFemale(3102001, 3402002));  // male head, female dress: male (the old rule said female)
        Assert.False(CharacterSex.IsFemale(3101001, 3401001));
        Assert.True(CharacterSex.IsFemale(0, 3402034));         // no face: the garment decides
        Assert.False(CharacterSex.IsFemale(0, 3402033));
        Assert.False(CharacterSex.IsFemale(0, 0));
        Assert.Equal(3001002, CharacterSex.RoleFor(true));
        Assert.Equal(3001001, CharacterSex.RoleFor(false));
    }

    [ClientInstallFact]
    public void Worn_garments_use_the_model_of_the_heads_sex()
    {
        Assert.Equal(3401031, ItemCatalog.Number(OfficerUniform, "WearModel"));
        Assert.Equal(3401032, ItemCatalog.Number(OfficerUniform, "WearModelF"));
        Assert.Equal(3401032, WornLook.Of(Wearing(3001002, 3101002, 3401002)).Body);
        Assert.Equal(3401031, WornLook.Of(Wearing(3001001, 3102001, 3402001)).Body);   // 3402 skin group, male: the cut does not follow the skin group
        Assert.Equal(3401032, WornLook.Of(Wearing(3001002, 3102002, 3402002)).Body);
        Assert.Equal(3401031, WornLook.Of(Wearing(3001001, 3101001, 3401001)).Body);
    }

    [Client070InstallFact]
    public void Both_rigs_distinguish_the_shop_cutlass_from_the_starter()
    {
        // The Cutlass is 短剑 ("short sword") in Chinese VC; the 0.70 weapon inis label two models so: 4000039, the broad
        // short sword its icon 210001 draws, and 4000041, the curved blade of the Espandon Sword (item-model audit). 4000040
        // (a thin rapier with a knuckle bow, "分模型") made the cutlasses look like rapiers (Soldier96, ART-02). The quest
        // starter, Novice Cutlass (Old), wears tier 1 of the quest sword row, 4003032.
        foreach (int face in new[] { 3101001, 3101002 })
        {
            var character = new CharacterRecord { Face = face, Body = face + 300000 };
            Equip(character, "ZZB005085");
            Assert.Equal(4003032, WornLook.Of(character).RightHand);
            foreach (string key in new[] { "IDName00000342", "IDName00000347", "IDName00000344", "IDName00000345", "IDName00000346" })
            {
                Equip(character, key);
                Assert.Equal(4000039, WornLook.Of(character).RightHand);
            }
        }
    }

    [Client070InstallFact]
    public void European_casual_dress_changes_the_visible_body_until_removed()
    {
        foreach (var (item, face, expected) in new[] { ("IDName00000643", 3101001, 3403085), ("IDName00000644", 3101002, 3403086) })
        {
            var character = new CharacterRecord { Face = face, Body = face + 300000 };
            Equip(character, item);
            Assert.Equal(expected, WornLook.Of(character).Body);
            character.Bags![ViewId.Equipped].Clear();
            Assert.Equal(character.Body, WornLook.Of(character).Body);
        }
    }

    [ClientInstallFact]
    public void Creation_roles_faces_and_bodies_agree_on_sex()
    {
        Assert.Equal(4, Creation.Roles.Count);
        foreach (CreationChoice role in Creation.Roles)
        {
            Assert.Equal(CharacterSex.RoleFor(role.Sex == 1), role.Id);
            CreationChoice face = Creation.FaceFor(role), body = Creation.BodyFor(role);
            Assert.Equal(role.Sex == 1, CharacterSex.IsFemale(face.Id, body.Id));
            Assert.Equal(role.Sex == 1, CharacterSex.IsFemale(0, body.Id));
            Assert.All(Creation.Faces.Where(f => f.Matches(role)), f => Assert.Equal(role.Sex == 1, f.Id % 2 == 0));
            Assert.All(Creation.Bodies.Where(b => b.Matches(role)), b => Assert.Equal(role.Sex == 1, b.Id % 2 == 0));
        }
        // both skin groups and both sexes are offered (bots pick among the same roles)
        Assert.Equal(2, Creation.Roles.Where(r => r.Sex == 1).Select(r => r.Group).Distinct().Count());
        Assert.Equal(2, Creation.Roles.Where(r => r.Sex == 0).Select(r => r.Group).Distinct().Count());
    }

    [ClientInstallFact]
    public void Older_characters_get_the_rig_and_body_of_their_heads_sex()
    {
        // made by the old tables (role 3001002 = "second archetype"): woman rig, male head, male garment
        var legacy = new CharacterRecord { Role = 3001002, Face = 3102001, Body = 3402001 };
        Assert.True(CharacterSex.Repair(legacy, Creation));
        Assert.Equal((3001001, 3102001, 3402001), (legacy.Role, legacy.Face, legacy.Body));

        var female = new CharacterRecord { Role = 3001001, Face = 3101004, Body = 3401001 };
        Assert.True(CharacterSex.Repair(female, Creation));
        Assert.Equal((3001002, 3101004, 3401002), (female.Role, female.Face, female.Body));

        var femaleSkin2 = new CharacterRecord { Role = 3001001, Face = 3102002, Body = 3402003 };
        Assert.True(CharacterSex.Repair(femaleSkin2, Creation));
        Assert.Equal((3001002, 3402002), (femaleSkin2.Role, femaleSkin2.Body));

        var fine = new CharacterRecord { Role = 3001001, Face = 3101001, Body = 3401003 };
        Assert.False(CharacterSex.Repair(fine, Creation));
        Assert.Equal(3401003, fine.Body);
    }

    [ClientInstallFact]
    public async Task A_female_character_is_created_with_the_woman_rig_and_wears_female_garments()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itsexfemale", Password = "secret" });
        await client.ConnectAsync();
        await client.LoginAsync();
        await client.RequestCreateInfoAsync();
        int role = Creation.Roles.FindIndex(r => r.Sex == 1 && r.Group == 1);
        int face = Creation.Faces.FindIndex(f => f.Id == 3102004);
        CharacterListMessage list = await client.CreateCharacterAsync(new CharacterCreation { Name = "Itsexfemale", RoleIndex = role, FaceIndex = face, CityIndex = 0 });
        CharacterSlotInfo slot = list.Slots.First(s => s?.Name == "Itsexfemale")!;
        Assert.Equal((3001002, 3102004, 3402002), (slot.Role, slot.Face, slot.Body));

        await client.EnterWorldAsync(0);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        ClientSession session;
        lock (_fixture.Server.Context.World.Sync)
            session = _fixture.Server.Context.World.Sessions.Last(s => s.InWorld && s.Name == "Itsexfemale");
        Assert.True(session.IsFemale);
        Assert.Equal(3001002, session.Properties.Int("Model"));
        lock (_fixture.Server.Context.World.Sync)
        {
            session.MoveGear(ViewId.Equipped, 2); // off with the starter clothes
            Equip(session.Character, OfficerUniform);
            session.RefreshAppearance();
        }
        Assert.Equal(3401032, session.Properties.Int("BodyType"));
    }

    [ClientInstallFact]
    public async Task Provisioned_bots_are_men_and_women_with_matching_rig_head_and_body()
    {
        var sexes = new HashSet<bool>();
        foreach (string account in new[] { "ovbotsexa", "ovbotsexb", "ovbotsexc", "ovbotsexd" })
        {
            using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
            await client.ConnectAsync();
            CharacterListMessage list = await client.LoginAsync();
            CharacterSlotInfo slot = list.Slots.First(s => s != null)!;
            bool female = CharacterSex.IsFemale(slot.Face, slot.Body);
            Assert.Equal(CharacterSex.RoleFor(female), slot.Role);
            Assert.Equal(female, CharacterSex.IsFemale(0, slot.Body));
            sexes.Add(female);
        }
        Assert.Equal(2, sexes.Count);
    }

    private static CharacterRecord Wearing(int role, int face, int body)
    {
        var record = new CharacterRecord { Role = role, Face = face, Body = body };
        Equip(record, OfficerUniform);
        return record;
    }

    private static void Equip(CharacterRecord record, string item)
    {
        record.Bags ??= [];
        if (!record.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)) record.Bags[ViewId.Equipped] = worn = [];
        worn[1] = new ItemStack { Name = item };
    }
}
