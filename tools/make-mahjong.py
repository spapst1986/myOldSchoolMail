#!/usr/bin/env python3
"""Zeichnet die Mahjong-Steine und erzeugt src/MyOldschoolMail.App/Mahjong.xaml.

Aufruf: python3 tools/make-mahjong.py <NotoSerifCJK-Bold.ttc> [Vorschau.html]   (braucht fonttools)
Kreise, Bambus, Blume und Schmetterling sind eigene Zeichnungen. Die chinesischen Zeichen sind Umrisse aus der Schrift
Noto Serif CJK (SIL Open Font License), weil nicht jedes Windows eine passende Schrift hat.
Ein Stein ist 60 × 80 groß. Links oben bleibt Platz für Zahl oder Buchstaben, die setzt MahjongBoard.cs dazu.
"""
import pathlib
import sys

from fontTools.pens.boundsPen import BoundsPen
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.transformPen import TransformPen
from fontTools.ttLib import TTCollection

INK, RED, GREEN, BLUE = "#14171A", "#C62828", "#2E7D32", "#1B4F8A"
DARKGREEN, GOLD, ORANGE, BROWN, ROSE, DARKROSE = "#1B5E20", "#F2B51D", "#E07B16", "#6B3F1D", "#E0567E", "#9C2A50"
WHITE = "#FFFFFF"

face = next(f for f in TTCollection(sys.argv[1]).fonts if f["name"].getDebugName(1).endswith("CJK TC"))
glyphs, cmap = face.getGlyphSet(), face.getBestCmap()


def ell(cx, cy, rx, ry=None):
    ry = ry or rx
    return f"M{cx - rx:g},{cy:g} A{rx:g},{ry:g} 0 1 1 {cx + rx:g},{cy:g} A{rx:g},{ry:g} 0 1 1 {cx - rx:g},{cy:g} Z"


def shape(path, fill=None, stroke=None, width=1.5):
    return path, fill, stroke, width


def glyph(char, cx, cy, size, color):
    """Das Zeichen mit seiner Mitte bei cx, cy; size ist die Schriftgröße."""
    g = glyphs[cmap[ord(char)]]
    bounds = BoundsPen(glyphs)
    g.draw(bounds)
    x0, y0, x1, y1 = bounds.bounds
    k = size / face["head"].unitsPerEm
    pen = SVGPathPen(glyphs, lambda v: f"{v:.2f}".rstrip("0").rstrip("."))
    g.draw(TransformPen(pen, (k, 0, 0, -k, cx - (x0 + x1) / 2 * k, cy + (y0 + y1) / 2 * k)))
    return shape(pen.getCommands(), color)


def dot(cx, cy, r, color):
    return [shape(ell(cx, cy, r), color), shape(ell(cx, cy, r * 0.62), None, WHITE, r * 0.16), shape(ell(cx, cy, r * 0.24), WHITE)]


def stick(cx, cy, h, color, w=8):
    x, y, r = cx - w / 2, cy - h / 2, w / 2
    body = f"M{x:g},{y + r:g} A{r:g},{r:g} 0 0 1 {x + w:g},{y + r:g} L{x + w:g},{y + h - r:g} A{r:g},{r:g} 0 0 1 {x:g},{y + h - r:g} Z"
    return [shape(body, color), shape(f"M{x - 1:g},{cy:g} L{x + w + 1:g},{cy:g}", None, color, 2.6),
            shape(f"M{cx:g},{y + 3.5:g} L{cx:g},{cy - 3:g} M{cx:g},{cy + 3:g} L{cx:g},{y + h - 3.5:g}", None, WHITE, 1.4)]


