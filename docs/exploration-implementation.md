# Discovery and Adventurer Alliance implementation

[The evidence audit](exploration-research.md) describes the baseline before these changes. The generator now reads the three checked-in exploration tables and keeps the reason for each price in `PriceSource`. The appraisals use JP, then VIP, then the route and grade bands in Generator.Exploration.cs. 389 ordinary prices have regional evidence. The 912 inferred amounts include the 41 port entries, which are visit flags and have no saleable proof. Treasure prices still come from the separate treasure directory. The English guide wins for Da Vinci, 52PK fills the teapot and confirms the corrected Pocket Watch.

## Playing

- Use Discovery from any hotbar slot at the flash. Stop first. A second flash shortly afterwards indicates a temporary map fragment. Move to recall the party. Use a crew kit to treat injured sailors or send replacements if asked.
- Look for shells with Explore at docks or by fishing. A land sighting opens the card. Collect a specimen by hunting or by using Explore at a plant or landmark. A treasure map at its dig site takes precedence.
- An identifier can accept a single proof or appraise the bag, ship articles and cargo together. Bulk appraisal preserves items used by current tasks. One ordinary payment per discovery. A missing sea record can be recovered by exploring the same location without a second discovery XP award. Older saves retain credit unless a proof is still carried.
- The Alliance accepts existing authentications. Only one assignment can be active. A captain can abandon it at the issuing NPC. Ship Move, port visits, proof sets, deliveries, refits and shared completions now determine eligibility. Read a regional chart from inventory for the five nearest missing sites around its reference port.
- The four story starts are the masters on Thassos and Madagascar, Ohitte in Alexandria and Icarus in Lisbon. The saved stage advances on the named encounter. The poison cure waits three provision days. The two Brave Explorer awards have separate client keys.

## Assumptions for testing

The server database is unavailable. Generic drawing variants, chart effects, the unnamed or ambiguous targets marked in the generated tasks, Ohitte and other contact placements, the Santa Maria serpent, the poison timer, plant and landmark search sites, undocumented beaches, drop chances, sight radii, ship XP amounts for surveying and appraisal, treatment, protection and incident frequencies are estimates. The rescue uses the nearest tier-nine gift in the 0.70 inventory. Pilot is a subgroup of grades two and three. The grade-six and seven exception permits surveying with suitable optics and Move but withholds ship XP for an undersized hull. The 100 grade-ten condition applies to rebuilding the tier-eleven raider. These last two rules come from regional field reports.

Costume Day uses Joseph Book and the four dig rewards. Other later purifications with unavailable non-exploration inputs remain disabled. The new Alliance gates, story transitions, legacy proof handling, water access and reward bands are exercised in DiscoveryFlowTests.
