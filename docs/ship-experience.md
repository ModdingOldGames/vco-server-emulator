# Ship experience and Voyage in 0.70

## What the sources establish

[Snail’s ship guide](https://vc.woniu.com/2j/hhcs_1.htm) distinguishes the three attributes.
Sailing the high seas yields small Maneuverability gains. Exploration pays much more.
Military Equipment comes from sea combat, including cannon fire, ramming and grappling.
Structure comes from profitable trading. The [2005 Sina skill guide](https://games.sina.com.cn/o/z/hhsj/2005-04-28/1045224083.shtml)
separates the captain’s Voyage skill from those attributes and excludes gifts and loot from profitable trade XP.
The [2007 English FAQ](https://gamefaqs.gamespot.com/pc/936963-voyage-century/faqs/46352)
reports training at anchor with provisions and an exception for sailing through storms.
[Snail’s storm guide](https://vc.woniu.com/xsrm/hhcs_rhch.html) confirms increased Voyage XP in storms.
None of these gives exact tick values.

## Default high-sea XP per 10 seconds

The table uses the **Voyage** amounts reported on 16 Voyage Century Wiki hull pages
(2017–2019 revisions, later IGG). These are proxies for matching hulls already present in 0.70.
The interval and class pattern repeat across levels, with no verified contemporary rate table.
All **Maneuverability** amounts are estimates. Neither column is a character level requirement.

| Tier | Battle or Merchant Voyage | Adventure Voyage | Maneuverability | Published Voyage observations |
| --- | ---: | ---: | ---: | --- |
| 0 | 500 | — | 5 | Existing starter estimate |
| 1 | 1030 | 3090 | 5 | [Light Armed Ship](https://voyagecentury.fandom.com/wiki/Light_Armed_Ship), [Light Freighter](https://voyagecentury.fandom.com/wiki/Light_Freighter), [Light Raiding Ship](https://voyagecentury.fandom.com/wiki/Light_Raiding_Ship) |
| 2 | 2316 | 6950 | 10 | [Armed Patrol Ship](https://voyagecentury.fandom.com/wiki/Armed_Patrol_Ship), [Light Merchant Ship](https://voyagecentury.fandom.com/wiki/Light_Merchant_Ship), [Multi Mast Raiding Ship](https://voyagecentury.fandom.com/wiki/Multi_Mast_Raiding_Ship) |
| 3 | 3712 | 11134 | 15 | [Light Frigate Ship](https://voyagecentury.fandom.com/wiki/Light_Frigate_Ship), [Light Armed Galleon](https://voyagecentury.fandom.com/wiki/Light_Armed_Galleon), [Fast Raiding Ship](https://voyagecentury.fandom.com/wiki/Fast_Raiding_Ship) |
| 4 | 5108 | 15326 | 20 | [Light Escort Ship](https://voyagecentury.fandom.com/wiki/Light_Escort_Ship), [Medium Freighter](https://voyagecentury.fandom.com/wiki/Medium_Freighter), [Lateen Raiding Ship](https://voyagecentury.fandom.com/wiki/Lateen_Raiding_Ship) |
| 5 | 6506 | 19518 | 25 | [Medium Armed Battleship](https://voyagecentury.fandom.com/wiki/Medium_Armed_Battleship) · Merchant and Adventure estimated |
| 6 | 7706 | 23118 | 30 | Estimated |
| 7 | 8905 | 26715 | 35 | Estimated |
| 8 | 10105 | 30315 | 40 | Estimated |
| 9 | 11304 | 33912 | 45 | Estimated |
| 10 | 12504 | 37512 | 50 | [Armoured Battleship](https://voyagecentury.fandom.com/wiki/Armoured_Battleship), [Zheng He Treasure Ship](https://voyagecentury.fandom.com/wiki/Zheng_He_Treasure_Ship), [Colossal Korean Turtle Shaped Ship](https://voyagecentury.fandom.com/wiki/Colossal_Korean_Turtle_Shaped_Ship) |

The missing standard rates are straight-line interpolation between tiers 5 and 10, rounded to the nearest integer.
Adventure rates at tiers 5–9 use three times that tier’s standard amount. The small deviations from 3× at tiers 2–4 are preserved.
The ordinary starter and moving offshore use the previous 500/5 estimates. The existing storm factor of two is also estimated.
The active flagship sets the rates for players and simulated captains. Each track keeps its own caps, level progress and color.
A capped track produces no number. Gold reports personal gains, cyan reports ship gains.

## Why Maneuverability is slow

A [January 2005 trading diary](https://games.sina.com.cn/z/hhsj/2005-01-14/198344.shtml) describes
about two weeks of trade and overnight training through tier 6, ending roughly at Maneuverability 15–20
before concentrated exploration. Even 14 uninterrupted days at the old flat 5 per tick yield only
604,800 XP, short of the 719,950 required to reach 15 on this server.
The estimate is 5 per tier per tick with a floor of 5. As a sensitivity check, 16 provisioned hours a day
for 14 days averaging tier 4 yield 1,612,800 XP, enough for level 18. The hours and average tier
are modeling assumptions. No Adventure multiplier is assumed for passive ship XP.

## Unresolved coefficients

The server retains 5 Sea Battle XP per credited damage point and equal Military Equipment XP,
10 Eloquence XP per unit of qualifying profit and 80% of Eloquence as Structure.
These ratios remain estimates. Generic skill awards can also feed the ship through those two skill hooks.
Discovery, appraisal and alliance awards are separate from passive ticks. See [exploration research](exploration-research.md).
Change the per-tier arrays in [rules.json](../data/game/rules.json) when direct 0.70 measurements become available.
