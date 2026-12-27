using System.Text.Json;

namespace OpenVCO.ContentGen;

/// <summary>
/// The articles of the companies' quests (data/game/company-articles.json, docs/design/company-quests-facts.md): what a story
/// hands from one person to the next, the coats of ranks 1 to 9 and the three hats (ranks 1, 4 and 10). Server-only articles (OVR4xx). A coat's values are the
/// table's; its skill and level are the rank's of companies.json, so that one number is written in one place. Its look is
/// item-looks.json, with a 0.70 body for an original client. No shop sells them.
/// </summary>
public sealed partial class Generator
{
    private sealed class CompanyArticleTable
    {
        public Dictionary<string, CompanyArticle> Articles { get; set; } = new();
    }

    private sealed class CompanyArticle
    {
        public string Name { get; set; } = "";
        /// <summary>The 0.70 picture of an article that is no outfit: a letter, a book, a chest. 0 would be no picture.</summary>
        public int Photo { get; set; }
        public bool Outfit { get; set; }
        /// <summary>A hat of this company; its rank gives the skill and the level, like a coat's.</summary>
        public string Hat { get; set; } = "";
        public int Rank { get; set; }
        public int Defence { get; set; }
        public int Health { get; set; }
        public int Sp { get; set; }
    }

    private sealed class CompanyTable
    {
        public List<CompanyRanks> Companies { get; set; } = new();
    }

    private sealed class CompanyRanks
    {
        public string Key { get; set; } = "";
        public string MainSkill { get; set; } = "";
        public List<CompanyRankRow> Ranks { get; set; } = new();
    }

    private sealed class CompanyRankRow
    {
        public int Main { get; set; }
    }

    /// <summary>First key of each company's coats, and the 0.70 bodies (man, woman) and picture an original client gets.</summary>
    private static readonly (int First, string Company, int Body, int BodyF, int Photo)[] CompanyCoats =
    [
        (411, "eic", 3403093, 3403094, 210341), (421, "astrolabe", 3401013, 3401014, 210341), (431, "blackpennant", 3403219, 3403226, 210341),
    ];

    private const string CompanySource = "OpenVCO content (the companies' quests): company-articles.json [written]";

    private void ApplyCompanyArticles()
    {
        string path = Path.Combine(_gameFolder, "company-articles.json"), companies = Path.Combine(_gameFolder, "companies.json");
        if (!File.Exists(path) || !File.Exists(companies)) return;
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var table = JsonSerializer.Deserialize<CompanyArticleTable>(File.ReadAllText(path), options) ?? new();
        var ranks = JsonSerializer.Deserialize<CompanyTable>(File.ReadAllText(companies), options) ?? new();
        int coats = 0, hats = 0;
        foreach ((string key, CompanyArticle article) in table.Articles)
        {
            if (KnownItem(key)) { _notes.Add($"companies: article {key} already exists, kept"); continue; }
            _extraStrings[key] = article.Name;
            if (article.Hat.Length > 0) { CompanyHat(key, article, ranks); hats++; continue; }
            if (!article.Outfit) { EnsureItem(key, article.Photo, 1, "Task", 13, 1, CompanySource); continue; }
            int number = int.Parse(key.AsSpan(3));
            var cut = CompanyCoats.First(c => number >= c.First && number < c.First + 10);
            CompanyRanks company = ranks.Companies.First(c => c.Key == cut.Company);
            int level = company.Ranks[article.Rank - 1].Main;
            _goods[key] = new GoodsOut { Photo = cut.Photo, Price = 0 };
            _goodsSources[key] = $"{CompanySource}; rank {article.Rank} of {cut.Company}, about 5 % under the best clothes of that level [design]; no trader pays for it";
            var props = new Dictionary<string, object>
            {
                ["Kind"] = 3, ["ItemType"] = 10, ["GoodsType"] = "Clothes", ["Weight"] = 2, ["Level"] = article.Rank, ["DFG"] = 1500, ["DFGMax"] = 1500,
                ["AddDF"] = article.Defence, ["NeedSkill"] = company.MainSkill, ["NeedSkillLevel"] = level,
                ["WearProp"] = "BodyType", ["WearModel"] = cut.Body, ["WearModelF"] = cut.BodyF,
            };
            if (article.Health > 0) props["AddMaxHP"] = article.Health;
            if (article.Sp > 0) props["AddMaxSP"] = article.Sp;
            _itemProps[key] = props;
            coats++;
        }
        _notes.Add($"companies: {table.Articles.Count} article(s), {coats} coat(s), {hats} hat(s)");
    }

    /// <summary>A company hat. An original client gets the 0.70 hat 4000196 and its picture.</summary>
    private void CompanyHat(string key, CompanyArticle article, CompanyTable ranks)
    {
        CompanyRanks company = ranks.Companies.First(c => c.Key == article.Hat);
        _goods[key] = new GoodsOut { Photo = 191867, Price = 0 };
        _goodsSources[key] = $"{CompanySource}; rank {article.Rank} of {company.Key}, a little under the shops' hats of that level [design]; no trader pays for it";
        _itemProps[key] = new Dictionary<string, object>
        {
            ["Kind"] = 4, ["ItemType"] = 10, ["GoodsType"] = "Hat", ["Weight"] = 1, ["Level"] = article.Rank, ["DFG"] = 1500, ["DFGMax"] = 1500,
            ["AddDF"] = article.Defence, ["NeedSkill"] = company.MainSkill, ["NeedSkillLevel"] = company.Ranks[article.Rank - 1].Main,
            ["WearProp"] = "Hat", ["WearModel"] = 4000196, ["WearModelF"] = 4000196, ["AddMaxHP"] = article.Health, ["AddMaxSP"] = article.Sp,
        };
    }
}