L, C, R = 13, 30, 47
A, M, Z = 29, 49, 69      # drei Reihen
DOTS = {
    2: (12.5, [(C, 34, GREEN), (C, 63, BLUE)]),
    3: (9.4, [(L, 30, BLUE), (C, 49, RED), (R, 68, GREEN)]),
    4: (11.5, [(17, 35, BLUE), (43, 35, GREEN), (17, 63, GREEN), (43, 63, BLUE)]),
    5: (8.2, [(L, 30, BLUE), (R, 30, GREEN), (C, 49, RED), (L, 68, GREEN), (R, 68, BLUE)]),
    6: (9.2, [(18, A, GREEN), (42, A, GREEN), (18, M, RED), (42, M, RED), (18, Z, RED), (42, Z, RED)]),
    7: (7.2, [(L, 26, GREEN), (C, 32, GREEN), (R, 38, GREEN), (18, 53, RED), (42, 53, RED), (18, 70, RED), (42, 70, RED)]),
    8: (6.6, [(x, y, BLUE) for y in (26, 41, 56, 71) for x in (18, 42)]),
    9: (7.6, [(x, y, c) for y, c in ((A, GREEN), (M, RED), (Z, BLUE)) for x in (L, C, R)]),
}
BAMBOO = {
    2: (24, [(C, 34, BLUE), (C, 62, GREEN)]),
    3: (24, [(C, 34, BLUE), (18, 62, GREEN), (42, 62, GREEN)]),
    4: (24, [(18, 34, BLUE), (42, 34, GREEN), (18, 62, GREEN), (42, 62, BLUE)]),
    5: (24, [(L, 34, GREEN), (R, 34, BLUE), (C, 48, RED), (L, 62, BLUE), (R, 62, GREEN)]),
    6: (24, [(x, y, c) for y, c in ((34, GREEN), (62, BLUE)) for x in (L, C, R)]),
    7: (16, [(C, 28, RED)] + [(x, y, c) for y, c in ((48, GREEN), (67, BLUE)) for x in (L, C, R)]),
    8: (24, [(x, y, c) for y, c in ((34, GREEN), (62, BLUE)) for x in (9, 23, 37, 51)]),
    9: (16, [(x, y, c) for x, c in ((L, RED), (C, BLUE), (R, GREEN)) for y in (29, 48, 67)]),
}

big_dot = [shape(ell(30, 49, 24), GREEN), shape(ell(30, 49, 20), None, WHITE, 1.6), shape(ell(30, 49, 14.5), RED),
           shape(ell(30, 49, 10.5), None, WHITE, 1.6), shape(ell(30, 49, 4), WHITE)]
# Eins im Bambus: ein einzelner Trieb mit Blättern
shoot = [shape("M34,31 C42,18 52,18 57,20 C53,28 45,34 34,33 Z", GREEN), shape("M34,45 C44,36 53,37 57,40 C52,47 44,50 34,48 Z", GREEN),
         shape("M26,40 C18,30 9,31 4,34 C8,42 16,46 26,43 Z", GREEN),
         shape("M25,25 L35,25 L34,42 L36,59 L35,76 L25,76 L26,59 L24,42 Z", GREEN),
         shape("M22.5,42 L37.5,42 M22.5,59 L37.5,59", None, DARKGREEN, 3), shape("M30,29 L30,37 M30,47 L30,54 M30,64 L30,71", None, WHITE, 1.8)]
PETAL = "M30,37 C20,30 20,14 30,10 C40,14 40,30 30,37 Z"


def turned(path, angle, cx=30, cy=37):
    import math
    import re
    a = math.radians(angle)
    f = lambda m: (lambda x, y: f"{cx + x * math.cos(a) - y * math.sin(a):.1f},{cy + x * math.sin(a) + y * math.cos(a):.1f}")(
        float(m[1]) - cx, float(m[2]) - cy)
    return re.sub(r"(-?[\d.]+),(-?[\d.]+)", f, path)


flower = [shape("M30,40 C31,54 30,64 28,75", None, DARKGREEN, 3), shape("M29,66 C36,54 46,54 53,57 C49,67 40,71 29,69 Z", GREEN),
          shape("M29,72 C22,60 14,60 7,63 C11,71 19,75 29,74 Z", GREEN)] + [
    shape(turned(PETAL, 72 * i), ROSE, DARKROSE, 1.2) for i in range(5)] + [shape(ell(30, 37, 6.5), GOLD, BROWN, 1.2)]


