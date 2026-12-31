namespace OpenVCO.Protocol
{
    /// <summary>Client to server message ids (first u16 of the body). See docs/protocol.md.</summary>
    public enum ClientMsg : ushort
    {
        /// <summary>86 bytes: identity field (32, encrypted), password field (32), 20 bytes unknown/zero.</summary>
        Login = 0x00,
        LeaveCharacterScreen = 0x01,
        /// <summary>id, 16 bytes unknown, account name fixed[32] at 0x12, character slot u8 at 0x32.</summary>
        EnterWorld = 0x02,
        /// <summary>id, name fixed[32], 6 choice bytes, skill count u8, (skill u8, level u8)*.</summary>
        CreateCharacter = 0x03,
        /// <summary>id, name fixed[32].</summary>
        DeleteCharacter = 0x04,
        RequestCreateInfo = 0x05,
        Hello = 0x06,
        /// <summary>id + 52 bytes (reply to <see cref="ServerMsg.Handshake"/>).</summary>
        HandshakeReply = 0x07,
        /// <summary>id, 20 bytes, target object u32 at 0x16, u32, option u8 at 0x1e.</summary>
        Interact = 0x08,
        /// <summary>id, object u32, u32, option u16.</summary>
        DialogueOption = 0x09,
        Unknown0A = 0x0a,
        /// <summary>id, Latin-1 text, NUL. Chat unless the first word is a known command; '#' starts a native path.</summary>
        TextCommand = 0x0b,
        /// <summary>Sent by the client once it finished loading a scene.</summary>
        SceneLoaded = 0x0f,
        /// <summary>id, 20 bytes, target object u32 at 0x16, u32, text at 0x1e (always a command).</summary>
        HashedCommand = 0x10,
        /// <summary>id, destination x f32, destination z f32.</summary>
        Move = 0x12,
        /// <summary>id, Latin-1 text, NUL (GM / service chat).</summary>
        ServiceChat = 0x13,
        /// <summary>Bounty Bay Online 1.9 login: the 86-byte &lt;see cref="Login"/&gt; layout (id 0x16), then 303 bytes (zero offline, 0x183 = 1).</summary>
        BboLogin = 0x16,
        /// <summary>Bounty Bay Online 1.9, list port, right after 0x32: 6 bytes (17 00 09 00 01 00); meaning unknown, no answer needed.</summary>
        BboListHello = 0x17,
    }

    /// <summary>Server to client message ids (first u16 of the body). See docs/protocol.md.</summary>
    public enum ServerMsg : ushort
    {
        Result = 0x00,
        CharacterList = 0x01,
        EnterScene = 0x03,
        LeaveScene = 0x04,
        CreateObject = 0x07,
        RemoveObject = 0x08,
        PropertyTable = 0x09,
        OwnProperties = 0x0b,
        SceneState = 0x0c,
        ObjectProperties = 0x0d,
        PlayAction = 0x11,
        AttackAction = 0x12,
        MailAcknowledge = 0x17,
        SailState = 0x19,
        Script = 0x1b,
        Chat = 0x13,
        SystemMessage = 0x15,
        NpcDialogue = 0x16,
        CreateInfo = 0x1a,
        ViewCreate = 0x1c,
        ViewDelete = 0x1d,
        ViewProperties = 0x1e,
        ViewAddItem = 0x1f,
        ViewRemoveItem = 0x20,
        ViewUpdateItem = 0x21,
        TableCreate = 0x22,
        TableRows = 0x23,
        TableDeleteRow = 0x24,
        TableUpdateRow = 0x25,
        TimedAttackAction = 0x26,
        ShowObject = 0x27,
        ServerList = 0x28,
        TableClear = 0x29,
        PlaceObject = 0x2a,
        MoveObject = 0x2b,
        SetObjectPosition = 0x2c,
        ServiceChat = 0x2f,
        TimedAction = 0x30,
        VerifyPicture = 0x31,
        Handshake = 0x32,
    }

    /// <summary>Codes of <see cref="ServerMsg.Result"/> (login / character screen refusals).</summary>
    public enum LoginResult : byte
    {
        None = 0,
        WrongAccount = 1,
        NameInUse = 3,
        AccountInUse = 8,
        IllegalName = 9,
        WrongVersion = 10,
        DeleteProtected = 13,
        Kicked = 14,
        CharacterDataError = 18,
        ServerOverload = 25,
    }

    public enum ObjectKind : byte
    {
        Self = 1,
        Player = 2,
        Npc = 3,
        SeaSelf = 4,
        SeaPlayer = 5,
        SeaNpc = 6,
        Door = 7,
        Goods = 8,
        Castle = 0x0d,
        OceanSelf = 0x68,
        OceanPlayer = 0x69,
        OceanNpc = 0x6a,
    }

    public enum SystemMessageKind : byte
    {
        System = 0,
        Prompt = 1,
        Information = 2,
        Upgrade = 3,
        /// <summary>window/systeminfo.ini 5 "[Gain]": item obtained (pale yellow, notice box, SE3004).</summary>
        Gain = 5,
        /// <summary>window/systeminfo.ini 6 / 8 "[Lose]": item lost (pale yellow, SE3005 for 6).</summary>
        Lose = 6,
        /// <summary>Reborn uses the second [Gain] notice for silver credited from a sale (transaction sound SE3006).</summary>
        SaleGain = 7,
        /// <summary>window/systeminfo.ini 53 "[Battle]" (red).</summary>
        Battle = 53,
    }

    public enum DialogueEntry : byte
    {
        Text = 0,
        /// <summary>Clickable option. The beta's NPC menu prefixes type-2 lines with window/numtostring.ini [DlgNpcMenu] 0
        /// ("|" in the English client) [RE]; servers send <see cref="PlainOption"/> instead.</summary>
        Option = 2,
        /// <summary>Clickable option without the menu prefix [RE] (same colour, same 0x09 reply). Read back as <see cref="Option"/>.</summary>
        PlainOption = 3,
        /// <summary>Text / option given as a key of the NPC's ChatSet profile (ini/window/npc_menu/&lt;ChatSet&gt;.ini) [RE].</summary>
        ResourceText = 5,
        ResourceOption = 6,
    }

    /// <summary>Option numbers the emulator puts in NPC dialogue (sent back in <see cref="ClientMsg.DialogueOption"/>).</summary>
    public enum DialogueAction
    {
        None = 0,
        Trade = 1,
        Bank = 2,
        Bye = 3,
        Sail = 4,
        Deposit = 5,
        Withdraw = 6,
        SkillTutor = 7,
        Quests = 8,
        Pet = 9,
        Mail = 10,
        Collect = 11,
        Warehouse = 12,
        WarehouseExpand = 13,
        Nobility = 14,
        NobilityApply = 15,
        /// <summary>The account's shared storage at a banker (server feature).</summary>
        SharedStorage = 16,
        SailHighSea = 17,
        SailOffshore = 18,
        /// <summary>The Stable Keeper's animals (server feature, docs/design/packanimal.md).</summary>
        Stable = 19,
        Guild = 200,
    }

    /// <summary>Channels of the "c &lt;channel&gt; ..." script line (see <see cref="ScriptText"/>).</summary>
    public enum ChatChannel
    {
        Team = 1,
        City = 2,
        Public = 4,
        Private = 5,
        Guild = 6,
        GuildNotice = 7,
        Department = 8,
        DepartmentNotice = 9,
        Blessing = 10,
    }

    public enum LeaveGroupState
    {
        Disabled = -1,
        Hidden = 0,
        Scene = 1,
        CollectingField = 2,
    }

    /// <summary>Item container ("view") ids.</summary>
    public static class ViewId
    {
        public const int BagEquip = 1;
        public const int BagArticle = 2;
        public const int BagItems = 3;
        public const int Equipped = 4;
        public const int Hand = 5;
        /// <summary>The ship's own Equipment page (Ship Property "Equip" tab, 0.70 dlgShipGoods grid_Arms): gear stowed aboard.
        /// [inference: the unused id between Hand and the ship's Article page; Soldier96 rc6 SHIP-02]</summary>
        public const int ShipEquip = 6;
        public const int ShipArticle = 7; // ship supplies, independent of the six trade cargo slots
        public const int Cargo = 8;
        public const int Ship = 11;
        public const int TradeMine = 12;
        public const int TradeTheirs = 13;
        public const int ShopEquip = 15;
        public const int Booth = 16;
        public const int ShopItem = 17;
        public const int Shipyard = 18;
        public const int TradeGoods = 21;
        public const int ShopMaterial = 23;
        public const int Provision = 24;
        public const int Warehouse = 26;
        public const int KeepingBox = 30;
        /// <summary>What lies on the pack animal, and the packs it wears (1 saddle, 2 side packs, 3 top roll) [server feature].</summary>
        public const int PackGoods = 31;
        public const int PackWorn = 32;

        /// <summary>Slots of a bag tab (Equipment, Articles, Items) of a new character; what a character has now is
        /// BagSpace.Capacity on the server and the view's Capacity on the client.</summary>
        public const int BagBaseSlots = 18;
        /// <summary>The 9 x 4 cells of the 0.70 bag window: a tab never has more slots.</summary>
        public const int BagMaxSlots = 36;
        /// <summary>The ship's Article page before any ship chest, and with all three.</summary>
        public const int ShipArticleBaseSlots = 18;
        public const int ShipArticleMaxSlots = 36;
        /// <summary>Cells of the 0.70 paperdoll the server uses: RoleEquip0-9 (interface_main.ini [Role]).</summary>
        public const int EquippedSlots = 10;
        /// <summary>The off hand (docs/design/dual-wielding.md): RoleEquip9, the cell 0.70 calls "belief" and this server left
        /// unused. Its article is held in the left hand and gives no stats of its own.</summary>
        public const int OffHandSlot = 10;
        public const int ShopSlots = 18;
        public const int CargoSlots = 6;
        /// <summary>The ship's Equipment page: the 9 x 4 page of 0.70 dlgShipGoods grid_Arms.</summary>
        public const int ShipEquipSlots = 36;
    }

    /// <summary>High-seas display speed and movement use different scales. The coordinate rate was measured from the
    /// position HUD over ten seconds of VCO footage (28.05 units at a displayed 13.2).</summary>
    public static class WorldMapSpeed
    {
        public const float CoordinateUnitsPerSpeedPoint = 0.2125f;
        public const float DefaultCruisePercent = 53.4f;

        public static float ToCoordinateSpeed(float displaySpeed) => displaySpeed * CoordinateUnitsPerSpeedPoint;
        public static float ToDisplaySpeed(float coordinateSpeed) => coordinateSpeed / CoordinateUnitsPerSpeedPoint;
    }

    public static class ProtocolConstants
    {
        /// <summary>The receiving client always sees itself as object 1.</summary>
        public const int SelfObjectId = 1;
        public const int FirstPlayerObjectId = 1000;
        public const uint SessionValue = 0x11111111;
        /// <summary>Handshake mode word that tells the client not to scramble the stream.</summary>
        public const uint NoObfuscation = 0x400;
        public const uint HandshakeEcho = 0x22222222;
        public const int CharacterSlots = 2;
        public const int CharacterSlotSize = 92;
        public const int CharacterNameLength = 16;
        public const int FreeGamePoints = -1;
        public const uint FreePlayDeadline = 2145830400;
        public const int RunAction = 14;
        public const int WalkAction = 12;
        public const float WalkSpeed = 1.6f;
        public const string AttackActionCode = "103";
        public const int AttackActionFallback = 6;
        public const int DefaultListPort = 3000;
        public const int DefaultGamePort = 3001;
        public const int LoginMessageSize = 86;
        public const int HandshakeMessageSize = 66;
    }
}
