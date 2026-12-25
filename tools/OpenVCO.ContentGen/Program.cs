namespace OpenVCO.ContentGen;

/// <summary>
/// Extracts world content facts from the original 2007 client install into versioned JSON under data/game/generated,
/// and turns downloaded fan sources into fact tables under data/game/fan. See docs/content-sources.md.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Usage();
            return 1;
        }
        try
        {
            switch (args[0])
            {
                case "generate":
                {
                    string client = Option(args, "--client") ?? Environment.GetEnvironmentVariable("VCO_CLIENT_PATH")
                        ?? throw new ArgumentException("--client <install folder> is required");
                    string root = Option(args, "--repo") ?? FindRepository();
                    // 0.70 (primary) -> data/game/generated, beta 1.21 -> data/game/generated-121 (OpenVCO.Formats.ClientVersion).
                    string version = OpenVCO.Formats.ClientVersion.Parse(Option(args, "--version")) ?? OpenVCO.Formats.ClientVersion.Detect(client) ?? OpenVCO.Formats.ClientVersion.Default;
                    string output = Option(args, "--out") ?? Path.Combine(root, "data", "game", OpenVCO.Formats.ClientVersion.GeneratedFolderName(version));
                    Console.WriteLine($"client {client} (version {version}) -> {output}");
                    GeneratedHeader.DefaultClient = version == OpenVCO.Formats.ClientVersion.V121
                        ? "Voyage Century Online beta 1.21 (2007)" : "Voyage Century Online 0.70 (Sept 2009)";
                    string fan = Option(args, "--fan") ?? Path.Combine(root, "data", "game", "fan");
                    string game = Option(args, "--game") ?? Path.Combine(root, "data", "game");
                    if (PublishedTables.MissingInputs(root) is { Count: > 0 } absent) throw new FileNotFoundException("input tables are missing: " + string.Join(", ", absent));
                    HiddenCells.Use(client);
                    new Generator(client, game, fan, output).Run();
                    if (version != OpenVCO.Formats.ClientVersion.V121) I18nTables.Generate(client, root, output);
                    if (args.Contains("--check") && PublishedTables.Differences(root, output) is { Count: > 0 } differences)
                        throw new FormatException("the generated content is not the one of the working repository:\n" + string.Join('\n', differences));
                    return 0;
                }
                case "publish-research":
                {
                    string root = Option(args, "--repo") ?? FindRepository();
                    return PublishedTables.Publish(Client(args), root, Option(args, "--out") ?? throw new ArgumentException("--out <folder> is required"),
                        File.ReadAllLines(Option(args, "--files") ?? throw new ArgumentException("--files <list of the tracked files> is required")));
                }
                case "publish-i18n":
                {
                    string root = Option(args, "--repo") ?? FindRepository();
                    var lost = I18nTables.Publish(Client(args), root, Path.Combine(root, "data", "game", "generated"),
                        Option(args, "--out") ?? throw new ArgumentException("--out <folder> is required"), Option(args, "--baseline"));
                    // a translation that does not reach the players stops the release (docs/i18n.md, "Published tables")
                    return lost.Values.Sum(l => l.Count) <= int.Parse(Option(args, "--allow-lost") ?? "0") ? 0 : 1;
                }
                case "audit-text":
                    return TextAudit.Run(Client(args), Option(args, "--baseline"), args.Skip(1).Where((a, i) => !a.StartsWith("--") && !args[i].StartsWith("--")));
                case "fan-gamefaqs" when args.Length >= 3:
                    FanSources.ParseGameFaqs(args[1], args[2]);
                    return 0;
                case "fan-fandom-tasks" when args.Length >= 3:
                    FanTasks.ParseMerchantTasks(args[1], args[2]);
                    return 0;
                case "fan-fandom-goods" when args.Length >= 3:
                    FanSources.ParseFandomGoods(args[1], args[2]);
                    return 0;
                default:
                    Usage();
                    return 1;
            }
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or FormatException)
        {
            Console.Error.WriteLine("error: " + exception.Message);
            return 2;
        }
    }

    private static string Client(string[] args) => Option(args, "--client") ?? Environment.GetEnvironmentVariable("VCO_CLIENT_PATH")
        ?? throw new ArgumentException("--client <install folder> is required");

    private static void Usage()
    {
        Console.Error.WriteLine("usage:");
        Console.Error.WriteLine("  OpenVCO.ContentGen generate --client <voyage folder> [--repo <repo>] [--out <dir>] [--fan <dir>] [--game <dir>] [--version 0.70|1.21]");
        Console.Error.WriteLine("  OpenVCO.ContentGen publish-i18n --client <voyage folder> --out <dir> [--allow-lost <n>]   (data/i18n without the original sentences; fails when a translation is lost)");
        Console.Error.WriteLine("  OpenVCO.ContentGen audit-text --client <voyage folder> [--baseline <dir>] <dir> ...   (original sentences in files)");
        Console.Error.WriteLine("    default --out: data/game/generated for the 0.70 client, data/game/generated-121 for beta 1.21");
        Console.Error.WriteLine("  OpenVCO.ContentGen fan-gamefaqs <faq.txt> <out.json>        (VKen85 GameFAQs FAQ, plain text)");
        Console.Error.WriteLine("  OpenVCO.ContentGen fan-fandom-goods <wikitext.json> <out.json>  (MediaWiki parse API output)");
        Console.Error.WriteLine("  OpenVCO.ContentGen fan-fandom-tasks <wikitext|json> <out.json>  (wiki \"Merchant Tasks\")");
    }

    private static string? Option(string[] args, string name)
    {
        int at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
    }

    private static string FindRepository()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "VoyageCentury.sln"))) return dir.FullName;
        throw new ArgumentException("repository root not found; pass --repo");
    }
}
