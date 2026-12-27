"""The 0.70 hover texts (resource/ini/window/suspend/data) as translation keys: used by todo.py. The same keys as
OpenVCO.Formats.I18n.HoverText: plain blanks, a hole for every number and ${property}. Two kinds of lines hold them:
"<n>.item=" (skills, effects, controls) and, in section [only] of suspend_goods.ini, "<article>.<n>=" (descriptions)."""
import json, glob, os, re

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
VALUE = re.compile(r'\$\d?\{[^}]*\}|\d+(?:[.,]\d+)*', re.A)
FILES = ('Buffs_suspend.ini', 'Suspend.ini', 'suspend_goods.ini')
# lists of every article there is; an article named in any other data file is one players can get
CATALOGUES = ('itemprops.json', 'items.json', 'item-pictures.json', 'no-cash-shop.json', 'item-looks.json', 'item-models.json',
              'catalog-items.json', 'catalog-tooltips.json', 'strings.json', 'buffs.json', 'summary.json', 'research070.json',
              'server-articles.json', 'article-skills.json')


def key(raw):
    raw = raw.replace('\u62af', "'s").replace('\uff1a', ': ').replace('\ufffd', '')  # HoverText.Clean
    text = re.sub(r'\s+', ' ', raw.replace('\x03', ' ')).strip()
    count = iter(range(100))
    return VALUE.sub(lambda m: '{%d}' % next(count), text)


def given_buffs():
    """The effects the server can give: those its data or code names and those of the articles players can get (a potion's
    effect is named by the article only). The rest of the list is later content."""
    path = os.path.join(ROOT, 'data', 'game', 'generated', 'buffs.json')
    data = json.load(open(path, encoding='utf-8'))
    every = {b['Key'] for b in data['Buffs']}
    text = json.dumps({k: v for k, v in data.items() if k != 'Buffs'})
    for p in glob.glob(os.path.join(ROOT, 'data', 'game', '*.json')) + glob.glob(os.path.join(ROOT, 'data', 'game', 'generated', '*.json')):
        if os.path.basename(p) not in ('buffs.json', 'catalog-tooltips.json'): text += open(p, encoding='utf-8-sig', errors='ignore').read()
    for p in glob.glob(os.path.join(ROOT, 'src', 'VoyageCentury.Core', '**', '*.cs'), recursive=True):
        text += open(p, encoding='utf-8-sig', errors='ignore').read()
    articles = obtainable_articles()
    return every, set(re.findall(r'\w+', text)) & every | {b['Key'] for b in data['Buffs'] if any(a.lower() in articles for a in b['Items'])}


def obtainable_articles():
    """The article keys (lower case) our shops, drops, recipes, quests and events name, and the Apothecary's medicine.
    The same rule as I18nTableTests.Every_article_players_can_get_has_its_description_translated."""
    folder = os.path.join(ROOT, 'data', 'game')
    named = set()
    for p in glob.glob(os.path.join(folder, '*.json')) + glob.glob(os.path.join(folder, 'generated', '*.json')):
        if os.path.basename(p) in CATALOGUES: continue
        named |= set(re.findall(r'"([A-Za-z]\w+)"', open(p, encoding='utf-8-sig', errors='ignore').read(), re.A))
    medicine = json.load(open(os.path.join(folder, 'generated', 'buffs.json'), encoding='utf-8-sig'))['ItemProps']
    named |= {k for k in medicine if k.startswith('DJ')}
    blocked = set(re.findall(r'"(\w+)"', open(os.path.join(folder, 'no-cash-shop.json'), encoding='utf-8-sig').read(), re.A))
    return {k.lower() for k in named - blocked}


def texts(client):
    """{key: key} of every hover text a player of this server can meet."""
    every, given = given_buffs()
    articles = obtainable_articles()
    found = {}
    for name in FILES:
        path = os.path.join(client, 'resource', 'ini', 'window', 'suspend', 'data', name)
        if not os.path.exists(path): continue
        section = ''
        for line in open(path, encoding='gbk', errors='replace'):
            head = re.match(r'\s*\[(.+?)\]', line)
            if head: section = head.group(1); continue
            if section.lower() == 'only': item = re.match(r'\s*(\w+)\.\d+\s*=\s*(.*)$', line.rstrip('\r\n'))
            else: item = re.match(r'\s*(\d+)\.item\s*=\s*(.*)$', line.rstrip('\r\n'))
            if not item or (name == FILES[0] and section not in given): continue
            if section.lower() == 'only' and item.group(1).lower() not in articles: continue
            for piece in re.split(r'\\1c\d*#?', item.group(2)):
                k = key(piece)
                if re.search(r'[A-Za-z]{2}', re.sub(r'\{\d+\}', '', k)) and k != 'null' and not re.fullmatch(r'[A-Z]+\{0\}', k): found[k] = k
    return found
