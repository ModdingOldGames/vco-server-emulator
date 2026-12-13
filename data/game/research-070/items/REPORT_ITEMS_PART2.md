# Voyage Century Online (0.70, IGG 2008-2009): Items & Equipment, Part 2

Part 2 finds the first real stat lines for 13 of the 15 Refined weapons. They come from a Chinese 2007 Tortuga shop list: required skill, attack, hit, durability 1500 and prices from 585,000 to 1,200,000.\[1\] The research also identified most Treasure weapons and the 14 suits through their use in Dragon-gear recipes. No source anywhere gives numbers for the 27 Ordinary-grade quest weapons. Every IGG English page (vc.igg.com, vc.forum.igg.com) blocked direct fetching, so no row reaches "high" confidence. The best sources are Chinese-server 2005-2007 pages (medium), and IGG forum search snippets and Fandom (low).

## TL;DR
- **Named weapons are now mostly covered.** A 52pk 2007-10-28 Tortuga shop list gives skill requirement, attack, hit, durability 1500 and price for the Refined falchion, sword, axe and gun ladders (65/75/85/95 tiers). IGG-forum and 52pk Dragon-gear recipes give the Treasure weapons' Chinese names and level tags (e.g. Muramasa = 妖刀村正 (81),\[2\] Sword of Damocles = 达摩利斯剑 (75): atk 150, hit 40, HP +50, durability 3000). One conflict to note: Refined Katana needs Falchion 54 (IGG forum) vs 刀术65 (Chinese Tortuga).
- **Jewellery sets now have costs and requirements, but almost no stats.** An undated IGG forum guide prices Thorned, Defensive, Cursed, Favored, Starring, Far-watching and Exploring jewellery in Evidence of Hunt (50 to 2,000) and gives Bare-hand 95/115 requirements. Treasure jewellery (Pure Gold Mask from Level 3 maps) never loses durability. No source reached gives per-item stats for the metal/gem ladders (Iron Ring ... Ruby Amulet).
- **Quest weapons are still a gap.** Exhaustive searching found only level requirements (Silver Long Blade / Silver Giant Sword / Silver Broad Axe (Ordinary) = level 31, IGG forum, undated). The official woniu 双手刀 page (vc.woniu.com/jjzl/zbdj_ssd.html, footer "© 2013") lists only 13 [破旧] rows (新手长刀 Lv1 to 霸者巨刃 Lv115) and 8 [优良] rows (紫金长刀 Lv61 to 鬼泣 Lv120: atk 650 / HP 2000 / hit 130), with no [普通] rows. Ship gear gained Lv7-10 cannon, ram, grapple, ship-armour and kit prices from the 2007 Tortuga shipyard.

## Key Findings

1. **The Refined ladders line up by tier across all four weapon types**, and the IGG English forum's Dragon-weapon mapping confirms the tier order:\[3\]\[4\]
   - 65 tier → Green Dragon
   - 75 tier → Gold Dragon
   - 85 tier → White Dragon
   - 95 tier → Black Dragon

   This mapping lets the Chinese 改良 items be assigned to the English IDName keys with reasonable confidence. Exception: Refined Barbed Axe vs 改良巨斧 is matched by tier only, not by name.\[3\]
2. **The Dragon-gear recipes (52pk 2007-07-24, Chinese; vco.my1.ru quoting IGG English) are a Rosetta stone** for Treasure items:\[2\]\[4\]
   - Halfmoon Scimitar = 残月弯刀 (75)\[2\]
   - Dragon God Block Moon Falchion = 青龙偃月刀 (85)\[2\]
   - Muramasa = 妖刀村正 (81)
   - India Glass Sword = 印度琉璃剑 (81)\[2\]
   - Hammer of Thunder = 雷霆之锤 (81)\[2\]
   - Mutiple-tempered Falchion = 百炼 (99)\[2\]
   - Moxie Sword = 莫邪 (95)\[2\]
   - Ancient/Lost Fire Gun = 古代火枪/失落火枪\[2\]
   - Timur Chain Mail / Mulan Chain Robe = 帖木尔锁战袍 / 木兰锁战袍\[2\]
   - Refined Knight / Knight Templar / Lord / Ares helmets = 皇家骑士盔 / 圣殿骑士盔 / 王者战盔 / 战神盔\[2\]
3. **Refined helmet prices can probably be inferred.** The Tortuga armour vendor sells "61,71,81,91级海战帽子" at 41.5万 / 65万 / 90万 / 135万.\[1\] The 81 price (900,000) exactly matches Part 1's IGG figure for the Refined Lord Helmet (Sea battle 81, 900,000), which supports the ladder Knight 61 → Templar 71 → Lord 81 → Ares 91. This is an inference, not a direct statement.
4. **Ordinary-grade quest weapons:** the subagent confirmed that vc.woniu.com/jjzl/zbdj_ssd.html (footer "© 2013 航海世纪官方网站 苏州蜗牛数字科技股份有限公司") lists only 13 [破旧] (Old) rows and 8 [优良] (Superior) rows, the top one being 鬼泣 Lv120 atk 650 / HP 2000 / hit 130. Searches for "钨钢刀[普通]" returned nothing. Treat Ordinary stats as **not publicly documented** in any reachable source.

## Table 1 — items_found_part2 (CSV)

