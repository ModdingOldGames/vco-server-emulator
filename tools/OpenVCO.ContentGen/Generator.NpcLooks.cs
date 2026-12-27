using System.Text.RegularExpressions;
using OpenVCO.Formats.Actors;

namespace OpenVCO.ContentGen;

/// <summary>
/// People whose model was a guess that did not fit them (Nina, Alse's lover, was a man): data/game/npc-looks.csv, by scene and 0.70 name.
/// A model with a source of its own (BBO, [medium] or [high]) is never replaced. docs/npc-names.md.
/// </summary>
public sealed partial class Generator
{
    private void ApplyNpcLooks070()
    {
        NpcPortraits table = NpcPortraits.Load(_client.Resources);
        int changed = 0;
        foreach (ItemCsv.Row row in ItemCsv.Read(Path.Combine(_gameFolder, "npc-looks.csv")))
        {
            int scene = row.Int("scene") ?? 0, model = row.Int("model") ?? 0;
            NpcOut npc = _npcs.SingleOrDefault(n => n.Scene == scene && n.Name.Equals(row["name"], StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException($"npc-looks.csv: no single '{row["name"]}' in {scene}");
            if (!table.HasModel(model) || table.PortraitOf(model) == 0) throw new InvalidDataException($"npc-looks.csv: {row["name"]}: {model} is no person with a portrait");
            if (Regex.IsMatch(npc.Source, @"model \d+[^;]*\[[^\]]*(medium|high)\]")) throw new InvalidDataException($"npc-looks.csv: {npc.Id} {npc.Name} already has a sourced model");
            npc.Source = Regex.Replace(npc.Source, @"; model \[(low|estimate)\]", "")
                + $"; model {model} (was {npc.Model}, a guess): {row["reason"].Replace(';', ',')} [{(row["source"] == "bbo" ? "bbo, medium" : "our choice")}]";
            npc.Model = model;
            npc.Photo = table.PortraitOf(model) is int shown && shown != model ? shown : null;
            changed++;
        }
        _notes.Add($"NPC looks: {changed} guessed models replaced from npc-looks.csv");
    }
}
