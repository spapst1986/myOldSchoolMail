#!/usr/bin/env python3
"""Zeichnet die Spielkarten und erzeugt src/MyOldschoolMail.App/Cards.xaml.

Aufruf: python3 tools/make-cards.py [Vorschau.html]
Alle Bilder sind eigene Zeichnungen für dieses Programm, keine Vorlage wurde übernommen. Ecken und Zehner setzt CardFace.cs
aus den Farbsymbolen zusammen. Hier stehen Farbsymbole (100 × 100) und die Köpfe (200 × 150, obere Hälfte einer Bildkarte).
"""
import pathlib
import sys

INK, RED, GREEN, GOLD, BROWN, BLUE = "#14171A", "#C62828", "#2E7D32", "#F2B51D", "#8A5A2B", "#1B4F8A"
SKIN, WHITE, DARKRED, DARKGREEN, GREY = "#F6D2B0", "#FFFFFF", "#8E1B1B", "#1B5E20", "#B9BDC2"


def ell(cx, cy, rx, ry=None):
    ry = ry or rx
    return f"M{cx - rx},{cy} A{rx},{ry} 0 1 1 {cx + rx},{cy} A{rx},{ry} 0 1 1 {cx - rx},{cy} Z"


def s(path, fill=None, stroke=INK, width=2.5):
    return path, fill, stroke, width


HEART = "M50,90 C20,65 6,48 6,31 C6,17 17,8 29,8 C39,8 47,14 50,23 C53,14 61,8 71,8 C83,8 94,17 94,31 C94,48 80,65 50,90 Z"

SUITS = {
    # Französisch
    "heart": [s(HEART, RED, None)],
    "diamond": [s("M50,4 C60,22 72,38 88,50 C72,62 60,78 50,96 C40,78 28,62 12,50 C28,38 40,22 50,4 Z", RED, None)],
    "spade": [s("M50,5 C62,24 92,42 92,63 C92,77 81,84 71,84 C63,84 56,80 53,73 C54,83 58,91 65,96 L35,96 C42,91 46,83 47,73 "
                "C44,80 37,84 29,84 C19,84 8,77 8,63 C8,42 38,24 50,5 Z", INK, None)],
    "club": [s(ell(50, 27, 21), INK, None), s(ell(27, 58, 21), INK, None), s(ell(73, 58, 21), INK, None),
             s("M44,40 L56,40 L55,60 C56,78 60,90 67,96 L33,96 C40,90 44,78 45,60 Z", INK, None)],
    # Doppeldeutsch
    "herz": [s(HEART, RED, DARKRED, 3), s("M24,20 C16,24 15,34 19,42", None, "#F08A8A", 5)],
    "laub": [s("M50,6 C58,16 64,18 78,20 C76,30 80,36 90,44 C82,56 70,66 54,68 L54,78 C56,86 60,90 66,94 L52,96 C48,90 46,84 46,68 "
               "C30,66 18,56 10,44 C20,36 24,30 22,20 C36,18 42,16 50,6 Z", GREEN, DARKGREEN, 3),
             s("M50,18 L50,66 M50,44 L32,32 M50,44 L68,32 M50,58 L28,48 M50,58 L72,48", None, "#A5D6A7", 3)],
    "eichel": [s("M50,96 C72,84 78,62 76,44 L24,44 C22,62 28,84 50,96 Z", GOLD, BROWN, 3),
               s("M38,54 C37,66 40,76 46,84", None, "#FFE7A3", 5),
               s("M18,46 C14,24 30,14 50,14 C70,14 86,24 82,46 C62,52 38,52 18,46 Z", GREEN, DARKGREEN, 3),
               s("M50,14 C50,8 53,4 60,3", None, BROWN, 6),
               s("M28,24 L40,48 M44,16 L58,49 M62,16 L74,46 M72,24 L60,48 M56,16 L42,49 M38,16 L26,46", None, DARKGREEN, 2)],
    "schellen": [s(ell(50, 52, 41), GOLD, BROWN, 3), s("M42,12 A8,8 0 1 1 58,12", None, BROWN, 5),
                 s("M10,46 C36,54 64,54 90,46 L91,58 C64,66 36,66 9,58 Z", RED, BROWN, 2.5),
                 s("M50,66 L50,86", None, INK, 6), s(ell(50, 71, 6), INK, None),
                 s("M24,34 C28,26 34,21 41,19", None, "#FFF1BF", 5)],
}

