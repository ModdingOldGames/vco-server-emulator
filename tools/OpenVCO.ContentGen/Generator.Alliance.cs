namespace OpenVCO.ContentGen;

public sealed partial class Generator
{
    // Stable IDs used by the story steps in ClientSession.Alliance.
    private void AllianceContact(int id, string name, int sceneId, float offset)
    {
        var scene = _scenes[sceneId];
        bool pinned = PersonPin(sceneId, name, out var pin, out string label);
        var pos = pinned ? scene.Ground(pin.X, pin.Z, 0f) : scene.Ground(scene.SpawnX + offset, scene.SpawnZ + 3, scene.SpawnY);
        _npcs.Add(new NpcOut
        {
            Id = id, Name = name, Scene = sceneId, X = R2(pos.X), Y = R2(pos.Y), Z = R2(pos.Z),
            Model = Npc070Models[id % Npc070Models.Length], Role = "Quest",
            Greeting = "What news from the Adventurer Alliance?",
            Options = [new OptionOut { Action = "Quests", Text = "Adventurer Alliance tasks" }, new OptionOut { Action = "Bye", Text = "Goodbye" }],
            Source = pinned ? $"0.70 task.ini and 17173 Alliance stories name '{name}'; position: the 0.70 world pin map2/{sceneId}.ini {label} [high]; model [low]"
                : "0.70 task.ini and 17173 Alliance stories, model and position estimated. Tomeu in Seville [estimate]."
        });
    }

    private void ApplyAllianceDirectory()
    {
        AllianceContact(29500, "Ohitte", 1032999, -4);
        AllianceContact(29501, "Ramesses", 1032001, 4);
        AllianceContact(29502, "Icarus", 1011001, 4);
        AllianceContact(29503, "Tomeu", 1012002, 4);
        AllianceContact(29504, "Adventurer Alliance Master", 1509012, 4);
        // Later optional exchange already in the 0.70 data. The four pieces come from dig sites 93–96.
        if (_quests.FirstOrDefault(q => q.Id == 127 && q.Target == 28116) is { } costume)
        {
            costume.Giver = costume.Target;
            costume.RewardChoice = true;
            costume.RewardItems = [];
            foreach (string key in new[] { "HZ000051", "HZ000052" })
            {
                // icon: the 0.70 charm picture of the Crete Skeletal Clothes Charm (EspRes000198, 190162); the 0.70 data names
                // no icon for these two and 190101 is the cannonball placeholder [estimate]
                EnsureItem(key, 190162, 10000, "Badge", 10, 4,
                    "Costume Day, 0.70 namelist Great Adventurer Charm [variant, badge slot and protection estimated; charm icon 190162 estimated]", 9);
                _itemProps[key]["WearProp"] = "Badge";
                _itemProps[key]["ReduceSailorDamage"] = 10;
                costume.RewardItems.Add(new QuestItemOut { Name = key });
            }
            costume.Source = costume.Source.Split("; not offered:")[0] + "; art from dig sites 93-96, Great Adventurer Charm [estimated variant]";
        }
        foreach (string garment in new[] { "ZZB001690", "ZZB001774" })
            if (_itemProps.TryGetValue(garment, out var props))
            {
                props["ReduceSailorDamage"] = 15;
                _goodsSources[garment] = _goodsSources.GetValueOrDefault(garment) + "; adventuring garment, casualty reduction [estimated]";
            }
        var rows = ExplorationRows("alliance");
        var findings = _discoveries.ToDictionary(d => d.Id);
        var cities = _discoveries.Where(d => d.Route == "city").ToDictionary(d => d.Name);
        var quests = _quests.ToDictionary(q => q.Id);
        foreach (var row in rows)
        {
            int id = row.Int("task_id")!.Value;
            string group = id is 93208 or 93605 ? "mummies" : row["cn_shared"];
            var pay = group == "mummies" ? rows.Single(r => r.Int("task_id") == 93605)
                : group.Length == 0 ? row : rows.Single(r => r["cn_shared"] == group && r["igg_gate"].Length > 0);
            bool story = id >= 950000;
            if (!quests.TryGetValue(id, out var q))
            {
                if (!story) throw new InvalidDataException($"Missing Adventurer quest {id}");
                q = new QuestOut
                {
                    Id = id, Category = "Adventurer", Name = row["title"],
                    Giver = id switch { 950201 => 20545, 950301 => 20546, 950601 => 29500, 950901 => 29502, _ => throw new InvalidDataException() },
                    RewardTitle = id switch { 950201 => "IDName00006747", 950301 => "IDName00006751",
                        950601 => "IDName00006749", _ => "Savior from the Exploration Alliance" }
                };
                _quests.Add(q);
            }
            q.Prerequisites = id == 950301 ? [93208] : null;
            q.AllianceGroup = group.Length > 0 ? group : null;
            q.MoveRequired = int.TryParse(pay["igg_gate"].Split(' ').Last(), out int level) ? level :
                id switch { 93603 => 36, 94601 => 51, 94602 => 53, 94603 => 55, _ => 1 };
            q.Gold = pay.Int("igg_silver") ?? q.Gold;
            q.Experience = pay.Int("igg_maneuver") ?? q.Experience;
            q.Reputation = pay.Int("igg_rep") ?? (pay["igg_gate"].Length == 0 ? q.Reputation : 0);
            q.Amity = pay.Int("igg_amity") ?? (pay["igg_gate"].Length == 0 ? q.Amity : 0);
            q.Skill = "SHIP_MOVE";
            q.Source = $"0.70 task.ini {id}, exploration/alliance.csv, payment row {pay["task_id"]} " +
                (pay["igg_gate"].Length > 0 ? "(IGG / 17173)" : "[gate and rewards estimated]") +
                (group.Length > 0 ? $", shared completion: {group}" : "");
            q.Scene = null;
            q.Target = id switch { 93605 => 20205, 950601 => 20550, 950901 => 29504, _ => q.Giver };
            q.Done = "The Adventurer Alliance has verified your work.";
            q.OfferKey = q.DoneKey = null;
            if (q.Kind == "Deliver")
            {
                q.Target = 20058;
                q.TargetName = "London Port Adventurer Alliance Master";
                q.GiveItems = [AllianceArticle(4517)];
                q.Offer = "Take our exploration log to the Adventurer Alliance Master in London Port.";
            }
            else
            {
                q.Kind = "Discovery";
                if (group.EndsWith(" 1"))
                {
                    q.RaiderTier = group.StartsWith("tier 2") ? 2 : 3;
                    q.TargetName = q.RaiderTier == 2 ? "Multi Mast Raiding Ship" : "Fast Raiding Ship";
                    q.Offer = $"Return with a {q.TargetName} or a higher-tier raider.";
                }
                else if (story)
                {
                    q.Count = id switch { 950201 => 5, 950301 => 4, 950601 => 7, _ => 4 };
                    q.TargetName = q.Offer = id switch
                    {
                        950201 => "Investigate the bees with the Lemnos Adventurer Alliance Master.",
                        950301 => "Find Ramesses in Alexandria.",
                        950601 => "Discover Mount Fuji and report to Ohitte.",
                        _ => "Find Tomeu in Seville."
                    };
                }
                else
                {
                    var ids = pay["candidate_findings"].Split('|', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).Distinct().ToList();
                    if (group == "mummies") ids = [1000016, 1000017, 1000018, 1000019];
                    if (ids.Count == 0)
                    {
                        ids = id switch
                        {
                            93603 => [5000062], 94802 => [1000393, 1000395], 94803 => [1000372],
                            95102 => [1000377, 1000378], 95302 => [5000066], 95303 => [1000254],
                            95502 => [4000514], 95601 => [1000587], 95801 => [1000373],
                            _ => throw new InvalidDataException($"Missing finding {id}")
                        };
                        q.Source += "; inferred finding IDs [estimate]";
                    }
                    q.Findings = ids;
                    q.DiscoveryId = ids.Count == 1 ? ids[0] : null;
                    q.TargetName = string.Join(", ", ids.Select(i => findings[i].Name));
                    if (row["ports"].Length > 0) q.Ports = row["ports"].Split(' ').Select(n => cities[n].Id).ToList();
                    q.Count = ids.Count + (q.Ports?.Count ?? 0) + (id == 95103 ? 1 : 0);
                    q.Offer = (id switch { 95103 => "Speak to the Faial Alliance Master first. ", 93605 => "Report in Alexandria. ", _ => "" })
                        + $"Authenticate {q.TargetName}." + (q.Ports == null ? "" : $" Visit: {row["ports"]}.");
                }
            }
            q.Requires = id switch
            {
                93704 => [AllianceArticle(985, 10)],
                94203 => [AllianceArticle(967, 3), AllianceArticle(968, 3), AllianceArticle(969, 3), AllianceArticle(970)],
                94403 => [AllianceArticle(271, 20), AllianceArticle(273, 20)],
                950301 => [AllianceArticle(267, 10)],
                950601 => [AllianceArticle(977, 10)],
                _ => null
            };
            if (!story) q.Count += q.Requires?.Count ?? 0;
            if (pay["igg_bonus"].Length > 0)
            {
                q.RewardItems = AllianceBonus(pay["igg_bonus"]).Select(n => AllianceArticle(n)).ToList();
                q.Source += $"; {pay["igg_bonus"]} (article matching by name, generic drawing and glint map equivalents estimated)";
            }
        }
    }