```csv
item_key,english_name,chinese_name,family,goods_type,slot,level,need_skill,need_skill_level,sex,attack,defence,hit,dodge,hp,sp,load,other_bonuses,durability,repairable,special_effect,price,appearance_like,obtained_from,use_or_contents,icon_description_or_url,source_url,source_date_or_version,confidence,notes
IDName00000490,Refined Katana,改良武士刀,named_weapon,weapon,weapon,,Falchion,65,,108,,35,,,,,,1500,,,58.5万 (=585000),,Tortuga weapon vendor (装备绑定),,not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese server (3rd chapter),medium,"Conflicts with IGG row below (Falchion 54)"
IDName00000490,Refined Katana,,named_weapon,weapon,weapon,7,Falchion,54,,,,,,,,,,,,,,,Black Sea BF Pirate Flagship,ingredient of Green Dragon Falchion,not shown in source,http://vc.forum.igg.com/topic?ctid=56228&fcid=59&fcp=60&p=5,IGG forum Weapons database (undated; search snippet only),low,"'Refined Katana (lvl 7, Falchion 54)'"\[3\]
IDName00000491,Refined Damascus Scimitar,改良大马士革刀,named_weapon,weapon,weapon,,Falchion,75,,143,,40,,,,,,1500,,,80万 (=800000),,Tortuga weapon vendor (装备绑定),ingredient of Gold Dragon Falchion (IGG forum),not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,medium,
IDName00000492,Refined Dragon Tooth Sabre,改良龙牙刀,named_weapon,weapon,weapon,,Falchion,85,,181,,45,,,,,,1500,,,100万 (=1000000),,Tortuga vendor; IGG forum: Ryukyu BF Pirate Flagship,ingredient of White Dragon Falchion,not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,medium,drop source from IGG forum snippet (low)
IDName00000493,Refined Vague-Moon Scimitar,改良隐月弯刀,named_weapon,weapon,weapon,,Falchion,95,,223,,50,,,,,,1500,,,120万 (=1200000),,Tortuga weapon vendor,"真隐月弯刀 is an ingredient of 黑龙刀 and 巨骨战刃 (52pk 2007-07-24)",not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,medium,
IDName00000485,Refined Pliable Spirit Sword,改良软灵剑,named_weapon,weapon,weapon,,Sword,65,,95,,35,,,,,,1500,,,58.5万 (=585000),,Tortuga vendor; IGG forum: North Sea Pirate Flagship and Snail Promotional Ticket,ingredient of Green Dragon Sword,not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,medium,
IDName00000487,Refined Kryss,改良蛇行剑,named_weapon,weapon,weapon,,Sword,85,,156,,45,,,,,,1500,,,100万 (=1000000),,Tortuga vendor; IGG forum: Ryukyu BF Pirate Flagship,"ingredient of White Dragon Sword (61真蛇型剑)",not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,medium,Kryss=蛇行剑 (kris) by name and tier
IDName00000495,Refined Panheaded Axe,改良锥头斧 (probable),named_weapon,weapon,weapon,,Axe,65,,122,,35,,,,,,1500,,,58.5万 (=585000),,Tortuga weapon vendor,ingredient of Green Dragon Axe (IGG forum 'Refined Pan Head Axe'),not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,medium,mapping by tier (65=Green) and name 锥头
IDName00000496,Refined Barbed Axe,改良巨斧 (tier-inferred),named_weapon,weapon,weapon,,Axe,75,,155,,40,,,,,,1500,,,80万 (=800000),,Tortuga vendor; IGG forum: Aden BF Pirate Flagship,ingredient of Gold Dragon Axe,not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,low,name mismatch (巨斧=giant axe); assigned only because IGG puts Barbed Axe in Gold (75) tier
IDName00000498,Refined Overlord's Axe,改良霸王斧,named_weapon,weapon,weapon,,Axe,95,,250,,50,,,,,,1500,,,120万 (=1200000),,Tortuga weapon vendor,"真霸王斧 is an ingredient of 分天战斧 (Cutting sky battle-axe)",not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,medium,
IDName00003580,Refined Harquebus,改良火绳枪,named_weapon,weapon,weapon,,Shooting,65,,135,,35,,,,,,1500,,,58.5万 (=585000),,Tortuga vendor; IGG forum: North Sea Pirate Flagship,ingredient of Green Dragon Gun,not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,medium,
IDName00003581,Refined Flintlock,改良火石枪,named_weapon,weapon,weapon,,Shooting,75,,175,,40,,,,,,1500,,,80万 (=800000),,Tortuga vendor; IGG forum: Snail Promotional Ticket,ingredient of Gold Dragon Gun,not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,medium,
IDName00003582,Refined Revolver,改良转轮火枪,named_weapon,weapon,weapon,,Shooting,85,,218,,45,,,,,,1500,,,100万 (=1000000),,Tortuga weapon vendor,ingredient of White Dragon Gun,not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,medium,
IDName00003583,Refined Detonator Gun,改良雷管火枪,named_weapon,weapon,weapon,,Shooting,95,,286,,50,,,,,,1500,,,120万 (=1200000),,Tortuga weapon vendor,"真雷管枪 is an ingredient of 黑龙枪 and 死纹十字枪 (Fatal cross gun)",not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,medium,
IDName00000489,Refined Hacking falchion,真砍刀 (51),named_weapon,weapon,weapon,,,,,,,,,,,,,,,,,,,ingredient of Flame Dragon Falchion,not shown in source,http://vc.forum.igg.com/topic?ctid=56228&fcid=59&fcp=60&p=5,IGG forum (undated snippet) + 52pk 2007-07-24,low,no stats found; Chinese recipe '炎龙战刀:51真砍刀'\[3\]
IDName00000494,Refined Poleax,真斧 (51),named_weapon,weapon,weapon,,,,,,,,,,,,,,,,,,,ingredient of Flame Dragon Axe,not shown in source,http://vc.forum.igg.com/topic?ctid=56228&fcid=59&fcp=60&p=5,IGG forum (undated snippet),low,no stats found\[3\]
IDName00003579,Refined Smoothbore,真枪 (51),named_weapon,weapon,weapon,,,,,,,,,,,,,,,,,,,ingredient of Flame Dragon Gun,not shown in source,http://vc.forum.igg.com/topic?ctid=56228&fcid=59&fcp=60&p=5,IGG forum (undated snippet),low,no stats found\[3\]
IDName00000373,Sword of Damocles,达摩利斯剑,named_weapon,weapon,weapon,,Sword,75,,150,,40,,+50,,,,3000,,high attack but also drains the wielder's own HP (也会吸自己的血),,,treasure map; also tagged (75) in 炎龙圣剑 recipe,ingredient of Flame Dragon Sword,not shown in source,https://hhsj.52pk.com/shtml/20050429/28995.shtml,2005-04-29 Chinese server,medium,player-compiled treasure stats\[5\]
IDName00000381,India Glass Sword,印度琉璃剑,named_weapon,weapon,weapon,,,81 (recipe tag),,,,,,,,,,,,,,transparent glowing sword (透明发光的剑),treasure map,ingredient of 青龙剑 (Green Dragon Sword),not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,medium,appearance from 52pk 2005-04-29 treasure guide\[2\]\[5\]
IDName00000385,Moxie Sword,莫邪 (probable),named_weapon,weapon,weapon,,,95 (recipe tag),,,,,,,,,,,,,,,treasure,ingredient of 白龙圣剑 (with 99干将),not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,low,Moxie=Mo Ye by transliteration; Fandom lists it as Treasure series\[2\]\[6\]
IDName00000388,Gigantic Sword,巨阙剑 (unverified),named_weapon,weapon,weapon,,,,,,,,,,,,,,,,,,treasure,possibly ingredient of 黑龙剑,not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,low,mapping is a guess from key order; not confirmed
IDName00000420,Halfmoon Scimitar,残月弯刀,named_weapon,weapon,weapon,,,75 (recipe tag),,,,,,,,,,,,,,,treasure,ingredient of Flame Dragon Falchion (with Refined Hacking falchion),not shown in source,https://vco.my1.ru/forum/9-46-1,fan forum quoting IGG English recipe (undated) + 52pk 2007-07-24,low,\[2\]
IDName00000425,Dragon God Block Moon Falchion,青龙偃月刀,named_weapon,weapon,weapon,,,85 (recipe tag),,,,,,,,,,,,,,,treasure,ingredient of Green Dragon Battle Falchion (with Refined Katana),not shown in source,https://vco.my1.ru/forum/9-46-1,IGG English recipe quoted (undated) + 52pk 2007-07-24,low,\[2\]
IDName00000428,Muramasa the Demon Sword,妖刀村正,named_weapon,weapon,weapon,,,81 (recipe tag),,,,,,,,,,,,,,,treasure,ingredient of 金龙刀 (with 57真刀),not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,medium,\[2\]
IDName00000430,Mutiple-tempered Falchion,百炼(刀),named_weapon,weapon,weapon,,,99 (recipe tag),,,,,,,,,,,,,,,treasure,ingredient of 白龙刀,not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,medium,Fandom lists it as Treasure series\[2\]\[6\]
IDName00000435,Dragon Edge,龙鳞(刀)? (unverified),named_weapon,weapon,weapon,,,95?,,,,,,,,,,,,,,,treasure,possibly ingredient of 白龙刀,not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,low,alternative candidate 大夏龙雀刀 (黑龙刀)
IDName00000475,Hammer of Thunder,雷霆之锤,named_weapon,weapon,weapon,,,81 (recipe tag),,,,,,,,,,,,,,,treasure,ingredient of 金龙斧,not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,medium,\[2\]
IDName00000482,Heaven's Halberd,方天化戟 (probable),named_weapon,weapon,weapon,,,,,,,,,,,,,,,,,,treasure,ingredient of 黑龙斧 (with 波塞冬神戟),not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,low,\[2\]
IDName00000479,Longinus Spear,,named_weapon,weapon,weapon,,,,,,,,,,,,,,,,,,Treasure series,,not shown in source,https://voyagecentury.fandom.com/wiki/List_of_weapons,Fandom (later version),low,listed alongside Mutiple-tempered Falchion and Moxie Sword\[6\]
IDName_XZB000066,Ancient Fire Gun,古代火枪,named_weapon,weapon,weapon,,,,,,,,,,,,,,,,,,treasure,ingredient of 黑龙枪,not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,medium,\[2\]
IDName_XZB000067,Lost Fire Gun,失落火枪,named_weapon,weapon,weapon,,,,,,,,,,,,,,,,,,treasure,ingredient of 黑龙枪 and 死纹十字枪,not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,medium,Fandom: Treasure series\[2\]\[6\]
ZZB005060,Silver Long Blade (Ordinary),白银长刀[普通],quest_weapon,weapon,weapon,31,Falchion,,,,,,,,,,,,,,,,Join Merchant Alliance / Promotion quest (choose one),,not shown in source,https://vc.forum.igg.com/topic?ctid=59878&fcid=59&nfid=0&p=1,IGG forum (post-2009; snippet),low,no stats anywhere
ZZB005144,Silver Giant Sword (Ordinary),白银巨剑[普通],quest_weapon,weapon,weapon,31,Sword,,,,,,,,,,,,,,,,same quest (choose one),,not shown in source,https://vc.forum.igg.com/topic?ctid=59878&fcid=59&nfid=0&p=1,IGG forum (snippet),low,
ZZB005312,Silver Broad Axe (Ordinary),白银大斧[普通],quest_weapon,weapon,weapon,31,Axe,,,,,,,,,,,,,,,,same quest (choose one),,not shown in source,https://vc.forum.igg.com/topic?ctid=59878&fcid=59&nfid=0&p=1,IGG forum (snippet),low,
IDName00000561/566,Refined Male/Female Knight Helmet,真男式皇家骑士盔,armour_hat,hat,hat,61 (inferred),Sea battle,61 (inferred),M/F,,,,,,,,,,,,41.5万 (inferred),,Tortuga armour vendor (61级海战帽子),ingredient of 青龙盔,not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,low,price mapping inferred from Lord Helmet match
IDName00000562/567,Refined Male/Female Knight Templar Helmet,真男式圣殿骑士盔,armour_hat,hat,hat,71 (inferred),Sea battle,71 (inferred),M/F,,,,,,,,,,,,65万 (inferred),,Tortuga armour vendor,ingredient of 金龙盔,not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,low,
IDName00000563/568,Refined Male/Female Lord Helmet,真男式王者战盔,armour_hat,hat,hat,81,Sea battle,81,M/F,,,,,,,,,,,,90万,,Tortuga armour vendor,ingredient of 白龙盔,not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,medium,"agrees with Part 1 IGG: 900,000 / Sea battle 81"
IDName00000564/569,Refined Male/Female Ares Helmet,真男式战神盔,armour_hat,hat,hat,91 (inferred),Sea battle,91 (inferred),M/F,,,,,,,,,,,,135万 (inferred),,Tortuga armour vendor,ingredient of 黑龙盔,not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,low,
IDName00000696,Female Pilot Suit,领航员女装,armour_hat,armour,body,,Sea battle,48,F,,58,,30,,,,,,,,,,treasure map,,not shown in source,https://hhsj.52pk.com/shtml/20050429/28995.shtml,2005-04-29 Chinese,medium,male version is an ingredient of 炎龙甲\[5\]
IDName00000707,Male Guardian Suit,守护者男装,armour_hat,armour,body,,Sea battle,58,M,,77,,30,,,,,2520,,,,,treasure map,ingredient of 青龙甲,not shown in source,https://hhsj.52pk.com/shtml/20050429/28995.shtml,2005-04-29 Chinese,medium,\[5\]
IDName00000752,Female Executer Suit (probable),仲裁者女装,armour_hat,armour,body,,Sea battle,93,F,,191,,45,,,,,1890,,,,,treasure map,male 仲裁者男装 is an ingredient of 白龙甲,not shown in source,https://hhsj.52pk.com/shtml/20050429/28995.shtml,2005-04-29 Chinese,low,仲裁者 (arbiter) vs Executer/Officer mapping uncertain\[5\]
IDName00000755/756,Timur Chain Mail / Mulan Chain Robe,帖木尔锁战袍 / 木兰锁战袍,armour_hat,armour,body,,,,M / F,,,,,,,,,,,,,,treasure,ingredient of 黑龙甲,not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,medium,distinct from 链锁铠甲 (def 145) which is a separate item\[2\]
DJ002263,Evidence of Hunt,,quest_token,token,bag,,,,,,,,,,,,,,,,,,Hunting Event,currency at Jewelry Exchanger (Lisbon [10/21]); later accepted by Artes on Lisbon Dock (-17;-5),not shown in source,https://vc.forum.igg.com/topic?ctid=53779,IGG forum Jewelry Guide (undated; post-Colony Age),low,"Guide: 'Artes on Lisbon Dock, (-17,-5) will take Evidence of Hunt but Jewelry is not available anymore'; conflicting IGG news 'Return of the Hunting Event' (vc.igg.com/news/3087, snippet only): 'NPC: Artus at Lisbon Dock(25.6, -12.2)' with rewards Dominate Accessories / Ghost Howling Broad Blade / Imperial Guard Armor"
propDJ3102,Trade Voucher,交易凭证 (probable),quest_token,token,bag,,,,,,,,,,,,,,,,,,Tortuga quests,Tortuga black market: 25 → +1 Caribbean friendliness; 100 → +5; 300 → 飞虎戒指; 480/450/500 → 骷髅项链/护符/戒指; 680/650/700 → 魔鬼 set; 980/950/1000 → 死神 set; 4 → 海盗水手服; 2 → 海盗水手刀,not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,medium,
propDJ3104,Storm Chart,暴风海图,quest_token,quest item,bag,,,,,,,,,,,,,,,,,,dropped by hook/boarding NPCs,handed in with 托尔蒂编年史 and 迭戈手记 to Tortuga lord: +5 Caribbean friendliness + 飞虎护符,not shown in source,https://hhsj.52pk.com/shtml/20071031/209012.shtml,2007-10-28 Chinese,medium,
cbtsp1..5,Metal Board / Slate / Old scroll / Parchment / Open Sea Treasure Map Pieces,金属板 / 石板 / 纸卷 / 羊皮卷,quest_token,map fragment,bag,,,,,,,,,,,,,,,,,,land monsters; hooked captains; high-sea sparkles; quests; shipwreck floaters; Athens tavern NPC sells 6 parchment,"same material + type (A-D) combine at Barcelona treasure expert: 6→L1 54000; 12→L2 216000; 24→L3 864000; 50→L4 3750000; 60→random 5400000",not shown in source,https://hhsj.52pk.com/shtml/20050429/28995.shtml,2005-04-29 Chinese,medium,open-sea piece type not covered\[5\]
OceanTreasureMap1,Level 1 Treasure Map in Open Sea,1级藏宝图,quest_token,treasure map,bag,,,,,,,,,,,,,,,,,,combining 6 fragments,"search costs 20 SP; appraisal by tavern appraisers costs 200,000; can be viewed any number of times until dug",not shown in source,https://hhsj.52pk.com/shtml/20050429/28995.shtml,2005-04-29 Chinese,medium,open-sea specifics not documented\[5\]
IDName00004405,Devil's Flask,魔怪之瓶,quest_token,treasure,bag,,,,,,,,,,,,,,,,,,Level 4 treasure map (guardian),+100 HP per use; 4000 uses,not shown in source,https://hhsj.52pk.com/shtml/20050429/28995.shtml,2005-04-29 Chinese,medium,\[5\]
IDName00004406,Crystal Shoe,水晶鞋,quest_token,treasure,bag,,,,,,,,,,,,,,,,,,treasure map,faster walking speed,not shown in source,https://hhsj.52pk.com/shtml/20050429/28995.shtml,2005-04-29 Chinese,medium,\[5\]
IDName00004403,Magical Flute,魔笛,quest_token,treasure,bag,,,,,,,,,,,,,,,,,,treasure map,attracts monsters,not shown in source,https://hhsj.52pk.com/shtml/20050429/28995.shtml,2005-04-29 Chinese,medium,\[5\]
IDName00004394,Mask of Prince Lanting,,quest_token,treasure (jewellery-class),,,,,,,,,,,,,,,,,,,Level 4 Treasure Map,,not shown in source,https://vc.forum.igg.com/topic?ctid=53779,IGG forum Jewelry Guide (undated),low,treasure jewellery never loses durability
IDName00004401,Crown of Thorns,荆刺圣冠,quest_token,treasure (jewellery-class),,,,,,,,,,,,,,,,,,,Level 4 Treasure Map; related quest in Lisbon,,not shown in source,https://vc.forum.igg.com/topic?ctid=53779,IGG guide (undated) + 52pk 2005-04-29,low,\[5\]
IDName_CJ002183,Superfine Mould,特级铸模,material,material,bag,,,,,,,,,,,,,,,,,,,1 per Dragon weapon and per Hurricane bone weapon,not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,medium,English name confirmed by vco.my1.ru IGG recipe\[2\]
IDName_CJ002182,Superfine clothing pattern,特级衣模,material,material,bag,,,,,,,,,,,,,,,,,,,1 per Dragon armour / 炎凤 / 龙鳞 armour,not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,medium,\[2\]
IDName00013026,Horn of Palladium,守护兽犄角,material,material,bag,,,,,,,,,,,,,,,,,,,"Flame 1 / Green 2 / Gold 3 / White 4 / Black 5 per Dragon weapon; 10 per Hurricane bone weapon",not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,medium,\[2\]
IDName00013028,Fur of Palladium,守护兽皮,material,material,bag,,,,,,,,,,,,,,,,,,,"1-5 per Dragon armour/helm by tier; 5 per 炎凤 piece; 10 per 龙鳞 piece",not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,medium,\[2\]
IDName00003844,Level 10 Cloth,10布,material,material,bag,,,,,,,,,,,,,,,,,,,"Dragon armour 100/120/140/160/180; Dragon helm 50/60/70/80/90",not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,medium,\[2\]
CJ002217,Perfect hide,完美的兽皮 (probable),material,material,bag,,,,,,,,,,,,,,,,,,,1 per 炎凤 piece; 3 per 龙鳞 piece,not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,low,name mapping by meaning\[2\]
CJ002218,High class chine,完美的脊骨 (probable),material,material,bag,,,,,,,,,,,,,,,,,,,3 per Hurricane bone weapon,not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,low,chine = spine\[2\]
CJ001272,Musa cloth,蕉麻布 (probable),material,material,bag,,,,,,,,,,,,,,,,,,,30 per 炎凤 piece; 60 per 龙鳞 piece,not shown in source,https://hhsj.52pk.com/shtml/20070724/167143.shtml,2007-07-24 Chinese,low,Musa textilis = abaca; Poacynum cloth may be the paired 白麻布 (unverified)\[2\]
```

