# Draws the charts of both READMEs from the numbers below: python benchmarks/charts.py
# Change a number here only after measuring it again, and change the README table with it.
import os

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets', 'charts')

# HTTP, memory and size: eng/bench.ps1. Start and algorithms: benchmarks/algorithms/run.ps1.
SIZE = [('Rust', 0.95), ('Go', 5.81), ('Cure', 10.7), ('.NET', 105.5)]
MEMORY = [('Rust', 9.4), ('Go', 20.7), ('Cure', 28.4), ('.NET', 57.2)]
START = [('Rust', 67), ('Cure', 69), ('Go', 78), ('.NET', 132)]
SORT = [('Cure', 5.9), ('Rust', 11.2), ('.NET', 49.3), ('Go', 55.8)]
ALGORITHMS = [('Rust', 1.00), ('Cure + CureSort', 1.26), ('Java', 1.31), ('Go', 1.44), ('.NET', 1.56), ('Cure', 1.66)]

WORDS = {
    'en': {
        'size': ('Size to ship', 'MB'), 'memory': ('Memory under load', 'MB'), 'start': ('Time to start', 'ms'),
        'sort': ('Sorting 500,000 numbers', 'ms, CureSort'), 'shorter': 'Shorter is better in every chart.',
        'algorithms': ('Nine algorithms on average', 'Time compared with Rust. Shorter is better. Python, at 28x, is not drawn.'),
    },
    'id': {
        'size': ('Ukuran yang dikirim', 'MB'), 'memory': ('Memori saat sibuk', 'MB'), 'start': ('Waktu menyala', 'ms'),
        'sort': ('Mengurutkan 500.000 angka', 'ms, CureSort'), 'shorter': 'Di semua grafik, lebih pendek lebih baik.',
        'algorithms': ('Rata-rata sembilan algoritma', 'Waktu dibanding Rust. Lebih pendek lebih baik. Python, 28x, tidak digambar.'),
    },
}

# GitHub shows the image as it is, so the dark colours live inside it.
STYLE = '''text{font-family:system-ui,-apple-system,"Segoe UI",Helvetica,Arial,sans-serif;fill:#191919}
.s{fill:#5f5f5f}.o{fill:#b9b9b6}.c{fill:#0f766e}.b{font-weight:600}.card{fill:#fff;stroke:#d9d9d6}
@media(prefers-color-scheme:dark){text{fill:#efefef}.s{fill:#a6a6a6}.o{fill:#6a6a68}.c{fill:#2dd4bf}.card{fill:#161b1f;stroke:#30363d}}'''


def number(value, lang):
    text = f'{value:g}'
    return text.replace('.', ',') if lang == 'id' else text


def bars(rows, x, y, label, width, show):
    top, out = max(v for _, v in rows), []
    for i, (name, value) in enumerate(rows):
        at, w, mine = y + i * 34, max(5, value / top * width), name.startswith('Cure')
        bold = ' class="b"' if mine else ''
        out.append(f'<text{bold} x="{x + label - 12}" y="{at + 16}" font-size="17" text-anchor="end">{name}</text>'
                   f'<path class="{"c" if mine else "o"}" d="M{x + label} {at}h{w - 4:.1f}q4 0 4 4v14q0 4-4 4h-{w - 4:.1f}z"/>'
                   f'<text{bold} x="{x + label + w + 9:.1f}" y="{at + 17}" font-size="17">{show(value)}</text>')
    return ''.join(out)


def save(name, width, height, alt, body):
    os.makedirs(OUT, exist_ok=True)
    with open(os.path.join(OUT, name), 'w', encoding='utf-8', newline='\n') as f:
        f.write(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {width} {height}" role="img" aria-label="{alt}">'
                f'<style>{STYLE}</style>{body}</svg>\n')


for lang, words in WORDS.items():
    body, alt = [], []
    for i, (key, rows) in enumerate((('size', SIZE), ('memory', MEMORY), ('start', START), ('sort', SORT))):
        title, unit = words[key]
        x, y = 1 + (i % 2) * 424, 1 + (i // 2) * 226
        body.append(f'<rect class="card" x="{x}" y="{y}" width="410" height="212" rx="12"/>'
                    f'<text class="b" x="{x + 20}" y="{y + 34}" font-size="19">{title}'
                    f'<tspan class="s" font-size="14" font-weight="400" dx="8">{unit}</tspan></text>'
                    + bars(rows, x + 8, y + 58, 70, 245, lambda v: number(v, lang)))
        alt.append(f'{title} ({unit}): ' + ', '.join(f'{n} {number(v, lang)}' for n, v in rows))
    save(f'at-a-glance-{lang}.svg', 836, 440, '. '.join(alt) + '. ' + words['shorter'], ''.join(body))

    title, sub = words['algorithms']
    show = lambda v: f'{v:.2f}x'.replace('.', ',') if lang == 'id' else f'{v:.2f}x'
    save(f'algorithms-{lang}.svg', 836, 294, f'{title}: ' + ', '.join(f'{n} {show(v)}' for n, v in ALGORITHMS),
         f'<rect class="card" x="1" y="1" width="834" height="292" rx="12"/><text class="b" x="21" y="35" font-size="19">{title}</text>'
         f'<text class="s" x="21" y="59" font-size="15">{sub}</text>' + bars(ALGORITHMS, 12, 80, 172, 540, show))
