namespace OpenVCO.ContentGen;

/// <summary>
/// Three hunting quests that took hours of waiting (owner's decision 2026-12-26; docs/content-sources.md "Slow hunting quests"):
/// 63501 gets ordinary Stinky Mummies on the Pyramid's Top Level where BBO has them, 122 ordinary Poison Dart Goblins beside the
/// strong one, and 60701 the head of Anubis for everybody of the party who still needs it. The rare mummy, the strong goblin and
/// Anubis keep their values, spoils, respawn and limit.
/// </summary>
public sealed partial class Generator
{
    /// <summary>Ids of the ordinary monsters placed for a quest: they share their scene's respawn factor (FillEmptyGround070).</summary>
    private readonly HashSet<int> _questMonsters = new();

    private void AddQuestMonsters070()
    {
        const string owner = "[owner 2026-12-26]";
        // The mummies' trophy at the same 60 % as the three other kinds; none of the rare one's weapons.
        const string wraps = "quest:Stinky Mummy";
        _lootTables[wraps] = new List<LootOut> { new() { Item = "IDName00000983", Amount = 1, ChancePercent = 60 } };
        AddOrdinary(1032022, "Stinky Mummy", "Dry Mummy", 3204001, wraps, 4, 5.8f, 60.6f, 0f, "quest 63501: first of BBO's two spots on this floor (bbo_atlas_spawn_regions_070.csv), values and spoils of the other mummies here " + owner);
        AddOrdinary(1032022, "Stinky Mummy", "Dry Mummy", 3204001, wraps, 3, 5.5f, -35.8f, 0f, "quest 63501: second of BBO's two spots on this floor (bbo_atlas_spawn_regions_070.csv), values and spoils of the other mummies here " + owner);
        if (_monsters.FirstOrDefault(m => m.Scene == 1047999 && m.Name == "Poison Dart Goblin" && m.Tier > 0) is { } strong)
            AddOrdinary(1047999, "Poison Dart Goblin", "Dart Goblin", strong.Model, null, 4, strong.X, strong.Z, 14f, "quest 122: ordinary ones beside the strong one, values of the Dart Goblin of the same level, its own poison " + owner, strong.PoisonLevel);
        else _notes.Add("quest monsters: no strong Poison Dart Goblin in 1047999");

        if (_quests.FirstOrDefault(q => q.Id == 60701) is not { } anubis) { _notes.Add("quest monsters: no quest 60701"); return; }
        anubis.Drops = new List<QuestDropOut> { new() { Item = "IDName00000984", Monster = "Anubis", ChancePercent = 100 } };
        anubis.Source += "; the head always drops for each of the party who has the task and still needs it (30 % otherwise, one Anubis an hour) " + owner;
    }

    /// <summary>A group of ordinary monsters of one name around a point (at least <paramref name="away"/> metres from it and 10 from any other monster).</summary>
    private void AddOrdinary(int scene, string name, string like, int model, string? loot, int count, float x, float z, float away, string why, int? poison = null)
    {
        MonsterOut? template = _monsters.Where(m => m.Scene == scene && m.Name == like && !Untouchable(m)).MinBy(m => m.Id);
        if (template == null || GroundOf(scene) is not { } ground) { _notes.Add($"quest monsters: no {like} or no walk grid in {scene}"); return; }
        List<MonsterOut> here = _monsters.Where(m => m.Scene == scene).ToList();
        List<(float X, float Y, float Z)> best = new();
        for (int ring = 0; ring <= 12 && best.Count < count; ring++)
            for (int turn = 0; turn < (ring == 0 && away == 0f ? 1 : 16) && best.Count < count; turn++)
            {
                double angle = turn * Math.PI / 8;
                float r = away + ring * 2f;
                List<(float X, float Y, float Z)> places = MonsterGroups.Members(ground, x + r * (float)Math.Cos(angle), z + r * (float)Math.Sin(angle), count, 6f, 2.6f, ClearanceOf(model), 0);
                if (places.Any(p => here.Any(m => MathF.Sqrt((m.X - p.X) * (m.X - p.X) + (m.Z - p.Z) * (m.Z - p.Z)) < 10f))) continue;
                // beside means within reach: no wall or cliff between them and the monster they join (SpawnAudit "CutOffFromPack")
                if (away > 0f && places.Any(p => ground.WalkDistance(x, z, p.X, p.Z, 60f) is not float walk || walk > 1.3f * MathF.Sqrt((x - p.X) * (x - p.X) + (z - p.Z) * (z - p.Z)) + 3f)) continue;
                if (places.Count > best.Count) best = places;
            }
        int id = _monsters.Max(m => m.Id) + 1;
        foreach ((float px, float py, float pz) in best)
        {
            MonsterOut copy = CloneMonster(template);
            (copy.Id, copy.Name, copy.Model, copy.X, copy.Y, copy.Z) = (id++, name, model, R2(px), R2(py), R2(pz));
            copy.Further = true;
            if (loot != null) copy.Loot = loot;
            if (poison != null) copy.PoisonLevel = poison;
            copy.Source = $"{why}; its values: {template.Source}";
            _monsters.Add(copy);
            _questMonsters.Add(copy.Id);
        }
        _notes.Add($"quest monsters: {best.Count} of {count} {name} in {scene} near {x:0},{z:0}");
    }
}
