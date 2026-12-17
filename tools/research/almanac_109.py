"""Parse the fan "VCO Almanac" (Cangoo, German/English community tool; 1.05 full install 2008-11/12, 1.09 update
2009-03-18) into normalized CSVs under data/game/research-070/almanac-109/.

The Almanac is UNTRUSTED DATA: this script only reads its Data/*.data text files and BossCalculator.xls. It never runs or
loads anything from the Almanac folders (no .exe, no .dll). Run it with an isolated interpreter, from outside that folder:

    python -I tools/research/almanac_109.py <research_almanac_109 folder> [<output folder>]

<folder> holds full105/"VCO Almanac" and upd109/"VCO Almanac" (the unpacked WinRAR SFX installers). The 1.09 update
replaces a 1.05 file of the same name; files only in 1.05 are kept. BossCalculator.xls needs xlrd (optional: add its
folder with --pylib <dir>).

.data format: line 1 the row count, line 2 a comma header ending in ",*", then one field per line, "*" ends a record
(a few files have no header: handled one by one below). Text is cp1252. Numbers use German grouping ("3.920" = 3920);
"30.00"-style values with two decimals are decimals.

Raw files and the Grafik/*.tgx icons are never copied into the repository: only these derived CSVs.
"""
import csv
import datetime
import os
import re
import sys

SOURCE = "VCO Almanac 1.09 (2008)"