# Je Farbe: Gewand, Besatz, Haar
LOOK = {
    "heart": (RED, GOLD, "#C98B2B"), "diamond": ("#D9822B", BLUE, "#7A4A1E"), "spade": (BLUE, GOLD, "#3A2A1E"), "club": (GREEN, RED, "#8A5A2B"),
    "herz": (RED, GREEN, "#7A4A1E"), "laub": (GREEN, GOLD, "#C98B2B"), "eichel": (BLUE, RED, "#3A2A1E"), "schellen": ("#D9822B", GREEN, "#8A5A2B"),
}


def face(beard=None, moustache=None, lips=False):
    p = [s("M88,78 L88,98 L112,98 L112,78 Z", SKIN), s("M78,46 C78,30 122,30 122,46 L121,64 C119,80 108,88 100,88 C92,88 81,80 79,64 Z", SKIN)]
    if beard:
        p.append(s("M79,60 C82,68 88,68 92,67 L108,67 C112,68 118,68 121,60 C122,84 112,104 100,108 C88,104 78,84 79,60 Z", beard))
    p += [s("M85,51 C88,48 92,48 95,51 M105,51 C108,48 112,48 115,51", None, INK, 2.5),
          s(ell(90, 56, 2.6), INK, None), s(ell(110, 56, 2.6), INK, None), s("M100,56 L97,66 L102,66", None, INK, 2)]
    if moustache:
        p.append(s("M100,69 C94,66 88,69 84,74 C91,76 97,75 100,72 C103,75 109,76 116,74 C112,69 106,66 100,69 Z", moustache))
    if beard:
        p.append(s("M95,76 C98,78 102,78 105,76", None, DARKRED, 3))
    elif not moustache:
        p.append(s("M94,75 C97,79 103,79 106,75 C103,73 97,73 94,75 Z", RED if lips else None, DARKRED, 2))
    if lips:
        p += [s(ell(86, 67, 4), "#F2A9A0", None), s(ell(114, 67, 4), "#F2A9A0", None)]
    return p


def body(robe, trim, inner=WHITE):
    return [s("M22,152 C24,118 46,100 82,94 L118,94 C154,100 176,118 178,152 Z", robe),
            s("M82,94 L118,94 L108,152 L92,152 Z", trim), s("M100,102 L100,152", None, INK, 1.5),
            *[s(ell(100, y, 3.4), GOLD) for y in (112, 127, 142)],
            s("M44,112 C52,124 54,138 53,152 M156,112 C148,124 146,138 147,152", None, INK, 2)]


def hand(x, y):
    return s(ell(x, y, 9, 8), SKIN)


def king(robe, trim, hair):
    ermine = [s("M54,104 C70,92 82,90 100,98 C118,90 130,92 146,104 C132,120 116,122 100,116 C84,122 68,120 54,104 Z", WHITE)]
    ermine += [s(f"M{x},{y} l3,7 l-6,0 Z", INK, None) for x, y in ((68, 103), (84, 106), (100, 104), (116, 106), (132, 103))]
    return [s("M74,44 C64,60 66,84 74,96 L126,96 C134,84 136,60 126,44 Z", hair), *body(robe, trim), *ermine, *face(beard=hair, moustache=hair),
            s("M74,42 L70,12 L85,26 L100,6 L115,26 L130,12 L126,42 C110,36 90,36 74,42 Z", GOLD),
            s("M75,42 C90,35 110,35 125,42 L126,35 C110,28 90,28 74,35 Z", trim, INK, 2),
            *[s(ell(x, y, 3.6), RED) for x, y in ((70, 11), (100, 5.5), (130, 11))],
            s("M166,40 L166,150", None, INK, 8), s("M166,40 L166,150", None, GOLD, 4.5), s(ell(166, 32, 9), GOLD), s("M166,12 L166,24 M160,17 L172,17", None, INK, 4),
            hand(166, 116)]


