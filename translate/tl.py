"""Translation helper.
Usage: python tl.py init | batch NAME KEY_REGEX [SIZE] | fill batch.csv fixes.py | check [batch.csv]
                    | merge batch.csv | export | selftest"""
import csv, re, sys
from functools import lru_cache
from pathlib import Path

DIR = Path(__file__).resolve().parent
MASTER = DIR / 'rcra_en_uk_pl_ru.csv'

# Markup that must survive translation unchanged and in the same order.
# Timings included: subtitles follow the English voice, never the Polish or Russian dub.
# Placeholders always have an underscore ([BTN_FIRE]); [AUTO] in "SAVE %d [AUTO]" is plain text.
TOKEN = re.compile(r'<[^<>]*>|\[[A-Z][A-Z0-9]*_[A-Z0-9_]*\]|%[-+0#]*\d*(?:\.\d+)?[a-zA-Z%]|\{[^{}]*\}')


def read(path):
    with open(path, encoding='utf-8-sig', newline='') as f:
        return list(csv.reader(f))


def write(path, rows):
    # same format as LocTool: every field quoted, CRLF, UTF-8 with BOM
    with open(path, 'w', encoding='utf-8-sig', newline='') as f:
        csv.writer(f, quoting=csv.QUOTE_ALL, lineterminator='\r\n').writerows(rows)


def col(header, *names):
    return next(i for i, h in enumerate(header) if h in names)


def edges(s):
    return s[:len(s) - len(s.lstrip())], s[len(s.rstrip()):]


def problems(en, uk):
    """What breaks the game or the subtitles. Empty uk is not a problem: the original stays."""
    if not uk:
        return []
    out = []
    a, b = TOKEN.findall(en), TOKEN.findall(uk)
    if a != b:
        out.append(f'розмітка: має бути [{" ".join(a)}], а є [{" ".join(b)}]')
    if edges(en) != edges(uk):
        out.append('пробіли на краях не як в оригіналі')
    if '\n' in uk:
        out.append('перенос рядка: пишіть <br>')
    if '*' in en and en.count('*') != uk.count('*'):  # *emphasis*; "NUM *" in UI is fine
        out.append('кількість * не як в оригіналі')
    return out


def warnings(en, uk):
    if '<ts=' not in en:
        return []  # UI legitimately keeps VSync, DLSS, DualSense…
    left = [w for w in re.findall(r'[A-Za-z]{3,}', TOKEN.sub('', uk)) if w != 'RYNO']  # the glossary keeps RYNO in Latin
    return [f'латиниця в репліці: {" ".join(left)}'] if left else []


@lru_cache(maxsize=None)
def terms():
    """(English regex, Ukrainian name, its forms) from the glossary, longest first so 'Gold Bolt' hides 'Bolt'."""
    rows = read(DIR / 'glossary.csv')
    h = rows[0]
    forms = [h.index(c) for c in ('н', 'р', 'д', 'з', 'о', 'м', 'к', 'мн.н', 'мн.р', 'мн.д', 'мн.з', 'мн.о', 'мн.м')]
    cat, name = h.index('категорія'), h.index('н')
    out = []
    for r in sorted(rows[1:], key=lambda r: -len(r[0])):
        if r[cat] in ('мовець', 'не в грі?', 'броня'):  # labels and brands, not words of running text
            continue
        en = re.sub(r'^The | \(.*\)$', '', r[0])
        # item and mechanic names also appear in lower case; "kit" or "Quest" as plain words must not match
        flags = re.I if r[cat] in ('предмет', 'механіка', 'гаджет', 'істота', 'раса') else 0
        pattern = re.compile(r'\b(?:' + re.escape(en.rstrip('s')) + '|' + re.escape(en.upper()) + r")(?:s|es)?\b", flags)
        found = {r[i].casefold() for i in forms if r[i]}
        if len(found) == 1:  # no case forms in the glossary: compare by stem
            found = {max(r[name].split(), key=len)[:-2].casefold()}
        out.append((pattern, r[name], found))
    return out


