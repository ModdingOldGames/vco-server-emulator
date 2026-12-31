#!/usr/bin/env python3
"""Builds the English source catalogues of the translation tables (docs/i18n.md).

  python tools/i18n/extract.py [--client <OpenVCO2007Client repo>] [--only company-quests|achievements]

Writes data/i18n/en/<catalogue>.json: flat JSON objects, key = the English text the game shows (or a template with
{0}, {1} holes for text built at run time), value = the same English. Translations in data/i18n/<lang>/ use the same
keys. Catalogues:
  system     hard-coded server text (src/VoyageCentury.Core): system messages, dialogue options, boxes, notices
  bots       what the bots say (src/OpenVCO.Bots)
  names      NPC names and titles, monster names, quest categories (data/game, generated)
  dialogue   NPC greetings and menu options (data/game/npcs.json, generated/npcs.json)
  quests     quest names, offers, journal, turn-in and ending texts (data/game/quests.json, generated/quests.json)
  overland-names  people, places, articles and effects of the overland expeditions
  company-quests  the companies one joins and the tutorial's steps to them: quests with their conversations, people, ranks, articles, doors, opponents and ships
             (data/game/company-quests.json, tutorial-steps.json, companies.json, company-articles.json, story-monsters.json, sea-battles.json and the rooms and ways
             of the stories); a text another catalogue has stays there
  achievements  names, conditions and categories of the achievements (data/game/achievements.json)
  chatter    town chatter (data/game/town-chatter.json), what beggars and monks say (devout.json "Speech") and the gossip templates of TownLife.cs
  codex      Codex pages and guide tables (Data/Codex, Data/GuideTables.*.cs)
  guides     the Captain's Handbook guides shown in the Codex (docs/guides/*.md), one key per paragraph
  client-ui  hard-coded client UI text (OpenVCO2007Client Assets/OpenVCO) and the texts of the player's own scripts
             (PLAYER_SCRIPTS), when --client is given
The keyed tables (strings: namelist keys; clienttext: NpcMenuStr/task.ini keys) are not built here: their English is
data/game/generated/strings.json and the user's 0.70 install.
"""
import json, os, re, sys, glob, argparse

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))

# ---------------------------------------------------------------- C# string literals

def lex_strings(src):
    """Yields (line, kind, pieces) for each string literal; pieces = list of str (literal text) and None (a hole)."""
    i, n, line = 0, len(src), 1
    while i < n:
        c = src[i]
        if c == '\n': line += 1; i += 1; continue
        if src.startswith('//', i):
            j = src.find('\n', i); i = n if j < 0 else j; continue
        if src.startswith('/*', i):
            j = src.find('*/', i + 2); seg = src[i:(n if j < 0 else j + 2)]; line += seg.count('\n'); i += len(seg); continue
        if c == "'":
            j = i + 1
            while j < n and src[j] != "'":
                j += 2 if src[j] == '\\' else 1
            i = j + 1; continue
        m = re.match(r'(\$+)?(@)?(\$+)?("""+|")', src[i:i + 8])
        if m and (m.group(1) or m.group(2) or m.group(3) or c == '"'):
            dollars = len(m.group(1) or '') + len(m.group(3) or '')
            verbatim = bool(m.group(2)); quote = m.group(4)
            start_line = line
            j = i + m.end()
            raw = len(quote) >= 3
            pieces, buf = [], []
            while j < n:
                ch = src[j]
                if raw and src.startswith(quote, j): j += len(quote); break
                if not raw and ch == '"':
                    if verbatim and src.startswith('""', j): buf.append('"'); j += 2; continue
                    j += 1; break
                if ch == '\n': line += 1
                if not verbatim and not raw and ch == '\\' and j + 1 < n:
                    e = src[j + 1]
                    esc = {'n': '\n', 't': '\t', 'r': '\r', '0': '\0', '"': '"', "'": "'", '\\': '\\', 'b': '\b'}
                    if e == 'u': buf.append(chr(int(src[j + 2:j + 6], 16))); j += 6; continue
                    if e == 'x':
                        k = j + 2
                        while k < n and k < j + 6 and src[k] in '0123456789abcdefABCDEF': k += 1
                        buf.append(chr(int(src[j + 2:k], 16))); j = k; continue
                    buf.append(esc.get(e, e)); j += 2; continue
                if dollars and ch == '{':
                    if not raw and src.startswith('{{', j): buf.append('{'); j += 2; continue
                    # a hole: skip to the matching brace (strings inside are skipped as whole literals)
                    depth, k = 0, j
                    while k < n:
                        if src[k] == '{': depth += 1
                        elif src[k] == '}':
                            depth -= 1
                            if depth == 0: break
                        elif src[k] == '"':
                            k += 1
                            while k < n and src[k] != '"':
                                k += 2 if src[k] == '\\' else 1
                        elif src[k] == '\n': line += 1
                        k += 1
                    pieces.append(''.join(buf)); buf = []; pieces.append(None)
                    j = k + 1; continue
                if dollars and not raw and ch == '}' and src.startswith('}}', j): buf.append('}'); j += 2; continue
                buf.append(ch); j += 1
            pieces.append(''.join(buf))
            yield start_line, i, j, pieces
            i = j; continue
        i += 1

