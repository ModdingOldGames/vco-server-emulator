using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    public const int GuildMenuOption = 200;
    public const int GuildCreateOption = 201;
    public const int GuildJoinOption = 202;
    /// <summary>Guild Manager: give 10,000 / 100,000 / 1,000,000 silver to the guild fund, hand in a commercialization task.</summary>
    public const int GuildDonateOption = 203;
    public const int GuildTaskOption = 206;
    private static readonly int[] GuildDonations = [10_000, 100_000, 1_000_000];
    public const int GuildLastOption = 239;

    public bool GuildFounding { get; internal set; }

    /// <summary>The Guild Manager whose founding window is open.</summary>
    internal int GuildFoundingNpc { get; set; }

    public bool GuildEntered { get; private set; }

    public Guild? Guild => GuildDirectory.Of(Context, Name);

    public void EnterWorldGuild()
    {
        GuildEntered = true;
        GuildDirectory.Enter(this);
        if (Guild != null) GuildDirectory.RefreshLater(this, 3000);
    }

    public void LeaveWorldGuild()
    {
        GuildFounding = false;
        if (!GuildEntered) return;
        GuildEntered = false;
        GuildDirectory.Leave(this);
    }

    public bool HandleGuildOption(int target, int option)
    {
        if (option is < GuildMenuOption or > GuildLastOption) return false;
        switch (option)
        {
            case GuildCreateOption:
                GuildDirectory.OfferCreation(this, target);
                break;
            case GuildJoinOption:
                if (Guild is { } joined) GuildSay(target, $"You already belong to the guild {joined.Name}.");
                else GuildDirectory.ShowAll(this);
                break;
            case >= GuildDonateOption and < GuildTaskOption when option - GuildDonateOption < GuildDonations.Length:
                GuildSay(target, GuildProgress.Donate(this, GuildDonations[option - GuildDonateOption]));
                break;
            case GuildTaskOption:
                GuildSay(target, GuildProgress.HandInTask(this));
                break;
            default:
                ShowGuildMenu(target);
                break;
        }
        return true;
    }

    public void ApplyGuild(Guild? guild, GuildMember? member)
    {
        string name = guild != null && member != null ? guild.Name : "";
        Character.Guild = name;
        SetGuildProperty("ConsName", name, true);
        SetGuildProperty("ConsFlag", name.Length > 0 ? guild!.Flag : 0, true);
        SetGuildProperty("ConsDuty", member?.Duty ?? 0, false);
        SetGuildProperty("ConsDept", member?.Department ?? "", false);
    }

    public void GuildSay(int target, string text)
        => Send(NpcMenuPacket(target,
        [
            (DialogueEntry.Text, 0, text),
            (DialogueEntry.Option, GuildMenuOption, "Back"),
            (DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"),
        ]), "(guild dialogue)");

    /// <summary>The Guild Manager's page still on the screen after a founding offers what a member can do; one closed in the meantime stays closed.</summary>
    internal void ShowGuildAfterFounding()
    {
        if (GuildFoundingNpc != 0 && TalkingTo == GuildFoundingNpc) ShowGuildMenu(GuildFoundingNpc);
        GuildFoundingNpc = 0;
    }

    private void ShowGuildMenu(int target)
    {
        var entries = new List<(DialogueEntry, int, string)>();
        Guild? guild = Guild;
        GuildMember? self = guild?.Member(Name);
        if (guild != null && self != null)
        {
            // one entry per sentence group: glued together the guild's name in the middle kept every language in English
            entries.Add((DialogueEntry.Text, 0, $"You serve the guild {guild.Name} as {GuildDuty.Name(self.Duty)}. It has {guild.Members.Count} of {guild.MemberLimit} members."));
            entries.Add((DialogueEntry.Text, 0, GuildProgress.Status(Context, guild)));
            entries.Add((DialogueEntry.Text, 0, "Commercialization tasks (metals or timbers of one level) raise it."));
            for (int i = 0; i < GuildDonations.Length; i++)
                if (Money >= GuildDonations[i]) entries.Add((DialogueEntry.Option, GuildDonateOption + i, $"Give {GuildDonations[i]:N0} silver to the guild fund"));
            if (GuildProgress.BestTask(this) is { } task)
                entries.Add((DialogueEntry.Option, GuildTaskOption, $"Hand in a commercialization task ({task.Count} {Context.Data.NameOf(task.Item)})"));
        }
        else
        {
            Data.GuildRules rules = Rule.Guild;
            entries.Add((DialogueEntry.Text, 0, $"Founding a guild needs a skill of Level {rules.FounderSkillLevel}, {rules.CreationFee:N0} silver coins"
                + (rules.RequireSupporters ? $" and a team of {rules.Supporters} supporters led by you" : "")
                + ". You can also apply to an existing guild."));
            if (rules.RequireSupporters)
                entries.Add((DialogueEntry.Text, 0, "A supporter belongs to no guild. A bot whose guild has only bots in it may sign as well. Bots without a guild join yours at once."));
            entries.Add((DialogueEntry.Option, GuildCreateOption, $"Found a guild ({rules.CreationFee:N0} silver)"));
            entries.Add((DialogueEntry.Option, GuildJoinOption, "Join a guild"));
        }
        entries.Add((DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"));
        Send(NpcMenuPacket(target, entries), "(guild dialogue)");
    }

    private void SetGuildProperty(string name, object value, bool visibleToOthers)
    {
        if (!PropertyTable.Has(name)) return;
        if (Properties.TryGetValue(name, out object? current) && Equals(current, value)) return;
        SetProperty(name, value, visibleToOthers);
    }
}
