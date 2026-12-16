using System.Text.Json;
using System.Text.Json.Nodes;

namespace VoyageCentury.Core.Configuration;

/// <summary>
/// Brings a player's config/emulator.json up to date with a newer default one without touching the player's values: keys
/// the player's file lacks are added from the defaults (recursively, in objects), everything already there (values, arrays,
/// the Admin block, ClientPath ...) stays as it is. Used when a client build or update bundles a newer server
/// (VoyageCentury.Server --merge-config &lt;defaults&gt; &lt;config&gt;).
/// </summary>
public static class ConfigMerge
{
    private static readonly JsonDocumentOptions Read = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Adds the keys of defaults that target lacks; returns their paths ("World.StartScene").</summary>
    public static List<string> AddMissing(JsonObject target, JsonObject defaults, string prefix = "")
    {
        var added = new List<string>();
        foreach ((string key, JsonNode? value) in defaults)
        {
            string path = prefix + key;
            if (!target.TryGetPropertyValue(key, out JsonNode? mine))
            {
                target[key] = value?.DeepClone();
                added.Add(path);
            }
            else if (mine is JsonObject mineObject && value is JsonObject defaultObject)
                added.AddRange(AddMissing(mineObject, defaultObject, path + "."));
        }
        return added;
    }

    /// <summary>Merges the defaults file into the config file: copies it when the config is missing, else adds the missing keys
    /// (the file is rewritten only when something was added). Returns a one-line summary.</summary>
    public static string MergeFiles(string defaultsPath, string configPath)
    {
        if (!File.Exists(configPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(configPath))!);
            File.Copy(defaultsPath, configPath);
            return "config created from the defaults: " + configPath;
        }
        if (JsonNode.Parse(File.ReadAllText(defaultsPath), documentOptions: Read) is not JsonObject defaults)
            throw new InvalidDataException("Defaults are not a JSON object: " + defaultsPath);
        if (JsonNode.Parse(File.ReadAllText(configPath), documentOptions: Read) is not JsonObject config)
            throw new InvalidDataException("Config is not a JSON object: " + configPath);
        List<string> added = AddMissing(config, defaults);
        if (added.Count == 0) return "config up to date, kept as it is: " + configPath;
        string temp = configPath + ".new";
        File.WriteAllText(temp, config.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine);
        File.Move(temp, configPath, true);
        return $"config kept, {added.Count} new setting(s) added ({string.Join(", ", added)}): {configPath}";
    }
}