def missing_terms(en, uk):
    """Glossary terms present in the English but in no form in the Ukrainian. A hint: a pronoun may be fine."""
    if not uk:
        return []
    text = re.sub(r'Ratchet (?:&|and) Clank(: Rift Apart)?', ' ', TOKEN.sub(' ', en))  # the game title stays in Latin
    have, out = uk.casefold(), []
    for pattern, name, found in terms():
        if pattern.search(text):
            text = pattern.sub(' ', text)
            if not any(f in have for f in found):
                out.append(f'глосарій: немає «{name}»')
    return out


def report(rows, key, en, uk):
    errors = 0
    for r in rows:
        for p in problems(r[en], r[uk]):
            print(f'ПОМИЛКА {r[key]}: {p}')
            errors += 1
        for w in warnings(r[en], r[uk]) + missing_terms(r[en], r[uk]):
            print(f'увага   {r[key]}: {w}')
    return errors


def init():
    rows = read(MASTER)
    if 'uk' in rows[0]:
        sys.exit('Колонка uk уже є.')
    done = {k: v.replace('’', "'") for k, v in read(DIR / 'test_translate.csv')}
    rows[0].append('uk')
    for r in rows[1:]:
        r.append(done.pop(r[0], ''))
    write(MASTER, rows)
    print(f'Перенесено з test_translate.csv: {sum(1 for r in rows[1:] if r[-1])}. Невідомих ключів: {len(done)}')


def check(path=None):
    rows = read(path or MASTER)
    h = rows[0]
    errors = report(rows[1:], col(h, 'key'), col(h, 'en', 'en_uk'), col(h, 'uk'))
    en, uk = col(h, 'en', 'en_uk'), col(h, 'uk')
    todo = [r for r in rows[1:] if r[en].strip()]
    print(f'Перекладено {sum(1 for r in todo if r[uk])} з {len(todo)}. Помилок: {errors}')
    return errors


def conversation(r):
    """Dialogue keys are SPEAKER_SCENE_NNN: without the speaker they sort into the conversation. Other rows keep their place."""
    return r[0].split('_', 1)[1] if '<ts=' in r[1] else ''


def batch(name, pattern, size='200'):
    """Next rows whose key matches the regex and no earlier batch took. Translated rows come along for review.
    Rows whose English came from en_us show en_uk in the note: its wording can be closer to the voice."""
    folder = DIR / 'batches'
    taken = {r[0] for p in folder.glob('*.csv') for r in read(p)[1:]}
    rows = sorted((r for r in read(MASTER)[1:]
                   if re.match(pattern, r[0]) and TOKEN.sub('', r[1]).strip() and r[0] not in taken),
                  key=conversation)[:int(size)]
    if not rows:
        sys.exit('Немає рядків для пачки.')
    path = folder / f'{len(list(folder.glob("*.csv"))):03}_{name}.csv'
    speaker = lambda r: r[0].split('_')[0] if '<ts=' in r[1] else ''
    full = read(DIR / 'rcra_FULL.csv')
    gb = {r[0]: r[col(full[0], 'en_uk')] for r in full[1:]}
    write(path, [['key', 'speaker', 'en', 'pl', 'ru', 'uk_old', 'uk', 'note']] +
          [[r[0], speaker(r), r[1], r[2], r[3], r[4], r[4], '' if gb[r[0]] == r[1] else f'en_uk: {gb[r[0]]}'] for r in rows])
    print(f'{path.name}: {len(rows)} рядків, з них уже перекладено {sum(1 for r in rows if r[4])}.')


def fill(path, fixes):
    """Write translations into a batch. fixes.py defines U = {key: uk} and optionally N = {key: note}.
    Keys missing from the batch (taken by an earlier one) are appended from the master."""
    import runpy
    f = runpy.run_path(fixes)
    U, N = f['U'], f.get('N', {})
    b = read(path)
    k, uk, note = (b[0].index(c) for c in ('key', 'uk', 'note'))
    have = {r[k] for r in b[1:]}
    master = {r[0]: r for r in read(MASTER)[1:]}
    b += [[key, '', *master[key][1:4], master[key][-1], master[key][-1], ''] for key in U if key not in have]
    for r in b[1:]:
        r[uk] = U.get(r[k], r[uk])
        r[note] = N.get(r[k], r[note])
    write(path, b)
    print(f'{Path(path).name}: перекладів {len(U)}, приміток {len(N)}')