def template(pieces):
    out, hole = [], 0
    for p in pieces:
        if p is None: out.append('{%d}' % hole); hole += 1
        else: out.append(p.replace('{', '{{').replace('}', '}}') if False else p)
    return ''.join(out), hole

SKIP_LINE = re.compile(r'\b(Log\.(Info|Warn|Debug|Error|Packet|Trace|Verbose)|LogWarning|LogInformation|Console\.Write|ResetDone\(|throw new|nameof\(|Regex\(|new Regex|Debug\.Log|Debug\.LogWarning|Debug\.LogError|\[Obsolete|Assert\.|\.Replace\(|StringComparison|File\.|Path\.|Directory\.|Shader\.Find|Resources\.Load|GameObject\.Find|\.Find\(|PlayerPrefs|DllImport|Exception\()')

COMPARES = re.compile(r'StringComparison|\.Replace\(')
SENTENCE = re.compile(r"^[A-Z{][^\\]*\w+ [\w'{}]+ .*[.!?]$")

def visible(text, holes):
    t = text.strip()
    letters = re.sub(r'\{\d+\}', '', t)
    if len(re.findall(r'[A-Za-z]', letters)) < 3: return False
    if not re.search(r'[a-z]', letters): return False                       # ALLCAPS ids, keys
    if re.fullmatch(r'[\w./\\:-]+', t) and ' ' not in t:
        # one word: keep only a plain capitalised word ("Dock", "Goodbye"), not ids, paths, keys
        return bool(re.fullmatch(r'[A-Z][a-z]{2,}[!?.]?', t))
    if re.fullmatch(r'la[A-Z]\w*\+', t): return False                       # script verbs for more of a list ("laReset+")
    if re.search(r'(^|\s)(https?://|[A-Za-z]:\\)', t): return False
    if re.match(r'^[a-z_]+[\s:=]', t) and holes == 0 and not re.search(r'[.!?]$', t): return False   # script words "Codex Page ..."
    if t.startswith(('#', '<', '{"', '/*')) and holes == 0: return False
    if t.startswith('(') and t.endswith(')'): return False                  # Send() notes for the packet log
    if re.fullmatch(r'\w+ \d+,\d+,\d+,\d+', t): return False                # a cut of an interface texture (PaintedCaptions.cs)
    if re.search(r'\.(ini|idres|json|png|tga|dds|cs|md|txt|wav|ogg|mp3|bmp|jpg|gm|sha|act|dat)\b', t): return False
    return True

