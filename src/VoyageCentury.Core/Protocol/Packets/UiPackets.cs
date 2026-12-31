namespace VoyageCentury.Core.Protocol.Packets;

public static class UiPackets
{
    public const char Blank = ScriptText.Blank;
    public const char FieldSeparator = ScriptText.FieldSeparator;

    public static string Token(string text) => ScriptText.Token(text);

    public static string Line(string text) => ScriptText.Line(text);

    private static string Command(string command) => Line(command).Replace("%", "").Trim();

    public static byte[] Custom(string text, int objectId = 0) => ChatPackets.Script(objectId, text);

    public static byte[] MessageBox(string text) => Custom("MBox " + Line(text));

    public static byte[] QuestionBox(string text, string yesCommand)
        => Custom($"QBox {Token(text)} {Command(yesCommand)}");

    public static byte[] ShowQuestionBox(string text, string yesCommand, string noCommand = "")
        => Custom($"ShowQBox {Line(text)}{FieldSeparator}{Command(yesCommand)}{FieldSeparator}{Command(noCommand)}");

    public static byte[] InputBox(string command, string title, string info)
        => Custom($"IBox {Token(Command(command))} {Token(title)} {Token(info)}");

    public static byte[] NumberInputBox(int first, int second, string textA, string textB, string textC, string rest)
        => Custom($"NIBox {first} {second} {Token(textA)} {Token(textB)} {Token(textC)} {Command(rest)}");

    /// <param name="noFirst">A second word tells the client that No is the default answer.</param>
    public static byte[] Request(string text, bool noFirst = false) => Custom("Request " + Token(text) + (noFirst ? " No" : ""));

    public static byte[] ShowRequest(int requesterObjectId, string text, string kind)
        => Custom($"ShowRequest {Token(text)} {Token(kind)}", requesterObjectId);

    public static byte[] ShowRequestEx(int flags, string motive, string text, string name = "-", string extra = "-")
        => Custom($"ShowRequestEx {flags} {Token(motive)} {Token(text)} {Token(name)} {Token(extra)}");

    public static byte[] TopText(int objectId, int number, string first, string second)
        => Custom($"TopText {number} {Token(first)} {Token(second)}", objectId);

    public static byte[] PlaySound(string name) => Custom("PlaySound " + Token(name));

    /// <summary>A discovery (0.70 wn_3dwnd message handler "Found" [RE, behaviour only]): "Found finding_animal 1" plays SE3010,
    /// queues the category's blinking icon (control.ini Other_00000402_...) in the HUD notice row and keeps the finding_*.ini
    /// entry for the card (dlgFinding) the icon opens.</summary>
    public static byte[] Found(string catalogue, int section) => Custom($"Found {Token(catalogue)} {section}");

    public static byte[] DiscoveryGlint(int scene, int id, float x, float z)
        => Custom(FormattableString.Invariant($"DiscoveryGlint {scene} {id} {x:F2} {z:F2}"));

    public static byte[] ClearDiscoveryGlint(int id) => Custom($"DiscoveryGlintClear {id}");

    public static byte[] BeginDiscoveryExpedition(int scene, float x, float z, float landX, float landZ, int seconds)
        => Custom(FormattableString.Invariant($"DiscoveryExpedition {scene} {x:F2} {z:F2} {landX:F2} {landZ:F2} {seconds}"));

    public static byte[] EndDiscoveryExpedition() => Custom("DiscoveryExpeditionEnd");

    public static byte[] CloseMenu() => Custom("CloseMenu");

    public static byte[] Freeze(int first, int second, int time) => Custom($"freeze {first} {second} {time}");

    public static byte[] Unfreeze(int first, int second) => Custom($"_freeze {first} {second}");

    public static byte[] CanLeaveGroup(LeaveGroupState state) => Custom($"CanLeaveGroup {(int)state}");

    public static byte[] LogoutTimer(int seconds) => Custom($"LogoutTimer {Math.Max(1, seconds)}");

    public static byte[] LogoutOk() => Custom("LogoutOK");

    public static byte[] LogoutCancel() => Custom("LogoutCancel");

    public static byte[] UpdatePlayerInfo(string name, int photo, string rank, string totalSkillLevel, string nationality,
        string profession = "", int workLevel = 0, int achievements = 0)
        // Keep the original five fields in order for older clients.
        => Custom($"UpdatePlayerInfo {Token(name)} {photo} {Token(rank)} {Token(totalSkillLevel)} {Token(nationality)} {Token(profession)} {workLevel} {achievements}");

    /// <summary>To a bot only: somebody near it, or itself, reached a big achievement.</summary>
    public static byte[] BigDeed(string who, string achievement) => Custom($"BigDeed {Token(who)} {Token(achievement)}");

    public static byte[] ChannelChat(ChatChannel channel, string sender, string title, string text)
        => Custom($"c {(int)channel} {Token(sender)} {Token(title)} {Line(text)}");

    public static byte[] WhisperEcho(string receiver, string text)
        => Custom($"c 0 {Token(receiver)} {Line(text)}");
}