def queen(robe, trim, hair):
    return [s("M72,46 C58,64 60,98 66,112 C80,118 120,118 134,112 C140,98 142,64 128,46 C120,26 80,26 72,46 Z", hair), *body(robe, trim),
            s("M82,94 C88,108 112,108 118,94", None, GOLD, 4), s(ell(100, 107, 5), RED), *face(lips=True),
            s("M78,50 C82,38 92,34 100,40 C108,34 118,38 122,50 C124,34 112,26 100,26 C88,26 76,34 78,50 Z", hair, INK, 2),
            s("M78,30 L75,10 L87,20 L100,5 L113,20 L125,10 L122,30 C108,25 92,25 78,30 Z", GOLD),
            *[s(ell(x, y, 3), trim) for x, y in ((75, 9), (100, 4.5), (125, 9))],
            s("M38,126 C36,110 36,96 38,84", None, GREEN, 4), s("M37,108 C30,106 27,100 27,95 C33,96 37,101 37,108 Z", GREEN, INK, 1.5),
            *[s(ell(38 + dx, 70 + dy, 7), RED, INK, 1.5) for dx, dy in ((0, -9), (9, -2), (6, 8), (-6, 8), (-9, -2))], s(ell(38, 70, 5), GOLD, INK, 1.5),
            hand(39, 128)]


def jack(robe, trim, hair):
    return [s("M74,44 C68,58 68,76 74,86 L126,86 C132,76 132,58 126,44 Z", hair), *body(robe, trim),
            s("M76,92 C84,104 116,104 124,92 L128,104 C114,116 86,116 72,104 Z", WHITE), *face(),
            s("M66,38 C64,20 84,10 104,12 C126,12 138,24 136,38 C114,32 88,32 66,38 Z", robe),
            s("M66,38 C88,31 114,31 136,38 L135,45 C114,38 88,38 67,45 Z", trim),
            s("M124,22 C134,6 150,2 162,8 C156,20 142,28 126,28 Z", WHITE), s("M126,25 C138,20 148,14 158,9", None, INK, 1.5),
            s("M36,34 L36,150", None, INK, 7), s("M36,34 L36,150", None, BROWN, 4), s("M36,8 L42,30 L36,38 L30,30 Z", GREY),
            s("M39,40 C52,34 58,44 54,58 C50,52 44,52 39,56 Z", GREY), hand(36, 116)]


def ober(robe, trim, hair):
    return [s("M74,44 C68,60 68,82 76,92 L124,92 C132,82 132,60 126,44 Z", hair), *body(robe, trim),
            s("M74,94 C84,108 116,108 126,94 L122,88 C110,96 90,96 78,88 Z", WHITE), *face(moustache=hair),
            s("M80,40 C80,14 88,8 100,8 C112,8 120,14 120,40 Z", robe), s("M52,40 C70,28 130,28 148,40 C130,50 70,50 52,40 Z", robe),
            s("M80,34 C92,30 108,30 120,34 L120,27 C108,23 92,23 80,27 Z", trim, INK, 2),
            s("M118,28 C126,4 146,-2 160,6 C154,18 142,28 120,32 Z", RED if robe != RED else GREEN), s("M121,29 C134,22 146,14 156,8", None, INK, 1.5),
            s("M164,18 L170,30 L168,112 L160,112 L158,30 Z", GREY), s("M164,28 L164,110", None, INK, 1.5), s("M146,114 L182,114", None, INK, 9),
            s("M147,114 L181,114", None, GOLD, 5), s("M164,118 L164,140", None, BROWN, 8), hand(164, 128)]