def literals(paths, skip_files=()):
    found = {}
    for path in paths:
        if any(s in path.replace('\\', '/') for s in skip_files): continue
        src = open(path, encoding='utf-8-sig').read()
        lines = src.split('\n')
        for line, a, b, pieces in lex_strings(src):
            code = lines[line - 1]
            text, holes = template(pieces)
            # a sentence is shown even when the line also compares something ("if (!a.Equals(b, ...)) return Refuse("Choose ...")")
            if SKIP_LINE.search(code) and not (SENTENCE.search(text) and not SKIP_LINE.search(COMPARES.sub('', code))): continue
            # the help's table: command words and examples stay English, the blanks to be filled in do not (CommandHelp.All, Blank)
            if code.lstrip().startswith('new("/') and not text.endswith('.'):
                for blank in re.findall(r'<[a-z][a-z ]+>|\[(?!hold\])[a-z][a-z .]+\]', text):
                    found.setdefault(blank, os.path.relpath(path, ROOT).replace('\\', '/') + ':' + str(line))
                continue
            # concatenation: "a" + x + "b" on one line is one template; only the literal pieces are kept here
            if visible(text, holes):
                found.setdefault(text, os.path.relpath(path, ROOT).replace('\\', '/') + ':' + str(line))
            # plain concatenations: "Travel to " + port + "." -> "Travel to {0}."
        for m in re.finditer(r'"((?:[^"\\\n]|\\.)*)"\s*\+\s*([^";\n]+?)\s*\+\s*"((?:[^"\\\n]|\\.)*)"', src):
            mid = m.group(2)
            if mid.count('(') != mid.count(')') or ',' in mid and mid.count('(') == 0: continue
            code = lines[src.count('\n', 0, m.start())]
            if SKIP_LINE.search(code): continue
            a, c = bytes(m.group(1), 'utf-8').decode('unicode_escape'), bytes(m.group(3), 'utf-8').decode('unicode_escape')
            text = a + '{0}' + c
            if visible(text, 1) and len(re.findall('[A-Za-z]', a + c)) >= 4:
                found.setdefault(text, os.path.relpath(path, ROOT).replace('\\', '/'))
    return found

def cs_files(*dirs):
    out = []
    for d in dirs:
        for p in glob.glob(os.path.join(d, '**', '*.cs'), recursive=True):
            q = p.replace('\\', '/')
            if '/obj/' in q or '/bin/' in q or '/tests/' in q or '/Tests/' in q: continue
            out.append(p)
    return sorted(out)

# ---------------------------------------------------------------- data files

def items(d, *names):
    if isinstance(d, list): return d
    for n in names:
        if isinstance(d, dict) and isinstance(d.get(n), list): return d[n]
    return []

def load(path):
    return json.load(open(os.path.join(ROOT, path), encoding='utf-8-sig')) if os.path.exists(os.path.join(ROOT, path)) else None

def add(cat, text):
    if isinstance(text, str):
        t = text.strip()
        if t and re.search('[A-Za-z]', t): cat[t] = t

# what a task asks for as a bare list: the articles' names are translated already, so one sentence with a hole does for all
# (Translator.CountedList). A list that has a translation of its own keeps it.
COUNTED = ((re.compile(r'Bring me \d+ [A-Z][^.;:!?]*\.$'), 'Bring me {0}.'),
           (re.compile(r'Earn \d+ silver coins more than you have now, then come back to me\.$'), 'Earn {0} silver coins more than you have now, then come back to me.'))

def quests_catalogue():
    cat = {}
    had = load('data/i18n/en/quests.json') or {}
    for path in ('data/game/generated/quests.json', 'data/game/quests.json'):
        d = load(path)
        if not d: continue
        for q in items(d, 'Quests'):
            for f in ('Name', 'Offer', 'Done', 'Journal', 'Ending', 'RewardTitle', 'Tip'):
                text = q.get(f)
                hole = next((key for form, key in COUNTED if isinstance(text, str) and text not in had and form.match(text)), None)
                add(cat, hole or text)
    # what an errand said before its demand changed: a captain who took it then still reads it (QuestBook.TaskOf); the Merchant
    # Guild's older ones have no name of their own here and were never in the tables
    for q in (load('data/game/quest-former-demands.json') or {}).get('Quests', {}).values():
        if q.get('Name'):
            for f in ('Name', 'Offer', 'Done'): add(cat, q.get(f))
    return cat

def names_catalogue():
    cat = {}
    for path in ('data/game/generated/npcs.json', 'data/game/npcs.json'):
        d = load(path)
        for n in items(d, 'Npcs'):
            add(cat, n.get('Name')); add(cat, n.get('Title')); add(cat, n.get('Role'))
    for path in ('data/game/generated/monsters.json', 'data/game/monsters.json'):
        d = load(path) or {}
        for m in items(d, 'Creatures', 'Monsters'):
            add(cat, m.get('Name'))
        for s in items(d, 'Spawns'):
            if isinstance(s, dict): add(cat, s.get('Name'))
    for path in ('data/game/generated/quests.json', 'data/game/quests.json'):
        d = load(path) or {}
        for q in items(d, 'Quests'):
            add(cat, q.get('Category'))
    for place in (load('data/game/bounties.json') or {}).get('StoryPlaces', {}).values(): add(cat, place)
    # pirate ships are named "{prefix} {rank} {kind} Ship" (SeaContent.Pirate): whole names, as a prefix or rank may be two words
    # and every language orders the parts its own way
    sea = load('data/game/seacombat.json') or {}
    prefixes = {s.get('Prefix') for key in ('WorldSpawns', 'Battlefields') for s in sea.get(key, []) if s.get('Prefix')}
    for prefix in prefixes | {''}:
        for rank in sea.get('Ranks', []):
            for kind in sea.get('Kinds', []):
                add(cat, ' '.join(w for w in (prefix, rank['Name'], kind['Name'], 'Ship') if w))
    data_names(cat)
    return cat

