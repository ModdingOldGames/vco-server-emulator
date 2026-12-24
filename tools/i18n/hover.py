"""The 0.70 hover texts (resource/ini/window/suspend/data) as translation keys: used by todo.py. The same keys as
OpenVCO.Formats.I18n.HoverText: plain blanks, a hole for every number and ${property}."""
import json, glob, os, re

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
VALUE = re.compile(r'\$\d?\{[^}]*\}|\d+(?:[.,]\d+)*', re.A)
FILES = ('Buffs_suspend.ini', 'Suspend.ini', 'suspend_goods.ini')


def key(raw):
    text = re.sub(r'\s+', ' ', raw.replace('\x03', ' ')).strip()
    count = iter(range(100))
    return VALUE.sub(lambda m: '{%d}' % next(count), text)


def given_buffs():
    """The effects the server can give: those its data or code names. The rest of the list is later content."""
    path = os.path.join(ROOT, 'data', 'game', 'generated', 'buffs.json')
    data = json.load(open(path, encoding='utf-8'))
    every = {b['Key'] for b in data['Buffs']}
    text = json.dumps({k: v for k, v in data.items() if k != 'Buffs'})
    for p in glob.glob(os.path.join(ROOT, 'data', 'game', '*.json')) + glob.glob(os.path.join(ROOT, 'data', 'game', 'generated', '*.json')):
        if os.path.basename(p) not in ('buffs.json', 'catalog-tooltips.json'): text += open(p, encoding='utf-8-sig', errors='ignore').read()
    for p in glob.glob(os.path.join(ROOT, 'src', 'VoyageCentury.Core', '**', '*.cs'), recursive=True):
        text += open(p, encoding='utf-8-sig', errors='ignore').read()
    return every, set(re.findall(r'\w+', text)) & every


def texts(client):
    """{key: key} of every hover text a player of this server can meet."""
    every, given = given_buffs()
    found = {}
    for name in FILES:
        path = os.path.join(client, 'resource', 'ini', 'window', 'suspend', 'data', name)
        if not os.path.exists(path): continue
        section = ''
        for line in open(path, encoding='gbk', errors='replace'):
            head = re.match(r'\s*\[(.+?)\]', line)
            if head: section = head.group(1); continue
            item = re.match(r'\s*\d+\.item\s*=\s*(.*)$', line.rstrip('\r\n'))
            if not item or (name == FILES[0] and section not in given): continue
            for piece in re.split(r'\\1c\d*#?', item.group(1)):
                k = key(piece)
                if re.search(r'[A-Za-z]{2}', re.sub(r'\{\d+\}', '', k)) and k != 'null': found[k] = k
    return found