## Table 2 — equipment_rules_part2

| topic | rule | value | source_url | source_date_or_version | confidence | notes |
|---|---|---|---|---|---|---|
| Refined (改良) gear binding | Tortuga Refined weapons/armour are equip-bound | 装备绑定 | https://hhsj.52pk.com/shtml/20071031/209012.shtml | 2007-10-28 Chinese | medium\[1\] | |
| Shop weapons Lv61-91 | Tortuga-sold 61/71/81/91 weapons cannot be repaired | 不可维修; 58.5万/80万/100万/120万 | same | 2007-10-28 | medium | sea-battle clothes 61-91 "可维修" at 82.5万/130万/180万/270万\[1\] |
| Refined armour ladder | 改良皇家骑士甲 / 圣殿骑士甲 / 王者战甲 / 战神护甲 | Sea battle 65/75/85/95; def 91/125/155/200; dodge 20/35/40/45; durability 1890; 82.5万/130万/180万/270万 | same | 2007-10-28 | medium | body armour, not in key list; supports Knight/Templar/Lord/Ares naming\[1\] |
| Weapon repair | Player-crafted weapons can be repaired; others need Almighty Repair Kits; blacksmith repair lowers max durability permanently | Almighty repair kit = 10 Common Treasure redeemed vouchers (Fandom "Treasure Exchange Commissioner", row 17) | https://voyagecentury.fandom.com/wiki/Weapon | Fandom (later) | low | Fandom "Weapon": "Originally, guns were not losing durability. This was changed later in Atlantis version." No silver price found |
| Treasure jewellery | Do not lose durability; never need repair; obtained by digging treasure maps (since alpha) | — | https://vc.forum.igg.com/topic?ctid=53779 | IGG forum guide, undated | low\[7\] | |
| Black Skeleton jewellery | Always dropped on death; unbound; cannot be stored; Pirate nationality; Sea battle 100 + Bare-hand 100 | 死亡必掉 / 无绑定 / 不能储存 | https://hhsj.52pk.com/shtml/20070731/169841.shtml | 2007-07-31 Chinese | medium\[8\] | |
| Unique-slot jewellery | Demon Skull (攻+50 命中+20) and Iron Mask (防+50 躲闪+20): only 1 equipped at a time, any jewellery slot | 可同时装备1个; 可放在任意位置 | same | 2007-07-31 | medium | cash-shop items\[8\] |
| Figurehead upgrade | When figurehead EXP is full, upgrade at shipyard for metal + timber + silver; failures limited, then destroyed | costs not stated | http://vc.woniu.com/xsrm/cjwt.html | woniu FAQ (later) | low | 17173 guide/14 says the same (undated)\[9\]\[10\] |
| Figurehead EXP | Gained from sailing, trading, exploring and sea battle | — | http://hhsj.17173.com/guide/14.htm | 17173 (undated, early) | medium\[10\]\[11\] | |
| Treasure digging | Each search costs 20 SP; guarded treasures in suburbs/dungeons, none in city/dock | 20 SP | https://hhsj.52pk.com/shtml/20050429/28995.shtml | 2005-04-29 | medium\[5\] | |
| Dragon weapon tiers | Flame=51 refined, Green=54, Gold=57, White=61, Black=64/Refined 95-tier | see Table 1 | https://hhsj.52pk.com/shtml/20070724/167143.shtml | 2007-07-24 | medium | IGG English recipe uses Black Gold 15/20 instead of "10级金属" (vco.my1.ru)\[2\]\[4\] |

