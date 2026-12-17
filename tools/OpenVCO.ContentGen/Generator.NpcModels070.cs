using OpenVCO.Formats.Actors;

namespace OpenVCO.ContentGen;

/// <summary>
/// NPC 3D models keyed by the dialogue portrait (docs/research/bbo-wiki-crossref-npc-models.md). The 0.70 client has no NPC
/// table (the server sent each NPC's model), so every model the generator picked was a guess: the hand-made Athens NPC of
/// the same role, or a rotation over eight people. The game shows the portrait of the model it draws
/// (interface/icon/&lt;model&gt;.tga, NpcPortraits), so a portrait seen in a dialogue names the model. The BBO-Wiki survey
/// (2026-12, 87 zones) saved dialogue screenshots; research-070/bbo/npc_portraits_bbo.csv lists the portrait each one shows,
/// matched pixel for pixel against the 0.70 icons (the BBO and 0.70 people icons are identical). Era rule: the 0.70 client
/// first, BBO only for what 0.70 leaves open, which here is every NPC model.
/// </summary>
public sealed partial class Generator
{
    /// <summary>Our role names and the names BBO shows for the same service.</summary>
    private static readonly Dictionary<string, string[]> PortraitRoleAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Weapon Store"] = new[] { "Weaponsmith", "Blacksmith" },
        ["Blacksmith"] = new[] { "Blacksmith", "Weaponsmith" },
        ["Items Store"] = new[] { "Item Seller", "Alchemist" },
        ["Alchemist"] = new[] { "Alchemist", "Item Seller" },
        ["Tavern Keeper"] = new[] { "Tavern Boss" },
        ["Missionary"] = new[] { "Missionary", "Priest" },
        ["Priest"] = new[] { "Priest", "Missionary" },
    };

    /// <summary>Least model-set overlap (Jaccard) between two ports for the "same look as" fallback.</summary>
    private const double PortraitFamilyOverlap = 0.2;

    private sealed record PortraitSighting(string Zone, int Scene, string Place, string Npc, int Portrait, int Count, string Evidence);

    private void ApplyNpcPortraitModels070()
    {
        string path = Path.Combine(_gameFolder, "research-070", "bbo", "npc_portraits_bbo.csv");
        if (!File.Exists(path))
        {
            _notes.Add("NPC portraits: " + path + " missing; NPC models stay as they are");
            return;
        }
        NpcPortraits table = NpcPortraits.Load(_client.Resources);
        var sightings = new List<PortraitSighting>();
        foreach (ItemCsv.Row row in ItemCsv.Read(path))
        {
            int scene = row.Int("scene") ?? 0;
            string place = scene != 0 && _scenes.TryGetValue(scene, out SceneInfo? info) ? info.Place : "";
            sightings.Add(new PortraitSighting(row["zone"], scene, place, row["npc"], row.Int("portrait") ?? 0, row.Int("sightings") ?? 1, row["evidence"]));
        }
        var looks = sightings.Where(s => s.Place.Length > 0).GroupBy(s => s.Place).ToDictionary(g => g.Key, g => g.Select(s => s.Portrait).ToHashSet());
        static string Key(string name) => new string(name.Where(char.IsLetter).Select(char.ToLowerInvariant).ToArray());

        int confirmed = 0, changed = 0, kept = 0, photos = 0;
        var how = new Dictionary<string, int>();
        foreach (NpcOut npc in _npcs)
        {
            string place = PlaceOfScene(npc.Scene);
            bool service = Roles.ContainsKey(npc.Role);
            // "Aiolia, King of Athens" is the "Aiolia" of the survey; "Verne (Profession Mentor)" is matched whole first
            string shortName = npc.Name.Split(',', '(')[0];
            var names = new[] { npc.Name, shortName }.Concat(PortraitRoleAliases.GetValueOrDefault(service ? npc.Role : npc.Name, Array.Empty<string>()))
                .Select(Key).Distinct().ToList();
            PortraitSighting? seen = null;
            string why = "";
            foreach (string name in names)
                if ((seen = sightings.FirstOrDefault(s => s.Scene == npc.Scene && Key(s.Npc) == name)) != null) { why = "scene"; break; }
            if (seen == null && place.Length > 0)
                foreach (string name in names)
                    if ((seen = sightings.FirstOrDefault(s => s.Place == place && Key(s.Npc) == name)) != null) { why = "port"; break; }
            if (seen == null && !service)
            {
                // a named person seen elsewhere (story people wander between ports): one portrait for every sighting
                var same = sightings.Where(s => Key(s.Npc) == Key(npc.Name)).ToList();
                if (same.Count > 0 && same.Select(s => s.Portrait).Distinct().Count() == 1) { seen = same[0]; why = "person"; }
            }
            int portrait = seen?.Portrait ?? 0;
            string source = "";
            if (seen != null)
                source = $"BBO-Wiki dialogue portrait {portrait} of '{seen.Npc}' in {seen.Zone}" + (why == "scene" ? "" : why == "port" ? " (same port)" : " (same person)") + " [medium]";
            else if (service && looks.TryGetValue(place, out HashSet<int>? mine))
            {
                // the service nobody surveyed here: the portrait this role has in the surveyed ports that look most like this one
                var best = sightings.Where(s => s.Place.Length > 0 && s.Place != place && names.Contains(Key(s.Npc)))
                    .Select(s =>
                    {
                        HashSet<int> other = looks[s.Place];
                        int both = mine.Count(other.Contains);
                        return (Sighting: s, Overlap: (double)both / (mine.Count + other.Count - both));
                    })
                    .GroupBy(x => x.Sighting.Portrait)
                    .Select(g => (Portrait: g.Key, Overlap: g.Max(x => x.Overlap), Ports: g.Count(), Like: g.OrderByDescending(x => x.Overlap).First().Sighting))
                    .OrderByDescending(x => x.Overlap).ThenByDescending(x => x.Ports).FirstOrDefault();
                if (best.Like != null && best.Overlap >= PortraitFamilyOverlap)
                {
                    portrait = best.Portrait;
                    why = "family";
                    source = $"not surveyed here: portrait {portrait} of the {best.Like.Npc} in {best.Like.Zone}, the surveyed port whose NPCs look most like {place}'s ({best.Overlap:0.00} overlap) [low]";
                }
            }
            int model = portrait != 0 ? table.ModelOf(portrait) : 0;
            if (model == 0)
            {
                kept++;
                how["kept"] = how.GetValueOrDefault("kept") + 1;
            }
            else
            {
                if (model == npc.Model) confirmed++;
                else changed++;
                how[why] = how.GetValueOrDefault(why) + 1;
                npc.Source = npc.Source.Replace("; model of the Athens NPC with this role [medium]", "", StringComparison.Ordinal)
                    + $"; model {model}: {source}" + (model == npc.Model ? "" : $" (was {npc.Model})");
                npc.Model = model;
            }
            // the dialogue shows interface/icon/<Photo>.tga: a model without an icon of its own shows its look-alike's portrait
            if (!table.Agree(npc.Model, npc.Photo ?? 0))
            {
                int shown = table.PortraitOf(npc.Model);
                npc.Photo = shown != 0 && shown != npc.Model ? shown : null;
                photos++;
            }
        }
        _notes.Add($"NPC portraits: {_npcs.Count} NPCs, {confirmed} models confirmed and {changed} changed by a BBO-Wiki dialogue portrait, {kept} kept (no portrait); "
            + string.Join(", ", how.OrderBy(p => p.Key).Select(p => $"{p.Key} {p.Value}")) + $"; {photos} portrait(s) set for models without their own icon");
    }
}