def data_names(cat):
    """Names the hand-made data brings into windows and sentences: courts, events, instances, captains, pets, sails."""
    def every(d, *path):
        """The texts under this path, wherever in the file the path starts."""
        if isinstance(d, list):
            for x in d: every(x, *path)
        elif isinstance(d, dict):
            for key, x in d.items():
                if key == path[0] and len(path) == 1: names = x if isinstance(x, list) else [x]; [add(cat, n) for n in names]
                elif key == path[0]: every(x, *path[1:])
                every(x, *path)
    for file, paths in {
        'rules.json': [('Courts', 'Nation'), ('Courts', 'Name')],
        'events.json': [('Events', 'Title'), ('Npcs', 'Name'), ('Npcs', 'Greeting'), ('TurnIns', 'Text')],
        'instances.json': [('Instances', 'Name')],
        'rooms/rooms.json': [('Rooms', 'Name'), ('People', 'Name'), ('People', 'Greeting')],
        'colonies.json': [('Styles', 'Name'), ('Sites', 'Area')],
        'jewel-exchange.json': [('Npcs', 'Greeting')],
        'pets.json': [('Species', 'Name'), ('SeaSpecies', 'Name')],
        'seacombat.json': [('Instances', 'Name'), ('Fleets', 'Name'), ('Instances', 'Boss', 'Name'), ('WorldSpawns', 'Name'), ('Battlefields', 'Pirates')],
        'ships.json': [('Dyes', 'Label'), ('Supplies', 'Label')],
    }.items():
        d = load('data/game/' + file) or {}
        for path in paths: every(d, *path)
    # numbered names
    for text in ('{0} colony site {1}', 'Level {0} land jewels', 'Level {0} sea jewels', 'Treasure Hunting L{0}', 'Yelling L{0}', 'Hull colour {0}',
                 'Here is a beachhead of [{0}]. Be careful of battleship ambushes.', 'Christmas Elk', 'agricultural district', 'mining district',
                 'timber felling district', 'fishing ground', 'High Seas (East)', 'High Seas (West)', 'High Seas (practice)'):
        add(cat, text)

# the player's own autopilot, Auto Navigate and Find NPC run in the client: their status and messages are client text
PLAYER_SCRIPTS = ('Autopilot/*.cs', 'Navigation/VoyagePilot.cs', 'Navigation/NpcFinder.cs')

SCRIPT_WORDS = ('Planting', 'Hunting', 'Ashore', 'Stopped')   # single words that are a whole status; the others are event names

def player_scripts():
    bots = os.path.join(ROOT, 'src', 'OpenVCO.Bots')
    found = literals(sorted(p for g in PLAYER_SCRIPTS for p in glob.glob(os.path.join(bots, g))))
    keep = {}
    for text, where in found.items():
        t = text.strip()
        if 'NpcFinder' in where and re.fullmatch(r"[A-Z][a-z]+|King of|Sailor Bar|Black Market|Craft orders", t): continue   # words it looks for in titles
        if t in ('/bribe pay', '/bribe fight', 'TakeUp {0}') or re.fullmatch(r'[A-Z][a-z]+', t) and t not in SCRIPT_WORDS or t.startswith('stopped (') or t.startswith('{0} #') or re.match(r'\{0\} \(\{1\}', t): continue
        # log lines begin small; pieces of a status begin with a colon or a blank
        if re.match(r'[a-z(]', t) and text[0] != ' ': continue
        keep[text] = text
    return keep

