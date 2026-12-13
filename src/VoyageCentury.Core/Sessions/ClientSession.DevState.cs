using System.Globalization;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// "/devstate key=value ..." (client Quick Start): applies a test state in one step instead of a chain of GM commands:
/// scene=&lt;id&gt; pos=&lt;x,z&gt; sea=0|1 hour=&lt;0-23&gt; weather=&lt;type&gt; level=&lt;fighting skill level&gt; money=&lt;silver&gt; repair=1.
/// Overrides first, then the character, then the move (one scene entry at the wanted spot, on land or with the ship).
/// Like every GM command of this emulator it has no permission check (the server has no admin accounts; the client only
/// sends it to the offline server it spawned).
/// </summary>
public sealed partial class ClientSession
{
    public string DevState(IReadOnlyDictionary<string, string> state)
    {
        var done = new List<string>();
        string Get(string key) => state.TryGetValue(key, out string? v) ? v : "";
        int Int(string key, int fallback) => int.TryParse(Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;
        if (state.ContainsKey("weather")) { WeatherOverride = Int("weather", 3); done.Add("weather " + WeatherOverride); }
        if (state.ContainsKey("hour")) { HourOverride = Math.Clamp(Int("hour", 12), 0, 23); done.Add("hour " + HourOverride); }
        if (state.ContainsKey("weather") || state.ContainsKey("hour")) SendSceneState(Context.World.Time);
        if (state.ContainsKey("money")) { SetMoney(Math.Max(0, Int("money", 0))); done.Add("money " + Money); }
        if (state.ContainsKey("level"))
        {
            string skill = FightingSkill();
            int wanted = Math.Clamp(Int("level", 1), 1, 200);
            for (int guard = 0; guard < 400 && SkillLevel(skill) < wanted; guard++) GainSkillExperience(skill, 50_000);
            done.Add($"{skill} {SkillLevel(skill)}");
        }
        if (Get("repair") == "1") { SetShipHull(ShipHullMax); done.Add("hull " + ShipHullMax); }
        bool sea = Get("sea") == "1";
        float[]? pos = null;
        string[] xz = Get("pos").Split(',');
        if (xz.Length == 2 && float.TryParse(xz[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float px)
            && float.TryParse(xz[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float pz)) pos = [px, pz];
        int scene = Int("scene", 0);
        if (scene > 0 && !Context.Data.Scenes.Exists(scene)) return $"no such scene {scene}";
        if (scene > 0 && pos != null)
        {
            SendLeaveScene();
            ForceLand = !sea;
            EnterScene(scene, new System.Numerics.Vector3(pos[0], 0f, pos[1]));
            done.Add($"scene {scene} at {pos[0]:0.#},{pos[1]:0.#}{(sea ? " at sea" : "")}");
        }
        else if (scene > 0)
        {
            ForceLand = !sea;
            Travel(scene);
            done.Add($"scene {scene}{(sea ? " at sea" : "")}");
        }
        else if (pos != null)
        {
            TeleportTo(pos[0], pos[1]);
            done.Add($"at {pos[0]:0.#},{pos[1]:0.#}");
        }
        Save();
        Log.Info(Tag, $"{Name} devstate: {string.Join(", ", done)}");
        return "devstate: " + string.Join(", ", done);
    }
}