## Table 3 — ship_equipment_tables_part2 (Tortuga shipyard, Chinese 2007-10-28)

All rows come from https://hhsj.52pk.com/shtml/20071031/209012.shtml (2007-10-28, Chinese server), confidence medium. No need_stunt values were given.

| kind | level | name | stats | durability | price | notes |
|---|---|---|---|---|---|---|
| cannon | 7 | 破伐火炮 | weight 3, atk 16, range 150, angle 90, reload 5000 | | 18000\[1\] | |
| cannon | 8 | 飓风火炮 | weight 3, atk 17, range 150, angle 90, reload 5000 | | 25000\[1\] | |
| cannon | 9 | 破伐火炮 (sic) | weight 3, atk 18, range 150, angle 90, reload 5000 | | 35000 | name repeated on page, likely typo\[1\] |
| cannon | 10 | 霸者火炮 | weight 3, atk 19, range 150, angle 90, reload 5000 | | 45000\[1\] | |
| cannon (rapid) | 7 | 破伐速射炮 | weight 3, atk 8, range 150, angle 90, reload 2000 | | 18000\[1\] | |
| ram | 7 | 泰坦撞角 | weight 50, ram 32 | 12500 | 18000\[1\] | |
| ram | 8 | 雷霆撞角 | weight 50, ram 34 | 15500 | 25000\[1\] | |
| ram | 9 | 巨怪撞角 | weight 50, ram 37 | 25500 | 35000\[1\] | |
| ram | 10 | 海神撞角 | weight 50, ram 40 | 32500 | 45000\[1\] | |
| grapple | 7/8/9/10 | 钩子 | — | | 18000/25000/35000/45000\[1\] | |
| ship armour (IDName00004052 family) | 7/8/9/10 | 船护甲 | — | | 585000/800000/1000000/120000 | Lv10 "120000" is probably a typo for 1,200,000\[1\] |
| healing kit | 初/中/高 | 治愈包 | 10s×2/s; 15s×5/s; 20s×10/s | | 5000/30000/100000 | cash-shop Lv1 sailor heal box listed at 500万\[1\] |
| first-aid kit | 初/中/高 | 急救包 | 1s 10 / 50 / 100 pts | | 5000/30000/100000 | the same page lists a second set: 100/250/500 pts at the same prices (conflict)\[1\] |
| repair kit | 初/中/高 | 修理包 | — | | 500/3W/10W\[1\] | |
| fishing net | 61 | 渔网 | — | | 70000\[1\] | |
| ship item (not keyed) | — | 霸者之证 | hull 10000, sail 10000, square-sail power 20, sailors 200, cannons 50, load 200; stacks ×3 per ship | | | https://hhsj.52pk.com/shtml/20071211/231653.shtml, 2007-11-28 official copy\[12\] |