def words(system):
    """What the server puts into its sentences as single words, and lines too short for literals()."""
    for text in ('land battle', 'sea battle', 'production', 'starboard', 'larboard', 'land', 'sea', 'team land', 'team sea', 'final', 'semi-final',
                 'quarter-final', 'north', 'south', 'east', 'west', 'northeast', 'northwest', 'southeast', 'southwest', 'storm', 'you moved',
                 'you were attacked', 'round robin', 'free for all', 'friend list', 'blacklist', 'the open sea', 'now', 'silver coins',
                 '+{0} xp', '+{0} EXP', '+{0} silver coins.', '+{0} silver coin.', ' within {0} loads', ', with no weight limit', 'held by the crown',
                 'held by {0}', 'under siege by {0} ({1} min left)', 'siege by {0} in {1} min',
                 '{0} (level {1}) turns toward you and runs out her guns!', '{0} engages you: {1}.', 'The battle is fought on the open sea.',
                 'the battle is fought on the open sea', 'the battle moves to the waters off {0}',
                 'restores every worn weapon and armour piece at once', 'restores every worn piece of clothing at once',
                 'takes a worn outfit or hat apart into half its materials', '+{0} silver coins. Sold {1} to {2}.',
                 'Your amity with {0} rises by {1}.', 'Your amity with {0} falls by {1}.',
                 'Turning to bring the port battery to bear.', 'The target is outside the firing arc of your port battery.',
                 # the shipwright's lines about mast and helm (ClientSession.ShipParts.cs)
                 'Fit a Level {0} Mast (+{1} % sail health)', 'Fit a Level {0} Helm (+{1} % rate of turn)', 'Fit a Level {0} Mast: {1}', 'Fit a Level {0} Helm: {1}', 'Level {0}, +{1} % sail health', 'Level {0}, +{1} % rate of turn', 'only in port', 'she must be of level 1 first', 'already fitted', 'none in your bag', 'none fitted', 'Level {0} Mast fitted to {1}: +{2} % sail health, until her next rebuild.', 'Level {0} Helm fitted to {1}: +{2} % rate of turn, until her next rebuild.'):
        system[text] = system.get(text, 0)

def dialogue_catalogue():
    cat = {}
    for path in ('data/game/generated/npcs.json', 'data/game/npcs.json'):
        d = load(path)
        for n in items(d, 'Npcs'):
            add(cat, n.get('Greeting'))
            for o in n.get('Options') or []: add(cat, o.get('Text'))
            for o in n.get('Extra') or []: add(cat, o.get('Text'))
    return cat

def chatter_catalogue():
    cat = {}
    d = load('data/game/town-chatter.json') or {}
    for k, v in d.items():
        if k in ('Note', 'Cities'): continue
        stack = [v]
        while stack:
            x = stack.pop()
            if isinstance(x, str): add(cat, x.replace('{player}', '{0}') if False else x)
            elif isinstance(x, list): stack.extend(x)
            elif isinstance(x, dict): stack.extend(x.values())
    for words in ((load('data/game/devout.json') or {}).get('Speech') or {}).values():
        for line in words.get('Pleas', []) + words.get('Lines', []): add(cat, line)
    return cat

