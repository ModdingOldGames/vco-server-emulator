using System.Text.RegularExpressions;
using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

/// <summary>
/// The bag picture of a discovered animal, plant, shell, treasure, relic or sight: the 64 x 64 picture the client's own
/// discovery catalogue names for that article (image of ini/window/finding_*.ini, TEXTURES/interface/finding). Only articles
/// that would show one of the two pictures hundreds of them share get it; an article with a picture of its own keeps it.
/// The client reads the picture from the player's install (docs/models.md, "Discovery pictures").
/// </summary>
public sealed partial class Generator
{
    private const int SharedBook = 140803, SharedPlants = 170116;

    private void ApplyDiscoveryPictures070()
    {
        var pictures = new Dictionary<string, (int Photo, string Entry)>(); // an article with two entries: the last one, as in the client
        foreach ((string category, _) in FindingFiles)
        {
            string path = $"ini/window/finding_{category}.ini";
            if (!_client.Exists(path)) continue;
            foreach (IniSection section in _client.Ini(path).Sections)
            {
                string? key = section.Get("name")?.Trim();
                Match picture = Regex.Match(section.Get("image") ?? "", @"finding\W+(23[1-5]\d{3})\.bmp", RegexOptions.IgnoreCase);
                if (key != null && picture.Success) pictures[key] = (int.Parse(picture.Groups[1].Value), $"finding_{category}.ini [{section.Name}]");
            }
        }
        int set = 0;
        foreach ((string key, (int photo, string entry)) in pictures)
        {
            if (!_goods.TryGetValue(key, out GoodsOut? goods)) continue;
            if (key == "IDName00002706" || goods.Photo is not (SharedBook or SharedPlants)) continue; // olives: the plant picture is theirs
            string line = $"photo {photo} (was {goods.Photo}): {entry} image [high]";
            goods.Photo = photo;
            _goodsSources[key] = _goodsSources.TryGetValue(key, out string? old) && old.Length > 0 ? old + " | " + line : line;
            set++;
        }
        _notes.Add($"discovery pictures: {set} articles show the picture of their entry in the discovery catalogue");
    }
}