Figurehead upgrade costs above Sea Horse, and the purpose of masts/helms, remain unknown. "Armour" (IDName00004301) is still unresolved.

## Table 4 — jewellery_tables_part2

| name | chinese_name | slot | level | bonuses | price | obtained_from | source_url | source_date_or_version | confidence | notes |
|---|---|---|---|---|---|---|---|---|---|---|
| Thorned Necklace / Amulet / Finger Ring (EspRes000421-423) | | neck/amulet/ring | Barehand 95 | Land set | Evidence of Hunt 700 / 700 / 700 | Jewelry Exchanger, Lisbon [10/21] | https://vc.forum.igg.com/topic?ctid=53779 | IGG guide, undated | low | NPC later removed\[7\]\[13\] |
| Defensive Necklace / Signet / Finger Ring (EspRes000424-426) | | | Bare Hand 95 | Land set | EoH 700 / 700 / 500 (current guide) vs EoH 300 / 300 / 200 (older cached guide, vc.forum.igg.com/topic?fcid=83&ctid=53779) | same | same | undated | low | Conflict: the older cached guide gives Magical Defense as 700/700/500, so the 700/700/500 row may belong to Magical Defense |
| Cursed Necklace / Signet / Finger Ring (EspRes000433-435) | | | Bare Hand 115 | Land set | EoH 2000 / 2000 / 1500 | same | same | undated | low | a second Cursed necklace (profession 140) exists\[7\] |
| Favored Necklace / Signet / Finger Ring (EspRes000439-441) | | | | Land, active-skill set | EoH 200 / 200 / 150 | same | same | undated | low\[14\] | |
| Starring Necklace / Signet / Finger Ring (EspRes000436-438) | | | | Sea set | EoH 300 / 300 / 200 | same | same | undated | low\[14\] | |
| Far-watching Necklace (EspRes000420) / Exploring Finger Ring (EspRes000419) | | neck / ring | | Sea; raise discovery rate | EoH 100 / 50 | same | same | undated | low | discovery effect from Fandom "Discovering"\[14\]\[15\] |
| Fighting Necklace / Amulet / Ring (EspRes000427-429) | | | | Land, passive-skill set | — | listed under Hunting-Event / High-Sea pirate boss drops (ambiguous) | same | undated | low\[13\] | |
| Magical Defense set (430-432); Attractive Pendant/Chest Badge/Finger Ring (451-453) | | | | Land | Magical Defense: EoH 700 / 700 / 500 (older cached guide); Attractive: no cost visible | listed | same | undated | low | Magical Defense cost from vc.forum.igg.com/topic?fcid=83&ctid=53779 |
| Pure Gold Mask (EspRes000015) | | | | treasure jewellery, no durability loss | — | Level 3 Treasure Map | same | undated | low\[7\]\[14\] | |
| Inhumanity ring (EspRes000210) | 残暴之戒 | ring | Sea battle 110 + Bare-hand 110 | 攻+25 防+35 命中+20 躲闪+10 生命+500 精力+50 伤害上限5 持续伤害15/几率5/时间10 攻速5 | — | — | https://hhsj.52pk.com/shtml/20070731/169841.shtml | 2007-07-31 Chinese | medium | equip-bound\[8\] |
| Lens's eye (EspRes000209) | 朗斯之眼 | | 110 / 110 | 攻+40 防+50 命中+25 躲闪+10 生命+1000 精力+100 伤害上限5 暴击5 移速+15% | — | — | same | 2007-07-31 | medium | agrees with Part 1\[8\] |
| Rwan's amulet (EspRes000208) | 罗恩的护符 | amulet | 110 / 110 | as Lens's eye but with 被动技能发动率5 instead of 暴击5 | — | — | same | 2007-07-31 | medium | agrees with Part 1\[8\] |