def company_catalogue():
    cat = {}
    def talk(nodes):
        for node in nodes or []:
            add(cat, node.get('Says'))
            for answer in node.get('Answers') or []: add(cat, answer.get('Text'))
            for other in node.get('Instead') or []: add(cat, other.get('Says'))
    # and the steps of Verne's chain that lead to them
    for q in items(load('data/game/company-quests.json') or [], 'Quests') + items(load('data/game/tutorial-steps.json') or [], 'Quests'):
        for f in ('Name', 'Category', 'TargetName', 'TooSoon', 'TooPoor', 'Waiting', 'Journal', 'Done', 'Tip'): add(cat, q.get(f))
        for target in q.get('Targets') or []: add(cat, target.get('Name'))
        talk(q.get('OfferTalk')); talk(q.get('DoneTalk'))
    for greeting in (load('data/game/companies.json') or {}).get('Greetings', []): add(cat, greeting.get('Text'))
    for c in items(load('data/game/companies.json') or {}, 'Companies'):
        add(cat, c.get('Name')); add(cat, c.get('JoinHint'))
        for rank in c.get('Ranks') or []: add(cat, rank.get('Title'))
        talk(c.get('OathTalk')); add(cat, c.get('ShortOfStanding'))
        for person in c.get('People') or []:
            add(cat, person.get('Name')); add(cat, person.get('Title'))
            for line in person.get('Lines') or []: add(cat, line.get('Text'))
            talk(person.get('Talk'))
    for line in (load('data/game/company-ships.json') or {}).get('Lines', []):
        person = line.get('Shipwright') or {}
        add(cat, person.get('Name')); add(cat, person.get('Title'))
        for words in person.get('Lines') or []: add(cat, words.get('Text'))
    for article in (load('data/game/company-articles.json') or {}).get('Articles', {}).values():
        add(cat, article.get('Name')); add(cat, article.get('Note'))
    for group in load('data/game/story-monsters.json') or []: add(cat, (group.get('Kind') or {}).get('Name'))
    for room in (load('data/game/rooms/rooms.json') or {}).get('Rooms', []):
        door = room.get('Door') or {}
        add(cat, room.get('Name')); add(cat, door.get('Name')); add(cat, door.get('Message'))
        for name in (room.get('Monsters') or {}).values(): add(cat, name)
        for kind in room.get('Kinds') or []: add(cat, kind.get('Name'))
        for move in room.get('Moves') or []: add(cat, move.get('Text'))
    for battle in (load('data/game/sea-battles.json') or {}).get('Battles', []):   # its sentences stand in system
        add(cat, battle.get('Name'))
        for group in [battle] + (battle.get('Waves') or []):
            for ship in (group.get('Allies') or []) + (group.get('Ships') or []): add(cat, ship.get('Name'))
    for link in items(load('data/game/scenelinks.json') or {}, 'Links'):
        if link.get('Id') in STORY_WAYS: add(cat, link.get('Name')); add(cat, link.get('Message'))
    cat.update(shown('company-quests'))
    # a second row for the same text would change it for the whole game (Localizer: the later table wins)
    for path in glob.glob(os.path.join(ROOT, 'data', 'i18n', 'en', '*.json')):
        if os.path.basename(path) != 'company-quests.json':
            for key in json.load(open(path, encoding='utf-8')): cat.pop(key, None)
    return cat

def overland_names():
    """Names of the overland expeditions, which the client shows as well: people, enemies, places, articles and effects. What is said on
    the road is the catalogue of its own that the server alone needs (overland, made when a country's texts are settled)."""
    cat = {}
    for path in sorted(glob.glob(os.path.join(ROOT, 'data', 'game', 'overland', '*.json'))):
        trip = json.load(open(path, encoding='utf-8-sig'))
        if isinstance(trip, list): trip = {'Stops': trip}   # shared-<region>.json
        for length in trip.get('Lengths') or []: add(cat, length.get('Name'))   # rules.json: the choices of every Waymaster
        for effect in trip.get('Effects') or []: add(cat, effect.get('Title')); add(cat, effect.get('Text'))
        if 'Stops' not in trip: continue
        add(cat, trip.get('Name'))
        for guide in ('Waymaster', 'Packmaster'): add(cat, (trip.get(guide) or {}).get('Name'))
        add(cat, (trip.get('Waymaster') or {}).get('Greeting'))
        for stop in trip['Stops']:
            add(cat, stop.get('Name'))
            for person in stop.get('People') or []: add(cat, person.get('Name')); add(cat, person.get('Title'))
            for page in stop.get('Talk') or []:
                for feeling in (page.get('Do') or {}).get('Feel') or []: add(cat, feeling.get('Why'))
            for fight in (stop.get('Fights') or {}).values():
                for foe in (fight.get('Foes') or []) + (fight.get('More') or []): add(cat, foe.get('Name'))
    for path in sorted(glob.glob(os.path.join(ROOT, 'data', 'trails', '*', '*.trail.txt'))):
        for line in open(path, encoding='utf-8'):
            if line.startswith('title '): add(cat, line[6:].strip())
    # what a way is and how a last fight would go: single words out of a switch, put into a longer line
    for source, method in (('ClientSession.Overland.cs', 'string MarkOf('), ('OverlandDirectory.cs', 'string LastFightWords(')):
        code = open(os.path.join(ROOT, 'src', 'VoyageCentury.Core', 'Sessions', source), encoding='utf-8-sig').read()
        body = code[code.index(method):]
        for words in re.findall(r'(?:=>|\?) "([^"]+)"', body[:body.index('};')]): add(cat, words)
    for words in (', {0} % of a find that nobody sells', ', {0} % instead of {1} % of a find that nobody sells'): add(cat, words)
    cities = sorted(os.path.relpath(p, ROOT) for p in glob.glob(os.path.join(ROOT, 'data', 'game', 'overland', 'articles', '*.json')))
    for path in ['data/game/overland-articles.json'] + cities:
        for article in (load(path) or {}).get('Articles', {}).values():
            add(cat, article.get('Name')); add(cat, article.get('Note'))
    for path in glob.glob(os.path.join(ROOT, 'data', 'i18n', 'en', '*.json')):
        if os.path.basename(path) != 'overland-names.json':
            for key in json.load(open(path, encoding='utf-8')): cat.pop(key, None)
    return cat

