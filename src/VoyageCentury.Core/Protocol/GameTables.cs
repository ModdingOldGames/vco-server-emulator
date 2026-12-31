namespace VoyageCentury.Core.Protocol;

public static class GameTables
{
    public static readonly TableDefinition Skill = new(27, "Skill",
    [
        new("Name", PropertyType.String),
        new("Level", PropertyType.U32),
        new("Exp", PropertyType.String),
        new("ExpMax", PropertyType.String),
        new("Point", PropertyType.U32),
    ]);

    public static readonly TableDefinition Shortcut = new(28, "Shortcut",
    [
        new("Index", PropertyType.U16),
        new("Kind", PropertyType.U32),
        new("Name", PropertyType.String),
        new("Photo", PropertyType.U32), // ours: the picture of an article none is left of (0 for a skill or a command)
    ]);

    public static readonly TableDefinition Friends = new(29, "Friends",
    [
        new("Name", PropertyType.String),
        new("State", PropertyType.U32),
    ]);

    public static readonly TableDefinition Blacklist = new(30, "Blacklist", [new("Name", PropertyType.String)]);

    public static readonly TableDefinition TitleList = new(25, "TitleList", [new("Name", PropertyType.String)]);

    public static readonly TableDefinition Team = new(26, "Team",
    [
        new("Name", PropertyType.String),
        new("Photo", PropertyType.U32),
        new("Id", PropertyType.String),
    ]);

    /// <summary>Amity with each nation (Society tab "Amity with other countries", 0.70 list textgridRoleCity); Value is
    /// text because amity can be negative.</summary>
    public static readonly TableDefinition CountryAmity = new(33, "CountryAmity",
    [
        new("Name", PropertyType.String),
        new("Value", PropertyType.String),
    ]);

    public static readonly TableDefinition[] All = [Skill, Shortcut, Friends, Blacklist, TitleList, Team, CountryAmity];
}