The metal and gem ladders (EspRes001001-001099) have no stats in any reachable source. The 52pk 白船 Diamond/Gold/Sapphire/Ruby jewellery (Eloquence 61-91) are different items and should not be mapped to them.\[8\]

## Coverage report

| family | keys | covered (any new fact) | with stats |
|---|---|---|---|
| quest_weapon | 42 | 3 (level 31 only) | 0 |
| named_weapon | 31 | 30 | 14 (13 Refined + Sword of Damocles) |
| quest_armour_hat | 90 | 0 | 0 |
| armour_hat | 24 | 17 (8 helmets, Pilot, Guardian, Executer?, Challenger, Patroller, Punisher, Officer?, Timur, Mulan) | 3 (Female Pilot, Male Guardian, Female Executer?) |
| jewellery_or_relic | 57 | 27 | 3 (cross-checks) |
| ship_equipment | 6 | 1 (Ship Armour prices) | 1 |
| quest_token_box_or_key | 63 | 13 | — |
| material_or_misc | 151 | 8 | — |
| discovery_logbook | 1,084 | 0 | — |

**Sources used:**
- hhsj.52pk.com: 209012 (2007-10-28), 169841 (2007-07-31), 167143 (2007-07-24), 28995 (2005-04-29), 231653 (2007)
- vc.forum.igg.com Jewelry Guide 53779 and Weapons database 56228 (search snippets only)
- vco.my1.ru (IGG recipe quote)
- vc.woniu.com zbdj_ssd.html (c. 2013): Old/Superior 长刀 rows only, e.g. 31 白银长刀[破旧] 89/162/42 and 41 钨钢长刀[破旧] 107/194/47\[16\]
- hhsj.17173.com item/03 (early 短剑 4 / 1300 ... 长剑 26 / 127000)\[17\]
- voyagecentury.fandom.com

