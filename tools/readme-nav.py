"""The README's two rows under the logo, each a one-row table, one linked picture per cell: the links to the headings
(each with the heading's own pixel icon, docs/icons/h), and under them the other language and what CuttingBoard needs
(Windows 11, the driver) and its licence, each with a pixel square. Adapted from Vellum's scripts/readme-nav.py, which
explains the choices: a table keeps the cells side by side on every site; equal cells give one label size everywhere;
transparent pictures, as GitHub pads every cell; one colour for GitHub's light and dark themes.

Writes docs/nav/<lang>-<name>.svg for English and Traditional Chinese, then the rows between <!-- nav --> and
<!-- /nav --> in README.md and README.zh-TW.md.

    python3 -B tools/readme-nav.py
"""

import os
import re

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ICONS = os.path.join(ROOT, "docs", "icons", "h")
OUT = os.path.join(ROOT, "docs", "nav")

TEXT, SOFT, LANG = "#9C968C", "#9C968C", "#E5533F"   # read on GitHub's light and dark themes alike; the tomato's red
FONT = "-apple-system, 'Segoe UI', 'Helvetica Neue', Helvetica, Arial, 'PingFang TC', 'Microsoft JhengHei', 'Noto Sans TC', sans-serif"
H, SIZE, GAP, ICON = 44, 17, 9, 4 / 3        # the links: height, font size, icon to label, the icons' scale
META_H, META_SIZE, SQ = 40, 16, 10            # the lower row
TRIM, ZOOM = 4, 4                             # room beside the longest label; drawn size

README = {"en": "README.md", "zh": "README.zh-TW.md"}
LINKS = {
    "en": ["Why", "Features", "Install", "Start", "Build", "FAQ"],
    "zh": ["選我！", "功能", "安裝", "開始", "建置", "問答"],
}
HEADS = {
    "en": ["why-not-the-drivers-own-panel", "features", "install", "quick-start", "build", "faq"],
    "zh": ["為何不用驅動程式附的面板", "功能", "安裝", "快速開始", "建置", "常見問題"],
}
ICON_OF = ["star", "blocks", "download", "play", "braces", "question"]
DRIVER = "https://github.com/vitoplantamura/MagicTrackpad2ForWindows/releases"
# the lower row: (file name, label, square colour or None for the other language, link, alt text)
META = {
    "en": [("lang", "繁體中文", None, "README.zh-TW.md", "繁體中文"),
           ("windows", "Windows 11", "#3B8EDB", None, "Windows 11"),
           ("driver", "Needs the driver", "#CB8A4E", DRIVER, "Needs the MagicTrackpad2ForWindows driver"),
           ("license", "GPLv2 license", "#2FA84F", "LICENSE", "GPLv2 license")],
    "zh": [("lang", "English", None, "README.md", "English"),
           ("windows", "Windows 11", "#3B8EDB", None, "Windows 11"),
           ("driver", "需安裝驅動程式", "#CB8A4E", DRIVER, "需安裝 MagicTrackpad2ForWindows 驅動程式"),
           ("license", "GPLv2 授權", "#2FA84F", "LICENSE", "GPLv2 授權")],
}

# advance widths (of 1000) of a semibold sans, enough to size a picture; CJK is one em
NARROW, WIDE = set("fijlrt "), {"m": 833, "w": 722, "W": 944}


def text_width(t: str, size: int = SIZE) -> float:
    w = 0
    for c in t:
        if ord(c) > 0x2E80: w += 1000
        elif c in NARROW: w += 278
        elif c in WIDE: w += WIDE[c]
        elif c.isupper(): w += 667
        else: w += 556
    return w * size / 1000 * 1.07


def icon(name: str, x: float, y: float):
    svg = open(os.path.join(ICONS, name + ".svg"), encoding="utf-8").read()
    vw, vh = map(int, re.search(r'viewBox="0 0 (\d+) (\d+)"', svg).groups())
    rects = re.findall(r'<rect x="(\d+)" y="(\d+)" width="(\d+)" height="(\d+)" fill="(#\w+)"/>', svg)
    k = ICON
    body = "".join(f'<rect x="{x + int(a) * k:g}" y="{y + int(b) * k:g}" width="{int(w) * k:g}" height="{int(h) * k:g}" fill="{f}"/>' for a, b, w, h, f in rects)
    return body, round(vw * k), round(vh * k)