# file -> (output csv, content, language)
FILES = {
    "Gegner.data": ("monsters.csv", "land monsters: kind, place, level, kill EXP, drops, attack/defence/accuracy/dodge, map X/Y, authentication object", "en"),
    "Piratenbosse.data": ("pirate_bosses.csv", "named pirate bosses at sea: X/Y, HP, attack/defence/accuracy/dodge, hull/sail/sailors, drops, respawn, world map X/Y", "en"),
    "NamedPiraten.data": ("named_pirates.csv", "two named pirates (older copy of Piratenbosse rows, German drops)", "de"),
    "Hochseebosse.data": ("high_sea_bosses.csv", "high-sea bosses: route, look, spawn time, reinforcements, reward, requirement", "en"),
    "Entdeckungen.data": ("discoveries.csv", "discoveries: nearest port, name, type, level, X/Y", "en"),
    "Schaetze.data": ("treasures.csv", "art treasures: level, silver, reputation, where found", "en"),
    "Schatzsachen.data": ("treasure_items.csv", "treasure equipment/articles: level, requirement, use, where found", "en"),
    "Schatzfundorte.data": ("treasure_spots.csv", "one treasure dig spot with coordinates", "en"),
    "Personen.data": ("npcs.csv", "NPC names with their city (and city part)", "en"),
    "Herrscher.data": ("rulers.csv", "city rulers by kingdom with map coordinates", "en"),
    "Gutachter.data": ("appraisers.csv", "treasure/discovery appraisers (identifiers) per city with where they stand", "en"),
    "Staedte.data": ("cities.csv", "cities: kingdom, 6 trade goods, plants, mobs, specials, world map X/Y, identifier, services, fishing, planting area", "en"),
    "Staedtekarten.data": ("city_maps.csv", "map names with an index (the Almanac's map picture group)", "en"),
    "Waren.data": ("goods.csv", "trade goods: level, weight, kind", "en"),
    "CityItems.data": ("city_items.csv", "guild city shop articles: commerce requirement, amount, price, guild rank, cities", "en"),
    "Schmied.data": ("weapons.csv", "blacksmith weapons: type, level, foundry level, requirement, attack, accuracy, HP, SP, specials, drawing source, prices, materials, craft EXP", "en+de"),
    "Schneider.data": ("outfits.csv", "tailor outfits and hats: level, sewing level, requirement, defence, dodge, HP, SP, specials, where, prices, materials, craft EXP", "en+de"),
    "Schmuck.data": ("jewellery.csv", "jewellery: level, drop source, type, attack/defence/dodge/accuracy/HP/SP, special, durability, requirement", "en+de"),
    "Refining.data": ("refining.csv", "purified (refined) weapons: base, treasures, silver, NPC, requirement, stats", "en"),
    "Alchemie.data": ("alchemy.csv", "alchemy recipes: level, craft EXP, materials, effect, recipe source", "en"),
    "Kanonen.data": ("cannons.csv", "crafted cannons: level, attack, range, angle, load time, materials, drawing source, craft EXP", "en"),
    "Galionsfiguren.data": ("figureheads.csv", "figureheads: level, bonuses (hull, sail, load, sailors, cannon, fire/smoke/storm resistance), materials, drawing source, craft EXP", "en"),
    "Schiffspanzer.data": ("ship_armour.csv", "ship armour: level, requirement, durability, damage reductions, materials, drawing source, craft EXP", "en"),
    "Schiffumbau.data": ("ship_rebuild.csv", "ship rebuild: where, price, requirements, materials, cannons/hull/sail/load", "en"),
    "Enterhaken.data": ("hooks.csv", "grappling hooks: level, supplier, price, durability, distance, requirement, smoke time", "en+de"),
    "Rammsporn.data": ("rams.csv", "rams: supplier, level, price, force, durability, requirement", "en"),
    "SkizzenKleidung.data": ("drawings_outfits.csv", "outfit drawings: skill requirement, name, level, city, price", "en"),
    "SkizzenWaffen.data": ("drawings_weapons.csv", "weapon drawings: skill requirement, name, level, city, price", "en"),
    "Formen.data": ("moulds.csv", "moulds and clothing patterns: seller, price", "en"),
    "Kalt-ParaBretter.data": ("ingots.csv", "cold ingot / paradise board compounds: materials", "en"),
    "Anstrichfarben.data": ("dyes.csv", "dyes and paint: cities", "en"),
    "Items.data": ("tools.csv", "tools and shop articles: level, cities, silver, type, requirement", "en+de"),
    "Abenteuerbundquests.data": ("quests_adventure.csv", "Adventure Alliance quests: city, requirement, silver, reward, reputation, task", "en"),
    "Kriegsbundquests.data": ("quests_ares.csv", "Ares (war) Alliance quests: city, land/sea requirement, reward, reputation, silver, special reward, task", "en"),
    "Handelsquests.data": ("quests_merchant.csv", "Merchant Guild quests: city, eloquence requirement, EXP, silver, reputation, reward, goods", "en"),
    "Handwerksquests.data": ("quests_labour.csv", "Labour (craft) Guild quests: city, requirement, silver, reputation, reward, title, materials", "en"),
    "AllgemeinQuests.data": ("quests_general.csv", "general/story quests: city, starting NPC, EXP, reputation, silver, title, route", "en"),
    "Spezialquests.data": ("quests_special.csv", "special quests: city, NPC, requirement, reward, description", "en"),
    "Abilityquest.data": ("quests_ability.csv", "skill (ability) quests: city, NPC, requirement, reward, description", "en"),
    "Exp.data": ("skill_exp.csv", "skill EXP per level (1-120) with stunt points and unlocked sub-skills", "en"),
    "Exp2.data": ("exp2.csv", "second EXP table (100 levels: 12n+6 per level, cumulative)", "-"),
    "Haustiere.data": ("pets.csv", "tameable animals: place, tame food, use distance, catch time, catch chance, item-mall price", "en"),
    "Tamefood.data": ("tame_food.csv", "tame food per animal: distance, catch time, chance, item-mall price", "en"),
    "Jagdobjekte.data": ("hunting_items.csv", "hunting materials: level, dropped by, cities", "en"),
    "Fische.data": ("fish.csv", "fish: level, where to fish", "en"),
    "Angelliste.data": ("fishing_rods.csv", "fishing rod recipes (German): fishing level, snails and materials", "de"),
    "Hochseefischerei.data": ("deep_sea_fishing.csv", "deep-sea fishing shoals: level and world map X/Y", "-"),
    "Schnecken.data": ("snails.csv", "snails/shells: level, found on land, found fishing", "en"),
    "Pflanzen.data": ("plants.csv", "plants: level, type, use", "en"),
    "ErzHolz.data": ("ores_timber.csv", "ores and timber: level, cities by yield (lowest, medium, highest)", "en"),
    "Pimpsteine.data": ("gems.csv", "refining gems: effect, supplier or item-mall price", "en"),
    "Kolonien.data": ("colonies.csv", "colonies: Almanac map X/Y, game X/Y, colony goods, region", "en"),
    "Kolonieanforderungen.data": ("colony_requirements.csv", "what a colony level unlocks: character article, colony level, NPC, points, technology", "en"),
    "Colonyindex.data": ("colony_index.csv", "colony index materials per level", "en"),
    "Colonyupgrade.data": ("colony_upgrade.csv", "colony upgrade per level: time, indexes, guild funds, gems, timber, metal", "en"),
    "Titel.data": ("titles.csv", "noble titles per nationality: reputation, amity, silver", "en"),
    "TitelFertigkeiten.data": ("skill_titles.csv", "skill titles at levels 11/31/51/71/91", "en"),
    "Spezialfaehigkeiten.data": ("special_skills.csv", "special (production) skills: four stunts each with descriptions", "en"),
    "Shorttips.data": ("tips.csv", "short game tips (mechanics)", "en"),
    "Guides.data": ("guides.csv", "long player guides (headline, category, source only; text not copied)", "en"),
    "Gilden.data": (None, "player guilds of 2009 (player names: not copied, counted only)", "en"),
    "Database.data": (None, "Almanac internal: which file the guild editor writes", "-"),
    "Updatevco.data": (None, "Almanac updater state (version 1.05 -> 1.09)", "-"),
    "Updatevorschau.data": (None, "Almanac update preview text", "de"),
    "Version.data": (None, "Almanac version: 'Version 1.09'", "-"),
    "MimInstall.data": (None, "Almanac installer state", "-"),
    "Skizzen.data": (None, "empty", "-"),
}