**Unreachable:**
- vc.igg.com/getting/*, vc.igg.com/newera.php and vc.forum.igg.com: robots.txt unreadable, so fetches were refused.
- Wayback 2009 snapshots of vc.igg.com were not retried within this budget.
- RageZone was not attempted.

**Remaining gaps:**
- Ordinary quest weapon stats.
- All quest armour/hat numbers in IGG English.
- Metal/gem jewellery ladders.
- Named-set bonuses.
- Almighty Repair Kit silver price (Fandom gives only a cost of 10 Common Treasure redeemed vouchers).
- Figurehead costs.
- Mast/helm use.
- Box/sack contents (Santa, Guild/Fleet rewards).
- Most material prices.
- All item icons: no source showed a verifiable icon.
- Logbook pattern row.

## Caveats
- Several English↔Chinese mappings are inferences from tier position or meaning and are flagged "probable"/"unverified" in the rows: Barbed Axe, Gigantic Sword, Dragon Edge, Executer/Officer, Moxie.
- The Tortuga list is from the Chinese 3rd-chapter patch (Oct 2007), not IGG 0.70. For context, IGG's English version opened worldwide on 22/12/2006 (GameFAQs VKen85 FAQ; Wikipedia) and the Chinese server launched on 2005-12-08 (Baidu Baike). The Tortuga 改良 versions may differ from IGG "Refined" drops, as the Falchion 54 vs 65 conflict shows.
- IGG forum material is undated and quoted only from search snippets, so wording may be truncated.

## Sources

1. [\[综合经验\] 海盗城-托尔蒂城揭密\_52pk航海世纪国际版攻略经验](https://hhsj.52pk.com/shtml/20071031/209012.shtml)
2. [\[综合经验\] 龙系列材料包括101和111\_52pk航海世纪国际版攻略经验](https://hhsj.52pk.com/shtml/20070724/167143.shtml)
3. [Voyage Online](http://vc.forum.igg.com/topic?ctid=56228&fcid=59&fcp=60&p=5)
4. [Dragon Weapon - Форум](https://vco.my1.ru/forum/9-46-1)
5. [\[综合经验\]最新藏宝图寻宝攻略\_52pk航海世纪国际版攻略经验](https://hhsj.52pk.com/shtml/20050429/28995.shtml)
6. [List of weapons](https://voyagecentury.fandom.com/wiki/List_of_weapons)
7. [Voyage Online](https://vc.forum.igg.com/topic?ctid=53779)
8. [\[综合经验\] 首饰属性\_52pk航海世纪国际版攻略经验](https://hhsj.52pk.com/shtml/20070731/169841.shtml)
9. [航海世纪官方网站—全球首款3D航海网游大作—蜗牛出品，必属精品。](http://vc.woniu.com/xsrm/cjwt.html)
10. [17173.com网络游戏:《航海世纪》专区](http://hhsj.17173.com/guide/14.htm)
11. [首像升级\_\_新浪游戏\_新浪网](http://games.sina.com.cn/o/z/hhsj/2005-01-14/198482.shtml)
12. [“霸者之证” 航海革新版大炮巨舰时代\_52pk航海世纪国际版新闻公告](https://hhsj.52pk.com/shtml/20071211/231653.shtml)
13. [Voyage Online](http://vc.forum.igg.com/topic?fcid=83&ctid=53779)
14. [Voyage Online](http://vc.forum.igg.com/topic?ctid=53779&fcid=83)
15. [Discovering](https://voyagecentury.fandom.com/wiki/Discovering)
16. [航海世纪官方网站—全球首款3D航海网游大作—蜗牛出品，必属精品。](https://vc.woniu.com/jjzl/zbdj_ssd.html)
17. [17173.com网络游戏:《航海世纪》专区](https://hhsj.17173.com/item/03.htm)
