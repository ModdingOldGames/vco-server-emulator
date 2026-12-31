namespace VoyageCentury.Core.Protocol;

public static class ProgressTables
{
    public static readonly TableDefinition SkillAdv = new(17, "SkillAdv",
    [
        new("Name", PropertyType.String),
        new("Level", PropertyType.U32),
    ]);

    public static readonly TableDefinition UniqueSkill = new(18, "UniqueSkill",
    [
        new("Name", PropertyType.String),
        new("Level", PropertyType.U32),
        new("Value", PropertyType.U32),
        new("Skill", PropertyType.String),
    ]);

    public static readonly TableDefinition TaskAccepted = new(19, "Task_Accepted",
    [
        new("Id", PropertyType.U32),
        new("State", PropertyType.U32),
        new("Date", PropertyType.String),
    ]);

    public static readonly TableDefinition TaskCompleted = new(20, "Task_Completed",
    [
        new("Id", PropertyType.U32),
        new("Date", PropertyType.String),
    ]);

    public static readonly TableDefinition TaskRecord = new(21, "Task_Record",
    [
        new("Id", PropertyType.U32),
        new("Type", PropertyType.U32),
        new("Reserved1", PropertyType.U32),
        new("Reserved2", PropertyType.U32),
        new("Total", PropertyType.U32),
        new("Amount", PropertyType.U32),
        new("Reserved3", PropertyType.U32),
        new("Target", PropertyType.String),
    ]);

    public static readonly TableDefinition RwList = new(22, "RW_LIST", SevenNumbers());

    public static readonly TableDefinition Memory = new(23, "Memory", SevenNumbers());

    public static readonly TableDefinition TaskFinding = new(24, "task_finding",
        [new("Name", PropertyType.String), new("Authenticated", PropertyType.U32)]);

    /// <summary>
    /// OpenVCO: the NPCs with a task for this player (ClientSession.QuestMarks): State 1 = the NPC offers the task now
    /// (ClientSession.QuestAvailable, the dialogue's own rule), 2 = an accepted task is ready to hand in to him. Find NPC
    /// marks these NPCs instead of guessing from its own data; the original client ignores the table. Option is the task's
    /// answer in the giver's dialogue: the autopilot takes a task by it, whatever language the titles are in.
    /// </summary>
    public static readonly TableDefinition QuestOffers = new(40, "Quest_Offers",
    [
        new("Npc", PropertyType.U32),
        new("Quest", PropertyType.U32),
        new("State", PropertyType.U32),
        new("Name", PropertyType.String),
        new("Option", PropertyType.U32),
    ]);

    /// <summary>
    /// OpenVCO: where the server shows the NPCs of the player's city group (ClientSession.NpcPlaces): id, scene, position,
    /// name and dialogue options, then the personal name and title players see (docs/npc-names.md; Name stays the 0.70 name
    /// the services are known by). Find NPC lists and walks to these instead of the client's own copy of the content, which
    /// can be older than the server's or missing; the original client ignores the table.
    /// </summary>
    public static readonly TableDefinition NpcPlaces = new(41, "Npc_Places",
    [
        new("Id", PropertyType.U32),
        new("Scene", PropertyType.U32),
        new("X", PropertyType.Float),
        new("Z", PropertyType.Float),
        new("Name", PropertyType.String),
        new("Options", PropertyType.String),
        new("PersonalName", PropertyType.String),
        new("Title", PropertyType.String),
        new("Company", PropertyType.String),
    ]);

    /// <summary>
    /// OpenVCO: how the room of ours the player is in stands for him (RoomDirectory): each state and its value, such as "gate"
    /// "open" or a story and its step. Only sent to clients that open rooms, after the scene and again on every change.
    /// </summary>
    public static readonly TableDefinition RoomStates = new(44, "Room_States",
    [
        new("Name", PropertyType.String),
        new("Value", PropertyType.String),
    ]);

    public static readonly TableDefinition[] All =
        [SkillAdv, UniqueSkill, TaskAccepted, TaskCompleted, TaskRecord, RwList, Memory, TaskFinding, QuestOffers, NpcPlaces];

    private static TableColumn[] SevenNumbers() =>
    [
        new("Id", PropertyType.U32),
        new("Text", PropertyType.U32),
        new("State", PropertyType.U32),
        new("Year", PropertyType.U32),
        new("Month", PropertyType.U32),
        new("Day", PropertyType.U32),
        new("Flag", PropertyType.U32),
    ];
}