# German labels in the data ("Type for exe" etc.) -> English
GERMAN = {
    "Axt": "Axe", "Schwert": "Sword", "Säbel": "Sabre", "Saebel": "Sabre", "Speer": "Spear", "Lanze": "Lance", "Dolch": "Dagger",
    "Gewehr": "Gun", "Pistole": "Pistol", "Muskete": "Musket", "Faust": "Fist", "Hammer": "Hammer", "Stab": "Staff",
    "Anzug": "Suit", "Hut": "Hat", "Ausrüstung": "Equipment", "Adelsschmuck": "Noble jewellery", "Schmuck": "Jewellery",
    "Ring": "Ring", "Halskette": "Necklace", "Ohrring": "Earring", "Armband": "Bracelet", "Enterhaken": "Grappling Hooks",
    "Kanone": "Cannon", "Werkzeug": "Tool", "Kleidung": "Clothing", "Waffen": "Weapons", "Schiffbau": "Ship Building",
    "Kanonen": "Cannons", "Kupfer Safe": "Copper Safe", "Silber Safe": "Silver Safe", "Bei Athen": "near Athens",
    "Bei London": "near London", "Skizzen": "Drawings", "Stufe": "Level", "Angel": "Fishing Rod", "Fischen": "Fishing",
    "Kalteisen": "Cold Iron", "Paradiesholz": "Paradise Wood", "keine": "none", "ja": "yes", "nein": "no",
}
SNAILS_DE = {  # Angelliste.data snail names -> the English names of Schnecken.data / the client (best effort, [low])
    "Turbanschnecke": "Turban Shell", "Fasanschnecke": "Pheasant Shell", "behaarte Tritonschnecke": "Hairy Triton",
    "Trägerschnecke": "Carrier Shell", "Schnepfenkopf-Murex": "Snipe's Head Murex", "Tritonshorn": "Trumpet Triton",
    "Zwerghelm-Schnecke": "Dwarf Helmet Shell", "Murex mit 3 Flügeln": "Three-winged Murex",
}