def unter(robe, trim, hair):
    return [s("M75,42 C70,54 70,70 76,80 L124,80 C130,70 130,54 125,42 Z", hair), *body(robe, trim),
            s("M50,100 L128,152 L112,152 L42,106 Z", trim), *face(),
            s("M76,40 C74,22 86,14 100,14 C114,14 126,22 124,40 C110,34 90,34 76,40 Z", trim),
            s("M74,42 C88,33 112,33 126,42 L125,34 C112,27 88,27 75,34 Z", robe), s(ell(100, 13, 5), GOLD),
            s("M32,96 A26,26 0 1 0 60,72", None, INK, 13), s("M32,96 A26,26 0 1 0 60,72", None, GOLD, 9),
            s("M60,60 L78,54 L78,88 L60,82 Z", GOLD), s("M25,92 L38,96", None, INK, 5), hand(40, 118)]


COURTS = {"king": king, "queen": queen, "jack": jack, "ober": ober, "unter": unter}
FRENCH, GERMAN = ("club", "spade", "heart", "diamond"), ("eichel", "laub", "herz", "schellen")


def drawings():
    for name, shapes in SUITS.items():
        yield "suit-" + name, 100, 100, shapes
    for suits, courts in ((FRENCH, ("king", "queen", "jack")), (GERMAN, ("king", "ober", "unter"))):
        for suit in suits:
            for court in courts:
                yield f"{court}-{suit}", 200, 150, COURTS[court](*LOOK[suit])


def xaml():
    lines = ['<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"',
             '                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">',
             "    <!-- Eigene Zeichnungen. Erzeugt mit tools/make-cards.py, nicht von Hand ändern. -->"]
    for name, w, h, shapes in drawings():
        # Was die Figur hält, gehört nach rechts: Links oben steht das Zeichen der Karte.
        mirror = ' Transform="-1,0,0,1,200,0"' if name.split("-")[0] in ("queen", "jack", "unter") else ""
        lines.append(f'    <DrawingGroup x:Key="card-{name}" ClipGeometry="M0,0 H{w} V{h} H0 Z"{mirror}>')
        for path, fill, stroke, width in shapes:
            brush = f' Brush="{fill}"' if fill else ""
            geometry = f'Geometry="F1 {path}"'
            if stroke:
                lines.append(f'        <GeometryDrawing{brush} {geometry}><GeometryDrawing.Pen><Pen Brush="{stroke}" Thickness="{width}" '
                             'StartLineCap="Round" EndLineCap="Round" LineJoin="Round"/></GeometryDrawing.Pen></GeometryDrawing>')
            else:
                lines.append(f"        <GeometryDrawing{brush} {geometry}/>")
        lines.append("    </DrawingGroup>")
    return "\n".join(lines + ["</ResourceDictionary>", ""])


def preview():
    html = '<body style="background:#486;font-family:sans-serif">'
    for name, w, h, shapes in drawings():
        art = "".join(f'<path d="{p}" fill="{f or "none"}" stroke="{c or "none"}" stroke-width="{t}" stroke-linecap="round" stroke-linejoin="round"/>'
                      for p, f, c, t in shapes)
        html += f'<svg viewBox="0 0 {w} {h}" width="{w * 0.95}" style="background:#fff;margin:4px">{art}</svg>'
    return html


if __name__ == "__main__":
    target = pathlib.Path(__file__).parent.parent / "src/MyOldschoolMail.App/Cards.xaml"
    target.write_text(xaml(), encoding="utf-8")
    if len(sys.argv) > 1:
        pathlib.Path(sys.argv[1]).write_text(preview(), encoding="utf-8")
