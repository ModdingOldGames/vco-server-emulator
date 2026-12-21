using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>The wind's part in a ship's speed and in the scene state (SeaWind, WindRules).</summary>
public sealed partial class ClientSession
{
    /// <summary>The wind on this sea map now (level, direction it blows towards in degrees).</summary>
    public (int Level, float Degrees) Wind => SeaWind.Of(Context).At(Scene);

    /// <summary>A ship's speed sailing on this heading (tenths) with the wind of her map; unchanged on land.</summary>
    public float WindSpeed(float speed, int heading) => AtSea ? speed * SeaWind.Of(Context).SpeedFactor(Scene, heading) : speed;

    /// <summary>The wind of the map changed: the scene state again, and a ship under way goes on at her new speed.</summary>
    public void OnWindChanged(Data.GameTime time)
    {
        SendSceneState(time);
        if (Mover != null && Mover.SpeedNow > 0f) ReissueShipMove("wind");
    }

    /// <summary>(WindLevel, WindOrient in radians) of the scene state: the sea's wind, a storm's gale, the land's breeze.</summary>
    private (float Level, float Orient) SceneWind(bool storm)
    {
        WindRules rules = Sea.Data.Rules.Wind;
        if (!AtSea) return (WindLevelOverride ?? rules.LandLevel, 0f);
        (int level, float degrees) = Wind;
        float orient = degrees * MathF.PI / 180f;
        return (WindLevelOverride ?? (storm ? StormRule.WindLevel : level), orient);
    }
}
