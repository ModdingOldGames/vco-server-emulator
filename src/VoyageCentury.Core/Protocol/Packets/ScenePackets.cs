namespace VoyageCentury.Core.Protocol.Packets;

public static class ScenePackets
{
    public static byte[] EnterScene(int scene, int playerId = ProtocolConstants.SelfObjectId) => ServerPackets.EnterScene(scene, playerId);

    public static byte[] LeaveScene() => ServerPackets.LeaveScene();

    public static byte[] SceneState(Data.GameTime time, int weather, string cityName = "", float windLevel = 1f, float windOrient = 0f, float streamOrient = 0f,
        string sceneName = "", bool snow = false, string cityWeather = "")
    {
        var state = new PropertyBag
        {
            ["Hour"] = time.Hour,
            ["WeatherType"] = weather,
            ["WindLevel"] = windLevel,
            ["WindOrient"] = windOrient,
            ["StreamOrient"] = streamOrient,
            ["Year"] = time.Year,
            ["Month"] = time.Month,
            ["Day"] = time.Day,
        };
        // Always sent (empty on the open ocean): the beta keeps the last CityName it was given [RE], so a scene state
        // without it leaves the previous city's name on the HUD after /go or travel.
        if (PropertyTable.Has("CityName")) state["CityName"] = cityName;
        // The minimap ribbon (UILogic_Main dlgMap lblSenceName) is bound to the scene state's Name [RE]: the scene's map name key.
        if (sceneName.Length > 0) state["Name"] = sceneName;
        // OpenVCO: the holiday snow (ClientSession.HolidaySnow), always sent so a scene change turns it off; the 0.70 client
        // has no scene snow and ignores the property
        if (PropertyTable.Has("SceneSnow")) state["SceneSnow"] = snow ? 1 : 0;
        // OpenVCO: the city's weather (CityWeather, WeatherSpells), empty where there is none; the 0.70 client ignores it
        if (PropertyTable.Has("CityWeather")) state["CityWeather"] = cityWeather;
        return ServerPackets.SceneState(PropertyTable.Schema, state);
    }

    public static byte[] CreateObject(int objectId, ObjectKind kind, int model, int serial = 0) => ServerPackets.CreateObject(objectId, kind, model, serial);

    public static byte[] RemoveObject(int objectId, int serial = 0) => ServerPackets.RemoveObject(objectId, serial);

    public static byte[] ObjectProperties(int objectId, IReadOnlyDictionary<string, object> values)
        => ServerPackets.ObjectProperties(PropertyTable.Schema, objectId, values);

    public static byte[] ShowObject(int objectId, bool visible = true) => ServerPackets.ShowObject(objectId, visible);

    public static byte[] PlayAction(int objectId, int action, bool attack = false) => ServerPackets.PlayAction(objectId, action, attack);

    public static byte[] TimedAction(int objectId, int action, int milliseconds) => ServerPackets.TimedAction(objectId, action, milliseconds);

    public static byte[] SailState(int objectId, int state) => ServerPackets.SailState(objectId, state);

    public static byte[] SetObjectPosition(int objectId, float x, float y, float z, int heading)
        => ServerPackets.SetObjectPosition(objectId, x, y, z, heading);

    public static byte[] MoveObject(int objectId, float destX, float destZ, float speed, int heading, int action = 0, int turn = 0)
        => ServerPackets.MoveObject(objectId, destX, destZ, speed, heading, action, turn);

    public static byte[] PlaceObject(int objectId, float x, float y, float z, float? destX = null, float? destZ = null,
        float speed = 0f, int action = 0, int orient = 0, int? destOrient = null, int turn = 0)
        => ServerPackets.PlaceObject(objectId, x, y, z, destX, destZ, speed, action, orient, destOrient, turn);
}