# What is said on the road, by file: only what is settled. A line in English in here must have its five translations.
SETTLED_ROADS = ['shared-a', 'athens', 'athens-honey-road']

def overland_talk():
    """What is said and offered on the overland expeditions, for the server alone (it sends each page in the player's language)."""
    cat = {}
    def walk(o):
        if isinstance(o, dict):
            for key, value in o.items():
                if key == 'Rules' and isinstance(value, list):
                    for line in value: add(cat, line)
                elif key in ('Greeting', 'Hearsay', 'Arrive', 'Says', 'Text', 'Say', 'Cry') and isinstance(value, str): add(cat, value)
                else: walk(value)
        elif isinstance(o, list):
            for value in o: walk(value)
    for name in SETTLED_ROADS: walk(json.load(open(os.path.join(ROOT, 'data', 'game', 'overland', name + '.json'), encoding='utf-8-sig')))
    for path in glob.glob(os.path.join(ROOT, 'data', 'i18n', 'en', '*.json')):
        if os.path.basename(path) != 'overland.json':
            for key in json.load(open(path, encoding='utf-8')): cat.pop(key, None)
    return cat

def achievement_catalogue():
    """data/game/achievements.json: a condition as AchievementDefinition.TextOf sends it, the goal's number in it (a table row
    with a hole, {0}), and the sentence of its own for a goal of one."""
    cat = {}
    book = load('data/game/achievements.json') or {}
    for category in book.get('Categories') or []: add(cat, category.get('Name'))
    for line in book.get('Achievements') or []:
        for f in ('Name', 'Text', 'One'): add(cat, line.get(f))
    for path in glob.glob(os.path.join(ROOT, 'data', 'i18n', 'en', '*.json')):
        if os.path.basename(path) != 'achievements.json':
            for key in json.load(open(path, encoding='utf-8')): cat.pop(key, None)
    return cat

def overland_english(names):
    """The names of the roads that a language has no translation for, each mapped to itself (overland-english.json): they are shown in
    clean English, and no name is put together from a translated half and an English one."""
    greetings = {(json.load(open(p, encoding='utf-8-sig')).get('Waymaster') or {}).get('Greeting') for p in glob.glob(os.path.join(ROOT, 'data', 'game', 'overland', '*.json'))
                 if not os.path.basename(p).startswith('shared-') and isinstance(json.load(open(p, encoding='utf-8-sig')), dict)}
    for language in ('de', 'fr', 'es', 'tr', 'zh'):
        known = set()
        for path in glob.glob(os.path.join(ROOT, 'data', 'i18n', language, '*.json')):
            if os.path.basename(path) != 'overland-english.json': known |= set(json.load(open(path, encoding='utf-8')))
        left = {k: k for k in sorted(names) if k not in known and k not in greetings}
        with open(os.path.join(ROOT, 'data', 'i18n', language, 'overland-english.json'), 'w', encoding='utf-8', newline='\n') as f:
            json.dump(left, f, ensure_ascii=False, indent=1); f.write('\n')
        print(f'{language}: {len(left)} names of the roads stay English')

STORY_WAYS = range(720, 726)   # scenelinks.json: the ways of the companies' stories

def guides_catalogue():
    cat = {}
    for path in sorted(glob.glob(os.path.join(ROOT, 'docs', 'guides', '*.md'))):
        text = open(path, encoding='utf-8-sig').read().replace('\r\n', '\n')
        lines = text.split('\n')
        if not lines or lines[0].strip() != '---': continue        # README: not a guide (GuideBook.Parse)
        end = next((i for i in range(1, len(lines)) if lines[i].strip() == '---'), -1)
        if end < 0: continue
        for line in lines[1:end]:
            key, _, value = line.partition(':')
            if key.strip() in ('title', 'summary'): add(cat, value.strip().strip('"'))
        for block in paragraphs('\n'.join(lines[end + 1:]).strip()):
            add(cat, block)
    return cat

