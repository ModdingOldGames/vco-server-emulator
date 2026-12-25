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

**Pace (rc9):** the server pays a tenth of the wiki amounts below [estimate]. At the full wiki rates a new captain went
from Voyage 1 to about 5 on his first crossing from Athens to Istanbul, far faster than the slow 2007 pace (AGENTS.md)
and the Discord feedback on the early game. The later IGG hull pages describe a boosted era. At a tenth, a starter ship
earns 50 Voyage XP per 10 s, so that crossing (15-30 ticks) gives 750-1,500 XP, about one Voyage level
(XP(L->L+1) = 50(L+1)^3: 400 to Voyage 2, 1,350 more to Voyage 3). Maneuverability is unchanged.

| Voyage after sailing | Ticks (10 s) | Before (500 per tick) | Now (50 per tick) |
| --- | ---: | ---: | ---: |
| 2 minutes | 12 | Voyage 4 | Voyage 2 |
| 5 minutes (Athens to Istanbul) | 30 | Voyage 5 | Voyage 2 |
| 15 minutes | 90 | Voyage 7 | Voyage 3 |
| 1 hour | 360 | Voyage 10 | Voyage 5 |


The table uses the **Voyage** amounts reported on 16 Voyage Century Wiki hull pages
(2017–2019 revisions, later IGG). These are proxies for matching hulls already present in 0.70.
The interval and class pattern repeat across levels, with no verified contemporary rate table.
All **Maneuverability** amounts are estimates. Neither column is a character level requirement.

| Tier | Battle or Merchant Voyage | Adventure Voyage | Maneuverability | Published Voyage observations (wiki rate: standard / adventure) |
| --- | ---: | ---: | ---: | --- |
| 0 | 50 | — | 5 | Starter estimate (500 before rc9) |
| 1 | 103 | 309 | 5 | [Light Armed Ship](https://voyagecentury.fandom.com/wiki/Light_Armed_Ship), [Light Freighter](https://voyagecentury.fandom.com/wiki/Light_Freighter), [Light Raiding Ship](https://voyagecentury.fandom.com/wiki/Light_Raiding_Ship) (wiki 1030 / 3090) |
| 2 | 232 | 695 | 10 | [Armed Patrol Ship](https://voyagecentury.fandom.com/wiki/Armed_Patrol_Ship), [Light Merchant Ship](https://voyagecentury.fandom.com/wiki/Light_Merchant_Ship), [Multi Mast Raiding Ship](https://voyagecentury.fandom.com/wiki/Multi_Mast_Raiding_Ship) (wiki 2316 / 6950) |
| 3 | 371 | 1113 | 15 | [Light Frigate Ship](https://voyagecentury.fandom.com/wiki/Light_Frigate_Ship), [Light Armed Galleon](https://voyagecentury.fandom.com/wiki/Light_Armed_Galleon), [Fast Raiding Ship](https://voyagecentury.fandom.com/wiki/Fast_Raiding_Ship) (wiki 3712 / 11134) |
| 4 | 511 | 1533 | 20 | [Light Escort Ship](https://voyagecentury.fandom.com/wiki/Light_Escort_Ship), [Medium Freighter](https://voyagecentury.fandom.com/wiki/Medium_Freighter), [Lateen Raiding Ship](https://voyagecentury.fandom.com/wiki/Lateen_Raiding_Ship) (wiki 5108 / 15326) |
| 5 | 651 | 1952 | 25 | [Medium Armed Battleship](https://voyagecentury.fandom.com/wiki/Medium_Armed_Battleship) · Merchant and Adventure estimated (wiki 6506 / 19518) |
| 6 | 771 | 2312 | 30 | Estimated (wiki 7706 / 23118) |
| 7 | 891 | 2672 | 35 | Estimated (wiki 8905 / 26715) |
| 8 | 1011 | 3032 | 40 | Estimated (wiki 10105 / 30315) |
| 9 | 1130 | 3391 | 45 | Estimated (wiki 11304 / 33912) |
| 10 | 1250 | 3751 | 50 | [Armoured Battleship](https://voyagecentury.fandom.com/wiki/Armoured_Battleship), [Zheng He Treasure Ship](https://voyagecentury.fandom.com/wiki/Zheng_He_Treasure_Ship), [Colossal Korean Turtle Shaped Ship](https://voyagecentury.fandom.com/wiki/Colossal_Korean_Turtle_Shaped_Ship) (wiki 12504 / 37512) |

The missing standard rates are straight-line interpolation between tiers 5 and 10, rounded to the nearest integer.
Adventure rates at tiers 5–9 use three times that tier’s standard amount. The small deviations from 3× at tiers 2–4 are preserved.
The ordinary starter and moving offshore use the 50/5 estimates (500/5 before rc9). The existing storm factor of two is also estimated.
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

The server retains 5 Sea Battle XP per credited damage point and 10 Eloquence XP per unit of qualifying profit; both
remain estimates. The ship learns 80% of either: Structure from Eloquence, Military Equipment from Sea Battle, both as
measured in BBO (75 and 316 pairs, docs/research/bbo-deep/sea.md section 9). Military Equipment took all of the Sea Battle
XP until 2026-12-25 (owner's decision); levels and XP earned before that stay.

A new level of Military Equipment also mends hull and sails completely (BBO, owner 2026-12-25). The ship's armour keeps its
wear, a sunk ship stays a wreck, and the other two attributes mend nothing. A level comes only once and an attribute stops at
10 x ship level + 1, so a fight cannot be stretched with it. Generic skill awards can also feed the ship through those two skill hooks.
Discovery, appraisal and alliance awards are separate from passive ticks. See [exploration research](exploration-research.md).
Change the per-tier arrays in [rules.json](../data/game/rules.json) when direct 0.70 measurements become available.