def de_en(text):
    t = text
    for de in sorted(GERMAN, key=len, reverse=True):
        t = re.sub(r"(?<![A-Za-zäöüÄÖÜß])" + re.escape(de) + r"(?![A-Za-zäöüÄÖÜß])", GERMAN[de], t)
    for de, en in SNAILS_DE.items():
        t = t.replace(de, en)
    return t


def number(text):
    """German-grouped integer ("3.920", "1.000.000"), plain integer, or a decimal ("30.00", "56.5"); else ''."""
    t = (text or "").strip().replace(" ", "")
    t = re.sub(r"(?i)(pts\.?|points|minutes|min|%|x)$", "", t)
    if re.fullmatch(r"-?\d{1,3}(\.\d{3})+", t):
        return str(int(t.replace(".", "")))
    if re.fullmatch(r"-?\d+", t):
        return str(int(t))
    if re.fullmatch(r"-?\d+[.,]\d{1,2}", t):
        return t.replace(",", ".")
    return ""


def snake(name):
    s = name.strip().lower().replace("didge", "dodge").replace("0=normal 1=boss 2=questanimal 3=ultraboss", "kind")
    s = re.sub(r"[^a-z0-9]+", "_", s).strip("_")
    return s or "field"


def read(path):
    return open(path, "rb").read().decode("cp1252", errors="replace").replace("\r\n", "\n").replace("\r", "\n")


def records(text, header=True):
    lines = text.split("\n")
    fields = []
    body = lines[1:]
    if header:
        fields = [f for f in lines[1].strip().split(",")]
        if fields and fields[-1].strip() == "*":
            fields = fields[:-1]
        body = lines[2:]
    recs, cur = [], []
    for line in body:
        if line.strip() == "*":
            recs.append(cur)
            cur = []
        else:
            cur.append(line.rstrip())
    if any(x.strip() for x in cur):
        recs.append(cur)
    return fields, recs