    private QuestItemOut AllianceArticle(int number, int amount = 1)
    {
        string key = $"IDName{number:D8}";
        EnsureItem(key, 190101, 100, number is >= 4379 and <= 4387 ? "Chart" : "Task", 15, 1,
            "0.70 namelist, Adventurer Alliance task item [photo and value estimated]");
        return new QuestItemOut { Name = key, Amount = amount };
    }

    private static int[] AllianceBonus(string bonus) => bonus.Split(" + ").Last() switch
    {
        "Telescope" => [4798], "Pilot" => [4799],
        "Level 4 glint map" => [4382], "glint map" => [3660, 4381],
        "level 2 glint map" => [3794, 4380], "level 1 glint map" => [3791, 4379],
        "Africa Chart" => [4383], "East Africa Chart" => [4384], "Southwest Asia Chart" => [4385],
        "China Chart" => [4386], "East Asia Chart" => [4387],
        "Low-level Poison Recipe" => [3642], "Secondary Poison Recipe" => [3644],
        "High-level Poison Recipe" => [3646], "Secondary Incitantia Recipe" => [3662],
        "Battle Hat Drawing" => [3791], "Warrior Hat Drawing" => [3794],
        "Military Officer Hat Drawing" => [3797], "Cannoneer Hat Drawing" => [3801],
        "Giant Merchant Hat Drawing" => [3802], "Common Soldier Hat Drawing" => [3803],
        "Magnate Hat Drawing" => [3805], "Hero Hat Drawing" => [3806],
        "Royal Knight Helmet Drawing" => [3809], "Temple Knight Helmet Drawing" => [3812],
        "Trader Hat Drawing" => [3814], "Battle King Helmet Drawing" => [3815],
        "Economist Hat Drawing" => [3817], "Ares Helmet Drawing" => [3818], "Financier Hat Drawing" => [3820],
        _ => throw new InvalidDataException(bonus)
    };
}