def wing(m):
    x = lambda v: f"{30 + m * v:g}"
    return [shape(f"M{x(1)},36 C{x(6)},16 {x(20)},10 {x(26)},16 C{x(29)},26 {x(22)},40 {x(1)},42 Z", ORANGE, BROWN, 1.6),
            shape(f"M{x(1)},42 C{x(16)},40 {x(24)},48 {x(21)},58 C{x(16)},68 {x(5)},62 {x(1)},47 Z", GOLD, BROWN, 1.6),
            shape(ell(30 + m * 19, 23, 4), WHITE), shape(ell(30 + m * 13, 53, 3.4), BLUE),
            shape(f"M{x(1)},30 C{x(2)},22 {x(5)},16 {x(9)},13", None, BROWN, 1.6)]


butterfly = wing(-1) + wing(1) + [shape(ell(30, 44, 2.8, 15), BROWN)]

TILES = {"dot-1": big_dot, "bamboo-1": shoot}
for n in range(1, 10):
    if n > 1:
        r, places = DOTS[n]
        TILES[f"dot-{n}"] = [p for x, y, c in places for p in dot(x, y, r, c)]
        h, places = BAMBOO[n]
        TILES[f"bamboo-{n}"] = [p for x, y, c in places for p in stick(x, y, h, c)]
    TILES[f"character-{n}"] = [glyph("一二三四五六七八九"[n - 1], 34, 25, 28, BLUE), glyph("萬", 30, 57, 38, RED)]
for name, char in (("east", "東"), ("south", "南"), ("west", "西"), ("north", "北")):
    TILES["wind-" + name] = [glyph(char, 30, 48, 50, INK)]
TILES["dragon-red"] = [glyph("中", 30, 40, 58, RED)]
TILES["dragon-green"] = [glyph("發", 30, 40, 54, GREEN)]
TILES["dragon-white"] = [shape("M10,10 L50,10 L50,70 L10,70 Z", None, BLUE, 5), shape("M17,17 L43,17 L43,63 L17,63 Z", None, BLUE, 2)]
TILES["flower"], TILES["butterfly"] = flower, butterfly

lines = ['<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"',
         '                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">',
         "    <!-- Eigene Zeichnungen, chinesische Zeichen aus Noto Serif CJK. Erzeugt mit tools/make-mahjong.py, nicht von Hand ändern. -->"]
for name, shapes in TILES.items():
    lines.append(f'    <DrawingGroup x:Key="mahjong-{name}" ClipGeometry="M0,0 H60 V80 H0 Z">')
    for path, fill, stroke, width in shapes:
        brush = f' Brush="{fill}"' if fill else ""
        start = f'        <GeometryDrawing{brush} Geometry="F1 {path}"'
        lines.append(start + (f'><GeometryDrawing.Pen><Pen Brush="{stroke}" Thickness="{width:g}" StartLineCap="Round" EndLineCap="Round" '
                              'LineJoin="Round"/></GeometryDrawing.Pen></GeometryDrawing>' if stroke else "/>"))
    lines.append("    </DrawingGroup>")
lines.append("</ResourceDictionary>")
target = pathlib.Path(__file__).resolve().parent.parent / "src/MyOldschoolMail.App/Mahjong.xaml"
target.write_text("\n".join(lines) + "\n", encoding="utf-8")

if len(sys.argv) > 2:
    def svg(shapes):
        body = "".join(f'<path d="{p}" fill="{f or "none"}" stroke="{s or "none"}" stroke-width="{w}" stroke-linecap="round" stroke-linejoin="round"/>'
                       for p, f, s, w in shapes)
        return f'<svg width="120" height="160" viewBox="0 0 60 80" style="border:1px solid #777;border-radius:8px;margin:4px;background:#fffdf6">{body}</svg>'
    pathlib.Path(sys.argv[2]).write_text("<meta charset=utf-8>" + "".join(svg(s) for s in TILES.values()), encoding="utf-8")