def write(folder, name, columns, rows):
    path = os.path.join(folder, name)
    with open(path, "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f, lineterminator="\n")
        w.writerow(columns)
        for r in rows:
            w.writerow([r.get(c, "") for c in columns])
    return path


NUMERIC_HINT = re.compile(r"level|exp|silver|price|reputation|attack|defen|accuracy|dodge|hp\b|^hp|sp\b|^sp|hull|sail|sailors|load|"
                          r"cannon|durab|force|range|angle|amount|weight|coord|_x$|_y$|^x|^y|withstand|red|time|distance|amity|points|funds|"
                          r"obsidian|olivine|sapphire|eloquence|landfight|seafight|^req", re.I)


def headed(fname, fields, recs, edition):
    cols = [snake(f) for f in fields]
    seen = {}
    for i, c in enumerate(cols):  # unique names
        if c in seen:
            seen[c] += 1
            cols[i] = f"{c}_{seen[c]}"
        else:
            seen[c] = 1
    out = []
    for n, rec in enumerate(recs, 1):
        rec = (rec + [""] * len(cols))[:len(cols)] if len(rec) <= len(cols) else rec[:len(cols) - 1] + [" ".join(rec[len(cols) - 1:])]
        row = {"row": n, "edition": edition}
        for c, v in zip(cols, rec):
            v = v.strip()
            row[c] = "" if v in ("-", "?") else v
            if NUMERIC_HINT.search(c):
                row[c + "_n"] = number(v)
            if re.search(r"[äöüÄÖÜß]|\b(Axt|Anzug|Hut|Ausr|Adelsschmuck|Skizzen|Stufe|Kupfer|Silber|Bei )", v):
                row[c + "_en"] = de_en(v)
        out.append(row)
    columns = ["row", "edition"]
    for c in cols:
        columns.append(c)
        if any(c + "_n" in r and r[c + "_n"] != "" for r in out):
            columns.append(c + "_n")
        if any(c + "_en" in r for r in out):
            columns.append(c + "_en")
    return columns, out


def special(fname, text, edition):
    """Files without a header."""
    lines = [l.rstrip() for l in text.split("\n")]
    if fname == "Exp.data":
        # level n -> EXP to the next level, then a stunt-point note and a sub-skill note (triplets)
        body = lines[1:]
        rows = []
        for i in range(0, len(body) - 2, 3):
            exp = number(body[i])
            if exp == "":
                continue
            rows.append({"level": len(rows) + 1, "exp_to_next": exp, "stunt_point": body[i + 1].strip(), "unlocks": body[i + 2].strip(), "edition": edition})
        return ["level", "exp_to_next", "stunt_point", "unlocks", "edition"], rows
    if fname == "Exp2.data":
        # level 1 is the first line after the count (its cumulative is itself), then (EXP, cumulative) pairs; "0 0" ends it
        body = [l.strip() for l in lines[1:] if l.strip()]
        pairs = [(body[0], body[0])] + [(body[i], body[i + 1]) for i in range(1, len(body) - 1, 2)]
        rows = [{"level": k + 1, "exp_to_next": p[0], "cumulative": p[1], "edition": edition} for k, p in enumerate(pairs) if p[0] != "0"]
        return ["level", "exp_to_next", "cumulative", "edition"], rows
    if fname == "Formen.data":
        body = lines[2:]
        rows = [{"name": body[i].strip(), "seller": body[i + 1].strip(), "price": body[i + 2].strip(), "price_n": number(body[i + 2]), "edition": edition}
                for i in range(0, len(body) - 2, 3) if body[i].strip()]
        return ["name", "seller", "price", "price_n", "edition"], rows
    if fname == "Staedtekarten.data":
        body = lines[2:]
        rows = [{"map": body[i].strip(), "index": body[i + 1].strip(), "edition": edition} for i in range(0, len(body) - 1, 2) if body[i].strip()]
        return ["map", "index", "edition"], rows
    _, recs = records(text, header=False)
    if fname == "Hochseefischerei.data":
        rows = [{"shoal_level": r[0], "worldmap_x": r[1], "worldmap_y": r[2], "edition": edition} for r in recs if len(r) >= 3]
        return ["shoal_level", "worldmap_x", "worldmap_y", "edition"], rows
    if fname == "Schatzfundorte.data":
        rows = [{"city": r[0], "treasure": r[1], "x": r[2], "y": r[3], "edition": edition} for r in recs if len(r) >= 4]
        return ["city", "treasure", "x", "y", "edition"], rows
    if fname == "Angelliste.data":
        rows = []
        for r in recs:
            rows.append({"rod_de": r[0], "rod": de_en(r[0]), "requirement_de": r[1], "requirement": de_en(r[1]),
                         "materials_de": " | ".join(r[2:]), "materials": " | ".join(de_en(x) for x in r[2:]), "edition": edition})
        return ["rod", "requirement", "materials", "rod_de", "requirement_de", "materials_de", "edition"], rows
    if fname == "NamedPiraten.data":
        cols = ["name", "level", "place", "x", "y", "hp", "attack", "defense", "accuracy", "dodge", "hull", "sail", "sailors", "drop", "specials"]
        rows = []
        for r in recs:
            row = dict(zip(cols, (r + [""] * 15)[:15]))
            row["place_en"] = de_en(row["place"])
            row["drop_en"] = de_en(row["drop"])
            row["edition"] = edition
            rows.append(row)
        return cols + ["place_en", "drop_en", "edition"], rows
    return None, None


def boss_calculator(path, pylib):
    if pylib:
        sys.path.insert(0, pylib)
    try:
        import xlrd  # noqa
    except ImportError:
        return None
    book = xlrd.open_workbook(path, on_demand=True)
    sheet = book.sheet_by_name("Total Week")
    names = [str(c.value).strip() for c in sheet.row(2)]
    first = sheet.row(4)
    rows = []
    for col, name in enumerate(names):
        if not name or col < 1:
            continue
        interval = first[col - 1].value if col >= 1 else ""
        try:
            days = float(sheet.row(5)[col - 1].value)
        except (TypeError, ValueError):
            continue
        rows.append({"boss": name, "respawn_days": f"{days:.6f}", "respawn_minutes": round(days * 1440),
                     "respawn_hhmm": f"{int(days * 24)}:{round(days * 1440) % 60:02d}", "sheet": "Total Week"})
    return rows


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    pylib = sys.argv[sys.argv.index("--pylib") + 1] if "--pylib" in sys.argv else None
    if pylib in args:
        args.remove(pylib)
    root = os.path.abspath(args[0])
    here = os.path.dirname(os.path.abspath(__file__))
    out = os.path.abspath(args[1]) if len(args) > 1 else os.path.join(here, "..", "..", "data", "game", "research-070", "almanac-109")
    os.makedirs(out, exist_ok=True)
    found = {}
    for edition in ("full105", "upd109"):
        d = os.path.join(root, edition, "VCO Almanac", "Data")
        for f in sorted(os.listdir(d)):
            if f.endswith(".data"):
                found[f] = (os.path.join(d, f), "1.09" if edition == "upd109" else "1.05")
    inventory = []
    for fname, (path, edition) in sorted(found.items()):
        csvname, content, lang = FILES.get(fname, (None, "unknown", "?"))
        text = read(path)
        mtime = datetime.datetime.fromtimestamp(os.path.getmtime(path)).strftime("%Y-%m-%d")
        declared = text.split("\n")[0].strip() if text.strip() else "0"
        parsed, fields = "", ""
        if csvname:
            columns, rows = special(fname, text, edition)
            if columns is None:
                hdr, recs = records(text)
                columns, rows = headed(fname, hdr, recs, edition)
                fields = len(hdr)
            if fname == "Guides.data":  # headline, category, source only
                rows = [{"row": r["row"], "edition": edition, "headline": r.get("headline", ""), "category": r.get("category", ""), "source": r.get("source", "")} for r in rows]
                columns = ["row", "edition", "headline", "category", "source"]
            write(out, csvname, columns, rows)
            parsed = len(rows)
        elif fname == "Gilden.data":
            parsed = len(records(text)[1])
        inventory.append({"file": fname, "edition": edition, "file_date": mtime, "declared_rows": declared, "parsed_rows": parsed,
                          "fields": fields, "language": lang, "content": content, "csv": csvname or ""})
    xls = os.path.join(root, "upd109", "VCO Almanac", "Data", "BossCalculator.xls")
    rows = boss_calculator(xls, pylib) if os.path.exists(xls) else None
    if rows:
        write(out, "boss_respawn.csv", ["boss", "respawn_days", "respawn_minutes", "respawn_hhmm", "sheet"], rows)
    inventory.append({"file": "BossCalculator.xls", "edition": "1.05/1.09 (same file)", "file_date": "2008-10-10",
                      "declared_rows": "", "parsed_rows": len(rows) if rows else "", "fields": "", "language": "en+de",
                      "content": "pirate-boss spawn calculator: weekly first spawn and the cycle of 5 bosses, plus boss guides (by Melquito, Flauschi, GameSpy; text not copied)",
                      "csv": "boss_respawn.csv" if rows else ""})
    write(out, "inventory.csv", ["file", "edition", "file_date", "declared_rows", "parsed_rows", "fields", "language", "content", "csv"], inventory)
    print(f"{len(inventory)} files -> {out}")


if __name__ == "__main__":
    main()
