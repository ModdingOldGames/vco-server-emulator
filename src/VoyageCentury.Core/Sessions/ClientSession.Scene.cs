using System.Numerics;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    private static readonly string[] PublicProperties =
    [
        "Name", "Model", "ActionSet", "Dead", "CollideRadius", "Face", "Photo", "BodyType", "Hair", "HairColor",
        "TexColor", "Hat", "CapColor", "LeftHand", "RightHand", "ArmToxicLevel", CharacterModels.Property, "HP", "MaxHP", "Level", "Title", "RatioHP", "RatioSP",
        "OffHandBlow", "OffHandActionSet", WeaponsAwayProperty, "SelectState", "StallInfo", "TeamNum", "ConsName", "ConsFlag", "Notoriety", "Credit", "PKEnable", "LandProtect", "SeaProtect",
        // profession (route 1-5) and vocation level: shown when the mouse is over a player or playerbot (Soldier96 rc8 BOTS-01)
        "WorkType", "WorkLevel",
        SmokingProperty,
    ];

    private static readonly string[] PrivateShipProperties = ["Money", "Load", "LoadMax", "VisualRange"];

    /// <summary>
    /// SelectState of an object decides the client's hover cursor and click (MouseShape.ini sections, wn_3dwnd [RE]): values
    /// outside 1..32 make the object unpickable. 1 = hostile (attack cursor by the player's weapon ActionSet), 23 = talk (NPC
    /// cursor), 21 = stall. The NPC dialogue portrait is interface/icon/&lt;Photo&gt;.tga (the NPC's model id).
    /// </summary>
    public const int HostileSelectState = 1;
    public const int NpcSelectState = 23;

    /// <summary>
    /// SelectState of an attackable ship at sea: MouseShape.ini [3] (";炮台", the gun / battery section) maps every ActionSet to
    /// MOUSE.INI state 2, the red pa1 cannon crosshair, the cursor the 0.70 client itself uses for a sea attack (its left-Ctrl
    /// force-attack shape at sea, wn_3dwnd RE, live 2026-12-06). With the land value 1 the cursor over an enemy ship followed
    /// the captain's land weapon (fist, sword, axe ...: Soldier96 rc10 "the attacking for sea battle is still the land one").
    /// The 0.70 server's value for its ships is not recorded [RE: client tables; tester memory].
    /// </summary>
    public const int SeaHostileSelectState = 3;

    /// <summary>Ship rigging properties: the beta builds a ship's cannons and sails only from a 0x0d that carries all of
    /// them [RE], so they are re-sent as one set once the ship is placed and visible.</summary>
    private static readonly string[] RiggingProperties =
    [
        "S/ModelCannonL", "S/ModelCannonR", "S/NumCannonL", "S/NumCannonR", "S/SailTex", "S/Flag", "RatioSailHP", "S/RandSeed",
        "S/MastFront", "S/MastMiddle", "S/MastBack", "S/Level", "S/Company",
    ];

    private WorldSettings WorldSettings => Context.Settings.World;

    private Vector3 StartPosition => new(WorldSettings.StartX, WorldSettings.StartY, WorldSettings.StartZ);

    public void BeginWorld(CharacterRecord character, bool persistent)
    {
        Character = character;
        Persistent = persistent;
        // a rig or base body of the other sex than the head (older creation tables): corrected here, saved with the account
        if (CharacterSex.Repair(character, Context.Data.Creation))
            Log.Info(Tag, $"Appearance of '{character.Name}' made consistent: role {character.Role}, face {character.Face}, body {character.Body}");
        foreach (ShortcutEntry shortcut in character.Shortcuts.Values.Where(entry => entry.Kind == 1 && entry.Name.StartsWith("NEW_", StringComparison.Ordinal)))
            shortcut.Kind = ViewId.BagItems;
        DropPassiveShortcuts();
        EnsureHotbars();
        if (character.Money < 0) character.Money = WorldSettings.StartMoney;
        if (character.Skills.Count == 0)
        {
            for (int i = 0; i < Context.Data.Creation.Skills.Count; i++)
            {
                if (Context.Data.Rules.Skills.InitialSkills.Contains(Context.Data.Creation.Skills[i]))
                    character.Skills.Add(new SkillEntry { Id = i, Level = 1 });
            }
        }
        SettleBagSpace();
        EnsureInventory();
        MigrateSkills();
        // records from before the vocation system count their vocation experience from their skills (once)
        EnsureVocation();
        SettleBagSpace();
        // per-nation amity: starting amity, and the old single amity moved to the home nation (once; docs/titles-reputation.md)
        if (Nations.EnsureStart(character, Context.Data.Rules.Nobility))
            Log.Info(Tag, $"Amity of '{character.Name}' set up per nation: {string.Join(", ", character.NationAmity.Select(pair => $"{pair.Key} {pair.Value}"))}");
        if (Nations.EnsureTitles(character, Context.Data.Rules.Nobility))
            Log.Info(Tag, $"Noble titles of '{character.Name}' (rank {character.Rank}) completed: {string.Join(", ", character.Titles)}");

        Fallen = false;
        _reviveDeadline = 0;
        Hp = MaxHp = 100;
        Sp = MaxSp = 100;
        Properties = new PropertyBag
        {
            ["Name"] = character.Name,
            ["Model"] = character.Role,
            ["LandModel"] = character.Role,
            ["ActionSet"] = 0,
            ["CollideRadius"] = 0.5f,
            ["IsRun"] = 1,
            ["Face"] = character.Face,
            // Portrait: interface/icon/<Photo>.tga [RE: HUD self frame, team frames, Team table]; the face ids have their icon.
            ["Photo"] = character.Face,
            ["BodyType"] = character.Body,
            ["Hair"] = character.Hair,
            ["HairColor"] = character.HairColor,
            ["TexColor"] = 0,
            ["Hat"] = 0,
            ["CapColor"] = 0,
            ["LeftHand"] = 0,
            ["RightHand"] = 0,
            ["ArmToxicLevel"] = 0,
            ["WeaponEffect"] = 0,
            ["Money"] = character.Money,
            ["Load"] = 0f,
            ["LoadMax"] = 100f,
            ["VisualRange"] = 100f,
            ["HP"] = Hp,
            ["MaxHP"] = MaxHp,
            ["SP"] = 100,
            ["MaxSP"] = 100,
            ["Level"] = 1,
            ["Dead"] = 0,
            ["AT"] = 15,
            ["DF"] = 8,
            ["HitRatio"] = 80,
            ["DodgeRatio"] = 10,
            ["Rank"] = character.Rank,
            ["CountryName"] = Nations.NationOf(character, Context.Data.Rules.Nobility),
            ["TeamNum"] = 0,
            ["EnableExchange"] = 1,
            ["SelectState"] = 0,
            ["ShortcutPage"] = character.ShortcutPage,
            ["WorkType"] = character.WorkRoute,
            ["StallBuyMax"] = 4,
            ["StallSellMax"] = 4,
            ["RatioHP"] = 100,
            ["RatioSP"] = 100,
            ["NumSailor"] = character.Sailors,
            ["NumSailorBad"] = character.SailorsWounded,
            ["SupplySum"] = 100,
            ["SupplyDay"] = 10,
            ["SupplyCost"] = 1,
            ["Credit"] = character.Reputation,
            ["Notoriety"] = 0,
            ["PosX"] = WorldSettings.StartX,
            ["PosY"] = WorldSettings.StartY,
            ["PosZ"] = WorldSettings.StartZ,
            ["Orient"] = 0f,
        };
        if (character.Title.Length > 0) Properties["Title"] = character.Title;
        // Guild properties exist from the start, empty for a captain without a guild: the 0.70 Command window reads the own
        // ConsName as a string when it draws the At Sea row (UILogic_Main, the PortBrowser icon check) and took a garbage
        // pointer when the property was missing - the client crashed opening the window at sea (live 0.70, AUDIT 102/107).
        foreach ((string name, object empty) in new (string, object)[] { ("ConsName", ""), ("ConsFlag", 0), ("ConsDuty", 0), ("ConsDept", "") })
        {
            if (PropertyTable.Has(name)) Properties[name] = empty;
        }
        // character pack of the OpenVCO client (appended to properties.json; clients without the pack ignore it)
        if (PropertyTable.Has(CharacterModels.Property)) Properties[CharacterModels.Property] = character.CharModel ?? "";
        RefreshAppearance();

        LoadBuffs();
        ComputeStats();
        Hp = MaxHp;
        Sp = MaxSp;
        Properties["HP"] = Hp;
        Properties["SP"] = Sp;
        Properties["RatioSP"] = 100;
        if (PropertyTable.Has("FightSkill")) Properties["FightSkill"] = FightingSkill();
        if (PropertyTable.Has("BankMoney")) Properties["BankMoney"] = character.Bank;

        ApplyPvpProperties();
        Send(LoginPackets.PropertyTableDefinition(), "(property table)");
        Send(LoginPackets.OwnProperties(Properties), "(own properties)");
        foreach (TableDefinition table in GameTables.All.Concat(ProgressTables.All).Concat(MailTables.All).Concat(CraftingTables.All).Concat(FleetTables.All).Concat(Feeds070Tables.All))
            Send(LoginPackets.TableCreate(table), $"({table.Name} table)");

        int scene = character.Scene != 0 && Context.Data.Scenes.Exists(character.Scene) ? character.Scene : WorldSettings.StartScene;
        // Instance copies, arena matches and colonies do not outlive a session: come back at the instance's entry.
        Vector3? battleExit = null;
        // an overland expedition goes on at the stop it was at
        if (ResumeOverland() is { } road) (scene, battleExit) = road;
        // a room of ours that is not there any more, that this client cannot open, or whose copy is gone: outside its door
        else if (OutsideOf(character.Scene, login: true) is { } door) (scene, battleExit) = (door.Scene, OnOpenGround(door.Scene, door.At));
        // SEA-03: a relog inside an open-sea battle comes back on the High Seas where that battle began
        else if (scene == Sea.OpenSeaHost && character.SeaBattleReturn is { Length: 3 } back && Context.Data.Scenes.Exists((int)back[0]))
        {
            scene = (int)back[0];
            battleExit = new Vector3(back[1], 0f, back[2]);
            character.SeaBattleReturn = null;
        }
        else if (InstanceDirectory.Of(Context).LoginPlace(scene) is { } entry) (scene, battleExit) = entry;
        // ARENA-02: out of an arena where the fighter went in, not in his last port
        else if (scene is ArenaDirectory.LandArena or ArenaDirectory.SeaArena)
        {
            (scene, battleExit) = ArenaWayOut();
            character.ArenaReturn = null;
        }
        else if (scene == Rule.Boarding.DeckScene || scene / 1000 is >= 1701 and <= 1704 || Sea.IsBattlefieldHost(scene)) scene = Character.LastPort != 0 && Context.Data.Scenes.Exists(Character.LastPort) ? Character.LastPort : WorldSettings.StartScene;
        Vector3? position = battleExit ?? (character.Position is { Length: 3 } saved && scene == character.Scene
            ? new Vector3(saved[0], saved[1], saved[2])
            : null);
        // Older links left characters far outside Mogadishu port or Semarang suburb.
        // On login use the corrected landing only for saves off those walk patches.
        if (scene is 1043002 or 1051999 && position is { } old &&
            MovementGridOf(scene, atSea: false) is { } walk && walk.NearestWalkable(old.X, old.Z, 40) == null)
            position = null;
        EnterScene(scene, position);
        EnterWorldSocial();
        EnterWorldGuild();
        EventBuffs();
        RefreshFleetProperties();
        EnterWorldFeeds070();
        AnnounceOverflow();
        AnnounceSlotNews();
        AnnounceStarterClothes();
        OverlandResumed();
        if (Character.Overland == null) ReturnPackAnimal(); // a run that ended while he was away
        CreditOldDeeds();
        Log.Info(Tag, $"{Name} entered the world in scene {scene}{(persistent ? "" : " (not saved)")}");
    }

    /// <summary>
    /// Where a traveller without a given position (/go, GoHome to a scene, a link without a target point) appears on land:
    /// the arrival point of a link into the scene (the dock's "Go ashore" arrival first, then links from the same place, then
    /// any), moved onto the walk patch. The walk patch centre used before can lie under scenery (the Unity playthrough: /go
    /// 1011002 put the player under the Lisbon tree canopy at (-24.4, -12.3)). Null when no link leads in.
    /// </summary>
    /// <summary>
    /// A land arrival off the walk patch (AUDIT 60: /go 1602401 Land Battle Arena arrived at (0,0), the scene has no link in)
    /// is moved to the nearest walkable cell, searching outwards from the grid's centre when the point is far outside.
    /// </summary>
    public Vector3 OnOpenGround(int scene, Vector3 at)
    {
        // The walk patch itself, even when it lies at water level (the Land Battle Arena's does, so it is no movement grid).
        NavGrid? walk = MovementGridOf(scene, atSea: false);
        if (walk == null && NavGridCache.Get(Context.Settings.ResourcePath, scene) is { OpenCells: > 0 } patch
            && patch.Source.StartsWith("walk_patch", StringComparison.Ordinal)) walk = patch;
        if (walk == null || walk.IsWalkable(at.X, at.Z)) return at;
        if (walk.NearestWalkable(at.X, at.Z, 16) is { } near) return new Vector3(near.X, at.Y, near.Z);
        (float cx, float cz) = walk.Center(walk.Width / 2, walk.Height / 2);
        if (walk.NearestWalkable(cx, cz, Math.Max(walk.Width, walk.Height)) is { } open) return new Vector3(open.X, at.Y, open.Z);
        return at;
    }

    private Vector3? LandArrival(int scene)
    {
        SceneLink? link = Links.Links
            .Where(candidate => candidate.TargetScene == scene && !candidate.Sail && (candidate.TargetX != 0f || candidate.TargetZ != 0f))
            .OrderBy(candidate => candidate.Scene / 1000 == scene / 1000 && candidate.Scene % 1000 == 3 ? 0 : candidate.Scene / 1000 == scene / 1000 ? 1 : 2)
            .ThenBy(candidate => candidate.Id)
            .FirstOrDefault();
        if (link == null) return null;
        float x = link.TargetX, z = link.TargetZ;
        NavGrid? walk = MovementGridOf(scene, atSea: false);
        if (walk != null && !walk.IsWalkable(x, z))
        {
            if (walk.NearestWalkable(x, z, 12) is not { } open) return null;
            (x, z) = open;
        }
        return new Vector3(x, link.TargetY, z);
    }

    public void EnterScene(int scene, Vector3? position = null)
    {
        if (OutsideOf(scene, login: false) is { } door) (scene, position) = (door.Scene, OnOpenGround(door.Scene, door.At));
        Vector3 at = position ?? (scene == WorldSettings.StartScene ? StartPosition
            : (Context.Data.Scenes.IsSea(scene) && !ForceLand ? null : LandArrival(scene)) ?? Context.Data.Scenes.SpawnPoint(scene));
        if (position == null && !(Context.Data.Scenes.IsSea(scene) && !ForceLand)) at = OnOpenGround(scene, at);
        // a bot arriving where players arrive, in a town a player is in, appears spread over the town (TownPlacement)
        if (IsBot && !(Context.Data.Scenes.IsSea(scene) && !ForceLand) && Population.TownPlacement.Of(Context).BotArrival(this, scene, at) is { } spread) at = spread;
        _shop.Clear();
        ClearSpoils();
        CloseShipyard();
        CloseFleetViews();
        ForgetSelection();
        RecallDiscoveryParty("Your sailors abandon the search and return.");
        bool landing = ForceLand || !Context.Data.Scenes.IsSea(scene);
        var followers = !IsBot && InWorld && Team is { } team && team.Leader == this && (!AtSea || team.OceanMode == 0)
            ? team.Members.Where(m => m.IsBot && !m.PartyHold && m.Hp > 0 && !m.SeaSunk && m.AutoAttackTarget == 0
                // whoever sails with him lands with him, however far astern: the fleet waits at the pier
                && (AtSea && landing ? SamePartyArea(m) : InPartyRange(m, AtSea ? 100 : 35))).ToArray()
            : Array.Empty<ClientSession>();
        _partyFocus = 0;
        if (InWorld) Sea.OnSceneChange(this, scene);
        int previousScene = Scene;
        ResetSceneState();
        if (InWorld) LeaveScene();

        Scene = scene;
        CalmUntil = GameClock.TickCount64 + 1000L * Rule.Combat.Follow.CalmSeconds;
        Copy = InstanceDirectory.Of(Context).CopyFor(this, scene);
        Send(ScenePackets.EnterScene(scene), $"(enter scene {scene})");
        RoomStates.Dress(this);
        SendRoomStates();
        if (Rooms.Get(scene) is { } room) RoomStates.WakeEnemies(room, Copy);
        AtSea = Context.Data.Scenes.IsSea(scene) && !ForceLand;
        if (AtSea)
        {
            at = new Vector3(at.X, 0f, at.Z);
            (at.X, at.Z) = OntoWater(scene, at.X, at.Z);
            Send(ScenePackets.CreateObject(ProtocolConstants.SelfObjectId, OnOcean ? ObjectKind.OceanSelf : ObjectKind.SeaSelf, ActiveShipModel), "(spawn ship)");
            Send(ScenePackets.ObjectProperties(ProtocolConstants.SelfObjectId, ShipProperties()), "(ship properties)");
        }
        else
        {
            Send(ScenePackets.CreateObject(ProtocolConstants.SelfObjectId, ObjectKind.Self, Character.Role), "(spawn player)");
            Send(ScenePackets.ObjectProperties(ProtocolConstants.SelfObjectId, Properties), "(player properties)");
        }
        Send(ScenePackets.PlaceObject(ProtocolConstants.SelfObjectId, at.X, at.Y, at.Z), "(place player)");
        Send(ScenePackets.ShowObject(ProtocolConstants.SelfObjectId), "(show player)");
        if (AtSea) SendShipRigging();
        Send(SceneStatePacket(Context.World.Time), "(time, weather, wind)");

        BreakHelm();
        ClearRoute();
        Mover = new Mover(at.X, at.Z, AtSea ? ShipSpeed : LandRunSpeed, 0, AtSea ? SteeringTurnRate : 0);
        Height = at.Y;
        GroundAt(at.X, at.Z, at.Y); // starts loading the scene's collision for the hit effects' attacker height

        foreach (NpcDefinition npc in Context.Data.Npcs.Values.Where(npc => npc.Scene == scene))
            ShowNpc(npc);
        _guardLookSent.Clear();
        Bounties.SceneEntered(this);
        if (!IsBot) Bounties.Warm();
        foreach (MonsterDefinition monster in Context.Data.Monsters.InScene(scene).Where(monster => monster.Bounty == null))
        {
            if (!Context.World.Monster(monster, Copy).Dead) SendMonster(monster, "(monster)");
        }
        SendSceneLinks();
        SendGatherSpots();
        SendCrops();
        SendGroundItems();
        SendSlotState();
        SendOffHandReady();
        SendNpcPlaces(); // Find NPC: where this city group's NPCs stand (ClientSession.NpcPlaces)
        OnEventSceneEntered(previousScene);

        if (!_inventorySent)
        {
            _inventorySent = true;
            Send(TablePackets.Rows(GameTables.Skill, SkillRows()), "(skills)");
            SendShortcuts(clear: false);
            SendSocialTables(clear: false);
            SendInventory();
            SendPackViews();
            SendPackState();
            SendSlotState();
            // The booth window (UILogic_Main dlgBooth) counts the stall entries of view 14 against StallSellMax/StallBuyMax
            // before it lets an article into a slot; without view 14 its refresh bails out, both limits stay 0 and every
            // article is refused with "upper limit of the selling amount" [RE]. So the view exists from the start.
            EnsureStallView();
            SendDurability();
            SendProgress();
            OfferGuideTask();
            AddVerneStories();
            SendMail();
            AnnounceDrawingRefund();
            AnnounceShipGear();
            TellIdleTelescope();
            SendRecipes();
            if (Character.Fleet != null) StowCannonsOverPorts(); // guns over the ports of a type that has fewer now
        }
        // the land and sea bars swap as the player sails off or comes ashore (CharacterRecord.SeaShortcuts)
        else if (AtSea != _seaShortcutsShown) SendShortcuts();
        // event windows open and repeat timers run out between scenes: the quest marks follow (ClientSession.QuestMarks)
        if (_inventorySent) SendQuestMarks();

        Context.World.Add(this);
        foreach (ClientSession other in Others())
        {
            other.ShowTo(this);
            ShowTo(other);
        }
        TeamDirectory.Refresh(this);
        GuildDirectory.Refresh(this);
        ShowPet();
        EnterWithPackTrain();
        SendSeaObjects();
        RefreshLoad();
        RefreshSupplies();
        RefreshActionSet();
        OnSceneVisited(scene);
        CheckGuards(scene);
        SendBuffs();
        SendSwiftStride();
        foreach (var follower in followers)
            if (follower.Scene != Scene || follower.Copy != Copy || follower.AtSea != AtSea)
                Population.BotPopulation.PlaceNear(follower, this);
    }

    /// <summary>Running speed on land with buffs: a "point" of movement speed is 0.1 unit/s [server reading of the text]. Swift
    /// Stride (ClientSession.SwiftStride.cs) runs at twice the base run, or at the buffed speed when that is faster.</summary>
    public float LandRunSpeed
    {
        get
        {
            float speed = MathF.Max(1f, (WorldSettings.RunSpeed + BuffEffect("MoveSpeed") * 0.1f + BuffEffect("MoveSpeedHundredths") * 0.001f) * (100 + BuffPercent("MoveSpeed", WorldSettings.RunSpeed, 0.1)) / 100f);
            return SwiftStrideApplies ? MathF.Max(speed, WorldSettings.RunSpeed * SwiftStrideFactor) : speed;
        }
    }

    public float ShipSpeed
    {
        get
        {
            float speed = Starving && AtSea ? Sea.Data.Rules.MinimumSpeed
                : CombatRules.ShipSpeed(Sea.Data.Rules, WorldSettings.ShipSpeed,
                    ActiveShipType.Triangular + ActiveShipType.Square + ActiveShipType.Oar + BuffEffect("SailPower"),
                    EffectiveSail, ShipSail, FleetSailMax, Character.Sailors, FleetSailorsMax, ShipLoad, ShipLoadMax, SeaStanceSpeedFactor);
            speed = EscortSpeed(speed) * HookedSpeedFactor;
            return OnOcean ? WorldSettings.WorldMapCoordinateSpeed(speed) : speed;
        }
    }

    /// <summary>Seconds this ship needs for a way on the charts, with whole sails and a full crew, as loaded now.</summary>
    public double SailingSeconds(SeaDistances.Way way)
        => SailingSeconds(way, ActiveShipType.Triangular + ActiveShipType.Square + ActiveShipType.Oar + BuffEffect("SailPower"), ShipLoad, ShipLoadMax);

    private double SailingSeconds(SeaDistances.Way way, int propulsion, int load, int loadMax)
    {
        float speed = CombatRules.ShipSpeed(Sea.Data.Rules, WorldSettings.ShipSpeed, propulsion, 1f, 1, 1, 1000, 1000, load, loadMax, 1f);
        return way.Ocean / WorldSettings.WorldMapCoordinateSpeed(speed) + way.Near / speed;
    }

    private int SteeringTurnRate => OnOcean ? 0 : ShipTurnRate;

    public int ShipTurnRate => CombatRules.TurnRate(Sea.Data.Rules, ActiveShipType.Turning, ShipHull, ShipHullMax, ShipParts.TurnPercent(Yard.Rules, ActiveShip));

    public int SceneType => !AtSea ? 0 : Scene / 1000 == 1000 ? 2 : 1;

    public void LeaveScene()
    {
        StopSmoking();
        BreakOffCraft();
        StopAutoAttack();
        StopAutoGather();
        StopGroundPick();
        CancelTradeAndStall();
        LeaveSeaCombat();
        ToOthers(ScenePackets.RemoveObject(ObjectId), $"(player {Name} leaves)");
        if (ActivePet != null) ToOthers(ScenePackets.RemoveObject(PetObjectId), "(pet leaves)");
        InterruptCapture("The capture failed.");
        Context.World.Remove(this);
    }

    public void Travel(int scene)
    {
        SendLeaveScene();
        EnterScene(scene);
    }

    /// <summary>Travel to an explicit arrival point (see <see cref="OpenArrival"/>).</summary>
    public void Travel(int scene, Vector3 at)
    {
        SendLeaveScene();
        EnterScene(scene, at);
    }

    /// <summary>
    /// Arrival on open walkable ground with headroom for scenes entered without a link arrival (colonies): the walk patch's
    /// middle vertex (<see cref="SceneFiles.SpawnPoint"/>) lies under a hut roof in the colony scenes, where the follow
    /// camera sat inside the roof (Unity) or a wall (original 0.70, audit 107/108). The nearest cell with 2 m of level
    /// walkable ground around it and nothing within the camera's reach (6 m, down to 3 m) higher than 2.5 m above the feet
    /// (OpenVCO.Formats OpenGroundMap) is taken instead; the old point when no cell qualifies.
    /// </summary>
    public Vector3 OpenArrival(int scene)
    {
        Vector3 start = OnOpenGround(scene, Context.Data.Scenes.SpawnPoint(scene));
        NavGrid? walk = MovementGridOf(scene, atSea: false);
        OpenGroundMap? map = OpenGroundCache.Get(Context.Settings.ResourcePath, scene);
        if (map?.Find(start.X, start.Z, walkable: walk == null ? null : (x, z) => walk.IsWalkable(x, z)) is { } open) return open;
        return start;
    }

    /// <summary>0x04 LeaveScene, after closing the NPC menu: once 0x04 is in, the beta drops everything but 0x03 EnterScene
    /// until the next scene is loaded [RE], so a dialogue or shop left open would survive the scene change.</summary>
    public void SendLeaveScene()
    {
        CloseMenu();
        Send(ScenePackets.LeaveScene(), "(leave scene)");
    }

    public void SailOff()
    {
        if (SceneLocked()) return;
        if (!AtSea)
        {
            if (!ReadyToSail()) return;
            Character.LastPort = Scene;
        }
        if (SailByLink()) return;
        int target = Scene / 1000 * 1000 + (AtSea ? 1 : 3);
        ForceLand = false;
        // the harbour of a colony is a scene ..003 itself and has no way to sea: "Sail" loaded the same place again
        if (target == Scene || !Context.Data.Scenes.Exists(target))
        {
            SystemMessage("There is nowhere to sail from here.");
            return;
        }
        Log.Info(Tag, $"{Name} {(AtSea ? "comes ashore in" : "sails off to")} scene {target}");
        Travel(target);
    }

    public void ShowTo(ClientSession other)
    {
        if (Mover == null) return;
        (float x, float z) = Mover.Now();
        if (AtSea)
        {
            other.Send(ScenePackets.CreateObject(ObjectId, OnOcean ? ObjectKind.OceanPlayer : ObjectKind.SeaPlayer, ActiveShipModel), $"(ship of {Name} appears)");
            PropertyBag ship = ShipProperties();
            foreach (string name in PrivateShipProperties) ship.Remove(name);
            other.Send(ScenePackets.ObjectProperties(ObjectId, ship), $"(ship of {Name} props)");
        }
        else
        {
            other.Send(ScenePackets.CreateObject(ObjectId, ObjectKind.Player, Character.Role), $"(player {Name} appears)");
            other.Send(ScenePackets.ObjectProperties(ObjectId, PublicBag()), $"(player {Name} props)");
        }
        // a seated player is placed seated (the 105 loop HoldSitting holds), not standing, for whoever arrives later
        int stance = AtSea ? 0 : Resting && Context.Data.Actions.IndexOf("105") is >= 0 and int seated ? seated : ProtocolConstants.RunAction;
        other.Send(ScenePackets.PlaceObject(ObjectId, x, Height, z, Mover.DestinationX, Mover.DestinationZ, Mover.Speed,
            stance, Mover.HeadingNow(), Mover.Heading, Mover.Turn), $"(player {Name} position)");
        other.Send(ScenePackets.ShowObject(ObjectId), $"(player {Name} visible)");
        if (AtSea) other.Send(ScenePackets.ObjectProperties(ObjectId, ShipRigging()), $"(ship of {Name} rigging)");
        else
        {
            ShowPetTo(other);
            ShowPackTo(other);
        }
    }

    /// <summary>Open ocean (scene group 1000): the beta has separate ocean classes for ships there (object kinds 0x68-0x6a).</summary>
    public bool OnOcean => AtSea && Scene / 1000 == 1000;

    /// <summary>The rigging set (cannons, sail cloth, flag, sail state, masts) of the own ship as one 0x0d.</summary>
    public PropertyBag ShipRigging()
    {
        PropertyBag ship = ShipProperties();
        var rigging = new PropertyBag();
        foreach (string name in RiggingProperties)
        {
            if (ship.TryGetValue(name, out object? value)) rigging[name] = value;
        }
        return SeaPackets.Known(rigging);
    }

    /// <summary>Re-sends the own ship's rigging after it is placed and shown, and after the client reports the scene loaded:
    /// the beta only rigs a ship (cannons, sail cloth) from a 0x0d that carries the whole set [RE].</summary>
    public void SendShipRigging()
    {
        if (!AtSea) return;
        Send(ScenePackets.ObjectProperties(ProtocolConstants.SelfObjectId, ShipRigging()), "(ship rigging)");
    }

    /// <summary>One straight leg of a move: sets the mover and tells the client and the others. Callers go through
    /// <see cref="MoveTo"/>, which validates the move against the scene's land/water mask first.</summary>
    private void MoveLeg(float x, float z, bool automatic = false)
    {
        if (Mover == null) return;
        // bots always run, as fast as players: their simulated trading and gathering fills their bags past the run load,
        // which made most of a town crowd walk (1.6 m/s) next to running players
        bool walking = Walking || Overloaded && !IsBot;
        float speed = AtSea ? ShipSpeed : walking ? ProtocolConstants.WalkSpeed : LandRunSpeed;
        int action = AtSea ? 0 : walking ? ProtocolConstants.WalkAction : ProtocolConstants.RunAction;
        int course = Mover.Heading;
        int previous = Mover.HeadingNow();
        Mover.TurnRate = AtSea ? SteeringTurnRate : 0;
        (float fromX, float fromZ) = Mover.MoveTo(x, z);
        if (OnOcean) previous = Mover.Heading;
        if (!automatic && OnCourseChanged(course, Mover.Heading)) speed = ShipSpeed;
        // the wind: faster with it, slower against it (SeaWind)
        if (AtSea) speed = WindSpeed(speed, Mover.Heading);
        Mover.Speed = speed;
        Log.Debug(Tag, $"MOVE ({fromX:F1}, {fromZ:F1}) -> ({x:F1}, {z:F1})");
        int heading = Mover.Heading;
        int turn = Mover.Turn;
        Send(ScenePackets.PlaceObject(ProtocolConstants.SelfObjectId, fromX, Height, fromZ, x, z, speed, action, previous, heading, turn), "(move)");
        ToOthers(ScenePackets.PlaceObject(ObjectId, fromX, Height, fromZ, x, z, speed, action, previous, heading, turn), $"({Name} moves)");
    }

    public void TeleportTo(float x, float z)
    {
        if (Mover == null) return;
        if (Resting) StopResting(); // else he stays seated far from his seat, and the seat stays taken
        BreakHelm();
        ClearRoute();
        // at sea a ship is never put down on land or past the scene's water (GM /tp, /bring, /devstate pos=, bots)
        if (AtSea) (x, z) = OntoWater(Scene, x, z);
        int heading = Mover.HeadingNow();
        Mover = new Mover(x, z, Mover.Speed, heading, Mover.TurnRate);
        Send(ScenePackets.PlaceObject(ProtocolConstants.SelfObjectId, x, Height, z, orient: heading), "(teleport)");
        ToOthers(ScenePackets.PlaceObject(ObjectId, x, Height, z, orient: heading), $"({Name} teleports)");
    }

    public bool Walking { get; private set; }

    public bool Overloaded
        => Convert.ToSingle(Properties.GetValueOrDefault("Load", 0f)) * 100f
            > Convert.ToSingle(Properties.GetValueOrDefault("LoadMax", 100f)) * Context.Data.Rules.Character.RunLoadPercent;

    public void SetWalking(bool walking)
    {
        Walking = walking;
        SetProperty("IsRun", walking ? 0 : 1);
        if (Mover != null && !AtSea) MoveTo(Mover.DestinationX, Mover.DestinationZ);
    }

    public void StopAt(float x, float z)
    {
        if (Mover == null) return;
        if (OnOcean) _linkSerial++;
        (float nowX, float nowZ) = Mover.Now();
        float dx = x - nowX;
        float dz = z - nowZ;
        if (dx * dx + dz * dz > 60f * 60f) (x, z) = (nowX, nowZ);
        // A stop reported by the client may not land it on the other side of a coast or wall: keep the server position then.
        if (MovementGrid is { } grid && grid.IsWalkable(nowX, nowZ) && !grid.LineOfSight(nowX, nowZ, x, z)) (x, z) = (nowX, nowZ);
        // nor on land at sea, wherever the server has her
        else if (AtSea && MovementGrid is { IsWaterLevel: true } sea && !sea.IsWalkable(x, z)) (x, z) = (nowX, nowZ);
        ClearRoute();
        int heading = Mover.HeadingNow();
        Mover = new Mover(x, z, Mover.Speed, heading, Mover.TurnRate);
        ToOthers(ScenePackets.PlaceObject(ObjectId, x, Height, z, orient: heading), $"({Name} stops)");
    }

    /// <summary>Plays an action clip where the player stands. An attack (swing, shot, strike stunt) first turns him to
    /// face what he strikes (faceAt, else the combat target, see <see cref="CombatTargetAt"/>): the placement sent before
    /// the clip carries that heading, so a gun is fired and a blow struck at the target, not wherever he last walked.</summary>
    public void PlayAction(int action, string note, bool attack = false, (float X, float Z)? faceAt = null)
    {
        if (Mover == null) return;
        (float x, float z) = Mover.Now();
        ClearRoute();
        Mover.MoveTo(x, z);
        // The clip ended the walk up to the target: an attack that still runs sets out again with its next tick. A special
        // skill used on the way left the player standing until the target moved or was clicked again. A capture begun on the
        // way is no pause of the attack: he must not move.
        if (AutoAttackTarget != 0 && !Capturing) _approachX = _approachZ = float.NaN;
        if (attack && !AtSea) DrawWeapons(); // put away again in the middle of a fight: the next blow draws
        if (_offHandBlow) AnnounceOffHandBlow(attack);
        if ((faceAt ?? (attack ? CombatTargetAt() : null)) is { } target) Mover.Face(target.X, target.Z);
        int facing = Mover.HeadingNow();
        Send(ScenePackets.PlaceObject(ProtocolConstants.SelfObjectId, x, Height, z, orient: facing), note);
        ToOthers(ScenePackets.PlaceObject(ObjectId, x, Height, z, orient: facing), note);
        Send(ScenePackets.PlayAction(ProtocolConstants.SelfObjectId, action, attack), note);
        ToOthers(ScenePackets.PlayAction(ObjectId, action, attack), note);
    }

    /// <summary>A timed action (0x30 TimedAction: the clip held for the given time), standing where the player is.</summary>
    public void PlayTimedAction(int action, int milliseconds, string note)
    {
        if (Mover == null) return;
        (float x, float z) = Mover.Now();
        ClearRoute();
        Mover.MoveTo(x, z);
        int facing = Mover.HeadingNow();
        Send(ScenePackets.PlaceObject(ProtocolConstants.SelfObjectId, x, Height, z, orient: facing), note);
        ToOthers(ScenePackets.PlaceObject(ObjectId, x, Height, z, orient: facing), note);
        Send(ScenePackets.TimedAction(ProtocolConstants.SelfObjectId, action, milliseconds), note);
        ToOthers(ScenePackets.TimedAction(ObjectId, action, milliseconds), note);
    }

    public const float SailLowest = 0.3f;
    public const float SailStep = 0.0875f;
    public const int SailLevels = 8;

    public static float SailFraction(float requested)
    {
        int level = (int)MathF.Round((Math.Clamp(requested, SailLowest, 1f) - SailLowest) / SailStep);
        return MathF.Min(1f, SailLowest + Math.Clamp(level, 0, SailLevels) * SailStep);
    }

    public void SetSail(float fraction)
    {
        Sail = SailFraction(fraction);
        if (!AtSea || Mover == null) return;
        SetProperty("ShipSpeedAdj", EffectiveSail);
        ReissueShipMove("sail change");
    }

    public void ReissueShipMove(string what)
    {
        if (!AtSea || Mover == null) return;
        // steered by hand: the next chord takes the new speed
        if (SteeringByHand) return;
        // under way on a manoeuvre: sailed again from here at the new speed (she gathers or loses way)
        if (ResumeManoeuvre()) return;
        float destinationX = Mover.DestinationX;
        float destinationZ = Mover.DestinationZ;
        float speed = ShipSpeed;
        int previous = Mover.HeadingNow();
        Mover.TurnRate = SteeringTurnRate;
        (float x, float z) = Mover.MoveTo(destinationX, destinationZ);
        if (OnOcean) previous = Mover.Heading;
        speed = WindSpeed(speed, Mover.Heading);
        Mover.Speed = speed;
        int heading = Mover.Heading;
        int turn = Mover.Turn;
        Send(ScenePackets.PlaceObject(ProtocolConstants.SelfObjectId, x, Height, z, destinationX, destinationZ, speed, 0, previous, heading, turn), $"({what})");
        ToOthers(ScenePackets.PlaceObject(ObjectId, x, Height, z, destinationX, destinationZ, speed, 0, previous, heading, turn), $"({Name} {what})");
    }

    public void RefreshAppearance()
    {
        foreach ((string name, int value) in WornLook.Of(Character).Properties())
        {
            if (Properties.Int(name, -1) == value) continue;
            if (InWorld && !AtSea) SetProperty(name, value, visibleToOthers: true);
            else Properties[name] = value;
        }
    }

    /// <summary>/charmodel: the character pack OpenVCO clients draw this character with ("original" = the native look).</summary>
    public void SetCharacterModel(string id)
    {
        string model = id.ToLowerInvariant() is "original" or "-" ? "" : id.ToLowerInvariant();
        if (model.Length > 0 && !CharacterModels.ValidId(model))
        {
            SystemMessage("A model id is 1-32 letters, digits, '-' or '_'.");
            return;
        }
        if (Character == null) return;
        Character.CharModel = model;
        if (PropertyTable.Has(CharacterModels.Property)) SetProperty(CharacterModels.Property, model, visibleToOthers: true);
        Log.Info(Tag, $"{Name} model: {(model.Length > 0 ? model : "original")}");
    }

    public void SetProperty(string name, object value, bool visibleToOthers = false)
    {
        Properties[name] = value;
        var update = new PropertyBag { [name] = value };
        Send(ScenePackets.ObjectProperties(ProtocolConstants.SelfObjectId, update), $"({name})");
        if (visibleToOthers) ToOthers(ScenePackets.ObjectProperties(ObjectId, update), $"({Name} {name})");
    }

    public void SendMonster(MonsterDefinition monster, string note)
    {
        Send(ScenePackets.CreateObject(monster.Id, ObjectKind.Npc, monster.Model), note);
        // a city guard carries the long gun of its rules (CityGuards: the Dungeon Guards' musket), others by name
        MonsterArms.Arms? arms = monster.Guard ? new(Rule.Pvp.GuardWeapon, Rule.Pvp.GuardActionSet) : MonsterArms.Of(monster.Bounty?.Kin ?? (monster.Kin.Length > 0 ? monster.Kin : monster.Name));
        // a guard is talked to by an honest captain and fought by a marked one (ClientSession.Guards)
        int selectState = monster.Guard ? GuardSelectState(monster) : Boarding.SelectStateFor(this, monster);
        if (monster.Guard) GuardLookSent(monster, selectState);
        var properties = new PropertyBag
        {
            ["Name"] = monster.Name,
            ["Model"] = monster.Model,
            ["Photo"] = MonsterPortraits.Of(monster.Model),
            ["SelectState"] = selectState,
            ["ActionSet"] = arms?.ActionSet ?? 0,
            ["CollideRadius"] = 0.5f,
            ["HP"] = Context.World.Monster(monster, Copy).Hp,
            ["MaxHP"] = monster.Hp,
            ["RatioHP"] = 100 * Context.World.Monster(monster, Copy).Hp / Math.Max(1, monster.Hp),
            ["RatioSP"] = 100,
            ["Level"] = monster.Level,
        };
        // a humanoid's weapon on s_weapon (NPC-01), drawn like a player's worn weapon
        if (arms is { } held)
            foreach ((string hand, int value) in held.Properties()) properties[hand] = value;
        // a deck actor's look: a pirate's weapon by model, the own sailors' face, uniform, hat and scimitar (BoardingDirectory)
        if (Boarding.LookOf(monster) is { } look)
            foreach ((string name, object value) in look) properties[name] = value;
        Send(ScenePackets.ObjectProperties(monster.Id, properties), note);
        MonsterState state = Context.World.Monster(monster, Copy);
        Send(ScenePackets.PlaceObject(monster.Id, state.X, monster.Y, state.Z, orient: Context.World.HeadingOf(state)), note);
        Send(ScenePackets.ShowObject(monster.Id), note);
    }

    private void SendNpc(NpcDefinition npc)
    {
        Send(ScenePackets.CreateObject(npc.Id, ObjectKind.Npc, npc.Model), $"(spawn {npc.Name})");
        var properties = new PropertyBag
        {
            // Name stays the 0.70 name the clients and bots know the service by; the OpenVCO client shows the personal name
            // and the title under it (docs/npc-names.md; the original client ignores both)
            ["Name"] = npc.Name,
            ["PersonalName"] = npc.PersonalName,
            ["NpcTitle"] = npc.Title,
            ["Model"] = npc.Model,
            ["Photo"] = npc.Photo != 0 ? npc.Photo : npc.Model,
            ["SelectState"] = NpcSelectState,
            ["ActionSet"] = 0,
            ["CollideRadius"] = 0.5f,
            ["HP"] = 100,
            ["MaxHP"] = 100,
            ["RatioHP"] = 100,
            ["RatioSP"] = 100,
            ["Level"] = 1,
        };
        if (npc.PackLoad > 0) properties["PackLoad"] = npc.PackLoad;
        // a notice board is a thing: without health the client shows its name and no HP bar
        if (npc.Board.Length > 0) foreach (string health in new[] { "HP", "MaxHP", "RatioHP", "RatioSP" }) properties.Remove(health);
        Send(ScenePackets.ObjectProperties(npc.Id, properties), $"(props {npc.Name})");
        // the seated loop is ActGroup code 105, as for a player who sits
        Send(ScenePackets.PlaceObject(npc.Id, npc.X, npc.Y, npc.Z, action: npc.Sits ? Math.Max(0, Context.Data.Actions.IndexOf("105")) : 0, orient: Math.Max(0, npc.Facing)), $"(place {npc.Name})");
        Send(ScenePackets.ShowObject(npc.Id), $"(show {npc.Name})");
    }

    private PropertyBag PublicBag()
    {
        var bag = new PropertyBag();
        foreach (string name in PublicProperties)
        {
            if (Properties.TryGetValue(name, out object? value)) bag[name] = value;
        }
        return bag;
    }

    private PropertyBag ShipProperties()
    {
        var ship = new PropertyBag(Properties)
        {
            ["Model"] = WorldSettings.ShipModel,
            ["ShipModel"] = WorldSettings.ShipModel,
            ["Dead"] = 0,
            ["AutoDrive"] = Properties.Int("AutoDrive", 0),
            ["RatioSailHP"] = 100,
            ["RatioShipHP"] = 100,
            ["RatioSailorHP"] = SailorRatio,
            ["RatioHP"] = 100,
            ["ShipSpeedAdj"] = EffectiveSail,
            ["S/Name"] = $"{Name}'s ship",
            ["SailState"] = 0,
            ["Bumping"] = 0,
            ["MarineStrategy"] = SeaStance,
            ["S/ModelCannonL"] = 0,
            ["S/ModelCannonR"] = 0,
            ["S/NumCannonL"] = 0,
            ["S/NumCannonR"] = 0,
            ["S/SailTex"] = Properties.Int("S/SailTex", 2900000),
            ["S/Flag"] = 0,
            ["S/RandSeed"] = 1,
            ["S/FishNet"] = FishingNetOut ? FishingNetShown : 0,
            ["S/ShipDamage"] = 0,
            ["S/Level"] = 0,
            ["S/MastFront"] = 2211101,
            ["S/MastMiddle"] = 2211401,
            ["S/MastBack"] = 2211101,
            ["HaveConsTask"] = 0,
            ["SDamageReduce"] = 0,
            ["SDamageAdd"] = 0,
            ["FireAnchor"] = 0,
            ["RotSpeedAdd"] = 0,
        };
        ApplySeaShip(ship);
        ApplyFleetShip(ship);
        if (SeaSunk)
        {
            ship["Dead"] = 1;
            ship["RatioShipHP"] = 0;
        }
        return ship;
    }

    private List<object[]> SkillRows() => ProgressSkillRows();
}
