# City weather

An OpenVCO addition. The original has no weather in its cities: `WeatherType` 3 / 4 / 5 changes only the sky picture
(docs/sea-and-sky.md). Here every city has weather of its own: clouds, drizzle, rain, heavy rain, thunderstorms, mist. It is
the same in all districts of the city (city, port, suburb, taverns, churches and other rooms) and for all players, and it goes
on while you walk from one to the next or log in again.

**Looks and sound only.** No damage, no slowing, no effect on trade, fights or ships. The storms of the world map
(`StormRules`, docs/audit-discoveries-sea.md), the wind at sea and the sea battles are not touched. Snow stays the Christmas event's: only
in Athens Port, and while it snows there all of Athens is cloudy but dry (`HolidaySnow`).

## Server

`CityWeather` (Sessions/CityWeather.cs) works the weather out from a calendar instead of storing it: seed, city (scene group,
scene id / 1000) and a time slot of 32 minutes give at most one *spell* a slot, by the climate of the game month. A
restart therefore changes nothing. `data/game/city-weather.json` holds the climates (percent of the time with rain, clouds and
mist by month, the weights of drizzle / rain / heavy rain / thunderstorm) and which city has which. All its figures are
estimates from the general climate of the region [estimate].

Over a whole game year (6 real days) that gives for example: Reykjavik 15 % rain, Malacca 14, London 13, Hamburg 12, Bombay 7 (June
to August 19-25, January none), Athens 5, Suez and Aden under 1. Thunderstorms take at most 3 % (Malacca). A shower lasts 4 to 12
minutes.

| Where | What it gets |
|---|---|
| city, port, suburb (with or without monsters), interiors | the whole weather |
| offshore waters of the city | its clouds only (no rain); their `WeatherType`, waves and wind stay the sea's |
| world map, colonies, wild islands, instance copies | none, as before |

### What is sent

The scene state (0x0c) carries the property `CityWeather` (String, the last of properties.json): `1;kind,peak%,start,end,seed;...`, at most six
spells, the times in tenths of a second from the moment of sending. An empty text: no city weather here. It is sent with every scene state (each
game hour), and at once to the whole city when a GM changes it. The original client does not know the property; it gets `WeatherType` 3, 4 or 5 to match (sunny,
cloudy, heavy cloud), sent again when that changes.

`OpenVCO.Protocol.WeatherSpells` turns the spells into the values of a moment, the same on server, client and bots: clouds, rain, thunder,
mist, wind, wet ground (each 0..1), seconds until rain, and a state word. Clouds gather for 110 s before the first drop, break up for 170 s after the last, and the
ground dries for up to 8 minutes. Lightning strokes come from the spell's seed as well, so every player in town sees the same stroke: a storm draws near from
5-7 km, stands over the town in the middle (some hundred metres), and moves off.

### GM

`/weather` shows the city's weather. `/weather <clear|cloudy|gathering|drizzle|rain|heavy|thunder|clearing|mist> [city]` holds a state for everybody in
the city, `/weather auto [city]` goes back to the calendar. `/weather hour <0-23|off>` sets the time of day for you alone.
`/weather <type|off> [wind] [hour]` is the old override of the raw properties, for you alone and without city weather.

### Bots

`WorldState.WeatherNow` gives a bot the same values. Now and then one mentions rain, thunder or dark clouds; "Lovely day" is
said under a fair sky only. The line about a storm at sea needs a ship at sea.

## Client

| Part | File (Assets/OpenVCO/Runtime) |
|---|---|
| values for everything in town that reacts (townsfolk, beggars, strays) | `World/Sky/CityWeather.cs` |
| sky, fog, light, shadows | `World/Sky/SceneEnvironment.cs` (`Overcast`), `SkyDome.cs`, `VcoSkySampling.hlsl` |
| rain, splashes, wet ground, lightning | `World/Sky/CityWeatherFx.cs`, `VcoRain.shader`, `VcoRain.hlsl` (also in SceneUnlit and both ocean shaders) |
| sound | `Audio/CityWeatherSound.cs` |

**Reading it.** `CityWeather.Raining` (on from .12, off below .05), `HeavyRain` (.6 / .45), `Thunder`, `RainAmount`, `RainOutside` (also indoors), `Wetness`, `RainWarning`
(seconds, 0 while it rains, -1 none), `HourF`, `Sheltered(point)` with `RoofsKnown`, and the event `ThunderClap`.

**Roofs.** `OpenVCO.Formats.Navigation.RoofMap` reads the scene's models once (on a worker thread, up to 0.2 s) and keeps the height of the top surface over
every half metre of the walkable town and 30 m around. Rain ends there: none falls under roofs, arches, awnings and in
arcades, and the ground stays dry there.

**Look.** The 0.70 storm skies (30619, 32005) are drawn gradually over the hour's sky. Clouds take the sun's
glow and its shadows away; clouds and rain dim the scene by at most 28 % by day, and the sunlit patches of the baked light lose their shine. Rain is thin and pale, like the 0.70 rain colour. Mist closes the view at about 190 m; the street
round the player stays clear. Indoors nothing falls; lightning shows as a faint glimmer.

**Sound.** The player's own 0.70 files: se2003 / 2004 / 2005 for the rain by strength, se2006 / 2007 wind, se2008-2011 thunder, after the
flash by the time sound needs (340 m/s), duller the farther away. The loops do not belong to a scene and run on over a map change. Indoors all of it is faint
and muffled by a low-pass filter. The rain and wind files are some 10 dB quieter than the music, so they are lifted by 4 dB. The volume is SET SOUND's.

**Settings** (Control Panel, Ctrl+Q, Display Settings; both also at the login screen): *Weather effects* Off / Simple / Detailed (Simple: fewer drops, no splashes,
puddles or rings on the water; Off: sky, light and sound only) and *Lightning flashes* Yes / No, for light-sensitive players: with No,
no lightning brightens the screen anywhere, storms at sea included. They replace the old option "Extended weather".

**Cost.** London city, 1600x900 in the editor, 2026-12-23: 7.1-8.0 ms a frame in clear weather, 7.3 in heavy rain (Detailed), 6.6-6.9 (Simple); the
difference is smaller than the crowd's.

**QA.** AgentBridge `weather` prints the values, what is drawn and what plays; `weather strike <metres> [bearing]`, `weather effects <0-2>`, `weather flashes <0|1>`.