def merge(path):
    batch = read(path)
    h = batch[0]
    k, uk = col(h, 'key'), col(h, 'uk')
    rows = read(MASTER)
    index = {r[0]: r for r in rows[1:]}
    unknown = [r[k] for r in batch[1:] if r[k] not in index]
    if unknown:
        sys.exit(f'Ключів немає в таблиці: {unknown[:10]}')
    # judge against the master's English, not the batch copy, which may have been edited by hand
    mine = [[r[k], index[r[k]][1], r[uk]] for r in batch[1:] if r[uk]]
    if report(mine, 0, 1, 2):
        sys.exit('Нічого не змінено: спершу виправте помилки.')
    for key, _, value in mine:
        index[key][-1] = value
    write(MASTER, rows)
    print(f'Записано {len(mine)} рядків.')


def export():
    rows = read(MASTER)
    out = [['key', 'uk']] + [[r[0], r[-1]] for r in rows[1:] if r[-1]]
    write(DIR / 'uk.csv', out)
    print(f'uk.csv: {len(out) - 1} рядків. У LocTool колонку «uk» записати замість потрібної мови.')


def selftest():
    en = '<name="NCPA"><ts="0.032;2.199">Resistance alert! Press [BTN_FIRE] for %d%%'
    good = '<name="NCPA"><ts="0.032;2.199">Повстання-тривога! Тисніть [BTN_FIRE], щоб %d%%'
    assert problems(en, good) == [] and warnings(en, good) == []
    assert problems(en, '') == []
    assert problems(en, good.replace('<name="NCPA">', '<name=NCPA">'))  # broken tag
    assert problems(en, good.replace('0.032;2.199', '0.04;2.006'))     # Polish timing
    assert problems(en, good.replace('<ts="0.032;2.199">', '<ts="0.032;2.199"><ts="3;4">'))
    assert problems(en, good.replace('[BTN_FIRE]', 'вогонь'))
    assert problems(en, good.replace('%d%%', 'всі'))
    assert problems(' ' + en, good)
    assert problems(en, good.replace('! ', '!\n'))
    assert problems('*Dr.*Nefarious', 'доктор Нефаріус')
    assert warnings(en, good + ' Ratchet')
    assert warnings('Use VSync', 'Увімкнути VSync') == []
    assert problems('SAVE %d [AUTO]', 'ЗБЕРЕЖЕННЯ %d [АВТО]') == []
    assert missing_terms('Catch a Speetle', 'Зловити вжука') == []
    assert missing_terms('Catch a Speetle', 'Зловити жука') != []
    assert missing_terms('Catch a Speetle', '') == []
    assert missing_terms('CATCH A SPEETLE', 'ЗЛОВИТИ ВЖУКА') == []
    assert missing_terms('Three Gold Bolts', 'Три золоті болти') == []  # "Bolt" must not fire separately
    assert missing_terms('A first aid kit', 'Аптечка') == []            # plain word, not the character
    lines = [['RATC_S_002', '<ts="1;2">b'], ['MENU_B', 'x'], ['CLANK_S_001', '<ts="1;2">a'], ['MENU_A', 'y']]
    assert [r[0] for r in sorted(lines, key=conversation)] == ['MENU_B', 'MENU_A', 'CLANK_S_001', 'RATC_S_002']
    print('OK')


if __name__ == '__main__':
    cmd, *args = sys.argv[1:] or ['help']
    commands = {'init': init, 'batch': batch, 'fill': fill, 'check': check, 'merge': merge, 'export': export, 'selftest': selftest}
    if cmd not in commands:
        sys.exit(__doc__)
    result = commands[cmd](*args)
    sys.exit(1 if result else 0)