def paragraphs(md):
    """One key per paragraph, heading, list item (with its indented lines) or table row (the unit the Codex translates)."""
    out, buf, fence, item = [], [], False, False
    for line in md.split('\n'):
        s = line.rstrip()
        if item and s.startswith('  ') and s.strip() and not re.match(r'^\s*([-*+]\s|\d+[.)]\s)', s):
            out[-1] += ' ' + s.strip(); continue
        item = not fence and re.match(r'^\s*([-*+]\s|\d+[.)]\s)', s) is not None
        if s.startswith('```'):
            fence = not fence; continue
        if fence: continue
        if not s.strip():
            if buf: out.append(' '.join(buf)); buf = []
            continue
        if re.match(r'^\s*(#{1,6}\s|[-*+]\s|\d+\.\s|\|)', s):
            if buf: out.append(' '.join(buf)); buf = []
            if re.match(r'^\s*\|[\s:|-]+\|?\s*$', s): continue
            out.append(s.strip()); continue
        buf.append(s.strip())
    if buf: out.append(' '.join(buf))
    return out

def write(name, cat, note):
    folder = os.path.join(ROOT, 'data', 'i18n', 'en'); os.makedirs(folder, exist_ok=True)
    ordered = dict(sorted(cat.items(), key=lambda kv: kv[0]))
    with open(os.path.join(folder, name + '.json'), 'w', encoding='utf-8', newline='\n') as f:
        json.dump(ordered, f, ensure_ascii=False, indent=1)
        f.write('\n')
    print(f'{name}: {len(ordered)} keys, {sum(len(re.findall(r"[A-Za-z]+", k)) for k in ordered)} words  ({note})')

def shown(name):
    """The texts of shown.json for a catalogue: seen on screen, but not found by the rules above."""
    return {k: k for k in (load('tools/i18n/shown.json') or {}).get(name, [])}

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--client', default=os.path.join(ROOT, '..', '..', 'OpenVCO2007Client'))
    ap.add_argument('--only', choices=['company-quests', 'overland-names', 'overland', 'achievements'], help='write this catalogue alone')
    a = ap.parse_args()
    if a.only == 'achievements':
        write('achievements', achievement_catalogue(), 'the achievements')
        return
    company = company_catalogue()
    if a.only in (None, 'company-quests'): write('company-quests', company, "the companies' quests, people, ranks and articles")
    road = overland_names()
    if a.only in (None, 'overland-names'): write('overland-names', road, 'overland expeditions: people, places, articles, effects'); overland_english(road)
    if a.only in (None, 'overland'): write('overland', overland_talk(), 'overland expeditions: what is said on the road')
    if a.only is None: write('achievements', achievement_catalogue(), 'the achievements')
    if a.only: return
    core = os.path.join(ROOT, 'src', 'VoyageCentury.Core')
    codex_dirs = ('/Data/Codex/', '/Data/GuideTables')
    system = literals(cs_files(core), skip_files=codex_dirs)
    words(system)
    write('system', {**{k: k for k in system if k not in company and k not in road}, **shown('system')}, 'server C# literals')
    codex = literals([p for p in cs_files(core) if any(s in p.replace('\\', '/') for s in codex_dirs)])
    write('codex', {**{k: k for k in codex}, **shown('codex')}, 'Codex and guide tables')
    bots = literals(cs_files(os.path.join(ROOT, 'src', 'OpenVCO.Bots')))
    write('bots', {k: k for k in bots}, 'bot chat')
    write('names', {**{k: k for k in names_catalogue() if k not in company and k not in road}, **shown('names')}, 'NPC, monster names')
    write('dialogue', dialogue_catalogue(), 'NPC greetings, options')
    write('quests', quests_catalogue(), 'quests')
    chatter = chatter_catalogue()
    chatter.update({k: k for k in literals([os.path.join(core, 'Population', 'TownLife.cs')]) if k not in system})
    write('chatter', chatter, 'town chatter')
    write('guides', guides_catalogue(), 'docs/guides paragraphs')
    client = os.path.join(a.client, 'Assets', 'OpenVCO')
    if os.path.isdir(client):
        ui = literals(cs_files(client), skip_files=('/Editor/', '/CharacterAudit'))
        write('client-ui', {**player_scripts(), **{k: k for k in ui}, **shown('client-ui')}, 'client C# literals')

if __name__ == '__main__':
    main()