def text(x: float, h: int, size: int, label: str, colour: str) -> str:
    return f'<text x="{x:g}" y="{h / 2 + size * 0.35:.1f}" font-family="{FONT}" font-size="{size}" font-weight="600" fill="{colour}">{label}</text>'


def link_item(name: str, label: str):
    """(content width, draw(x) -> svg body) for one link: the icon, then its label"""
    _, iw, ih = icon(name, 0, 0)
    def draw(x):
        return icon(name, x, (H - ih) // 2)[0] + text(x + iw + GAP, H, SIZE, label, TEXT)
    return iw + GAP + text_width(label), draw


def meta_item(label: str, sq):
    """(content width, draw(x) -> svg body) for one piece of the lower row: the other language in orange, or a fact
    after its square"""
    tw = text_width(label, META_SIZE)
    if sq is None:
        return tw, lambda x: text(x, META_H, META_SIZE, label, LANG)
    def draw(x):
        return f'<rect x="{x:g}" y="{(META_H - SQ) // 2}" width="{SQ}" height="{SQ}" fill="{sq}"/>' + text(x + SQ + 8, META_H, META_SIZE, label, SOFT)
    return SQ + 8 + tw, draw


def row(items: list, h: int) -> list:
    """(svg, cell share in %) for each item: every cell the same width and every picture the same size, its contents
    centred. Equal columns are the only way the labels come out one size on every site: GitHub, Obsidian's app and its
    website each pad a cell differently, and a cell's padding takes a bigger share of a narrow cell than of a wide one."""
    W = round(max(w for w, _ in items) + TRIM)   # as wide as the longest label: the labels fill their cells
    out = []
    for w, draw in items:
        svg = f'<svg xmlns="http://www.w3.org/2000/svg" width="{W * ZOOM}" height="{h * ZOOM}" viewBox="0 0 {W} {h}" shape-rendering="crispEdges">{draw(round((W - w) / 2))}</svg>\n'
        out.append((svg, 100 / len(items)))
    return out


def cell(share: float, src: str, alt: str, href) -> str:
    """align="middle" so the picture sits in the middle of its cell on GitHub, not on the text's baseline. No width: the
    picture fills its cell by itself (its size is larger than any cell, and the sites cap pictures at their box), and
    Obsidian's own README view read width="100%" as 100 px, every label a different size"""
    img = f'<img src="{src}" align="middle" alt="{alt}">'
    return f'<td width="{share:.2f}%">' + (f'<a href="{href}">{img}</a>' if href else img) + "</td>"


def write(name: str, svg: str):
    open(os.path.join(OUT, name + ".svg"), "w", encoding="utf-8").write(svg)


def main():
    os.makedirs(OUT, exist_ok=True)
    for lang in LINKS:
        links = row([link_item(n, l) for n, l in zip(ICON_OF, LINKS[lang])], H)
        meta = row([meta_item(label, sq) for _, label, sq, _, _ in META[lang]], META_H)
        cells = [[], []]
        for (svg, share), name, label, head in zip(links, ICON_OF, LINKS[lang], HEADS[lang]):
            write(f"{lang}-{name}", svg)
            cells[0].append(cell(share, f"docs/nav/{lang}-{name}.svg", label, f"#-{head}"))
        for (svg, share), (name, _, _, href, alt) in zip(meta, META[lang]):
            write(f"{lang}-{name}", svg)
            cells[1].append(cell(share, f"docs/nav/{lang}-{name}.svg", alt, href))
        block = "<!-- nav -->\n" + "".join(f"<table><tr>{''.join(c)}</tr></table>\n" for c in cells) + "<!-- /nav -->"
        path = os.path.join(ROOT, README[lang])
        old = open(path, encoding="utf-8").read()
        new = re.sub(r"<!-- nav -->.*?<!-- /nav -->", lambda _: block, old, count=1, flags=re.S)
        if new == old and block not in old: raise SystemExit(f"{path}: no <!-- nav --> … <!-- /nav --> to fill")
        if new != old: open(path, "w", encoding="utf-8").write(new)
        print(path, "rows written")


if __name__ == "__main__":
    main()
