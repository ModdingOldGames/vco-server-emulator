using VoyageCentury.Core.Data;

namespace OpenVCO.ContentGen;

/// <summary>
/// The profession a profession outfit or hat asks for (data/game/outfit-professions.csv): the value of the tooltip's own line
/// "Profession Requirement". BBO's tooltip names it for most pieces, the 0.70 name line for the rest; the source stands in
/// each row. A piece in doubt is not in the table and stays free for all, as Verne's first robe (quest 752), which every beginner gets.
/// </summary>
public sealed partial class Generator
{
    private void ApplyOutfitProfessions070()
    {
        int marked = 0;
        foreach (ItemCsv.Row row in ItemCsv.Read(Path.Combine(_gameFolder, "outfit-professions.csv")))
        {
            string key = row["item"];
            if (row.Int("route") is not (>= 1 and <= 5) || !_itemProps.TryGetValue(key, out Dictionary<string, object>? props))
                throw new InvalidDataException($"outfit-professions.csv: {key}: no such article or profession");
            props["NeedWork"] = row.Int("route")!.Value;
            marked++;
        }
        _notes.Add($"profession outfits: {marked} pieces ask for their profession (outfit-professions.csv)");
    }
}
