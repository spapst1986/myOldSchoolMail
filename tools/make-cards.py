#!/usr/bin/env python3
"""Zeichnet die Spielkarten und erzeugt src/MyOldschoolMail.App/Cards.xaml.

Aufruf: python3 tools/make-cards.py [Vorschau.html]
Alle Bilder sind eigene Zeichnungen für dieses Programm, keine Vorlage wurde übernommen. Vom überlieferten doppeldeutschen Blatt
stammen nur die Themen: Figuren aus dem Wilhelm Tell und die vier Jahreszeiten. Ecken, Zehner und Namen setzt CardFace.cs dazu.
Hier stehen Farbsymbole (100 × 100) und Bilder (200 × 162, obere Hälfte einer Karte). Die linke obere Ecke bleibt frei für das
Zeichen der Karte.
"""
import pathlib
import re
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

# ---- Doppeldeutsches Bild: Tell-Figuren und Jahreszeiten (200 × 162, Mitte der Figur bei x = 116) ----

SHADE, LIGHT, PALE = "#30000000", "#50FFFFFF", "#F3E7CF"
STEEL, STRAW, LEATHER, NIGHT, SILVER = "#AEB9C4", "#E9C46A", "#7B4B26", "#2B2E3A", "#E4E3DE"


def move(shapes, dx=0.0, dy=0.0, k=1.0, flip=False):
    """Verschiebt, vergrößert oder spiegelt Formen. Die Pfade dürfen dafür nur M, L, C, A und Z enthalten."""
    def path(p):
        out, tokens = [], re.findall(r"[MLCAZ]|-?[\d.]+", p)
        i, command = 0, ""
        point = lambda x, y: f"{(-float(x) if flip else float(x)) * k + dx:.1f},{float(y) * k + dy:.1f}"
        while i < len(tokens):
            if tokens[i].isalpha():
                command = tokens[i]
                i += 1
                if command == "Z":
                    out.append("Z")
                    continue
            if command == "A":
                rx, ry, turn, large, sweep, x, y = tokens[i:i + 7]
                sweep = str(1 - int(sweep)) if flip else sweep
                turn = -float(turn) if flip else turn
                out.append(f"A{float(rx) * k:.1f},{float(ry) * k:.1f} {turn} {large} {sweep} {point(x, y)}")
                i += 7
            else:
                n = {"M": 1, "L": 1, "C": 3}[command]
                out.append(command + " ".join(point(tokens[i + 2 * j], tokens[i + 2 * j + 1]) for j in range(n)))
                i += 2 * n
        return " ".join(out)
    return [(path(p), fill, stroke, width * k) for p, fill, stroke, width in shapes]


def line(path, color=INK, width=2.0):
    return s(path, None, color, width)


def pole(path, color, width):
    return [line(path, INK, width + 3), line(path, color, width)]


# ---- Hintergrund ----

def scene(sky, far, near, snow=True):
    p = [s("M0,0 L200,0 L200,162 L0,162 Z", sky, None),
         s("M0,96 L26,62 L46,84 L78,36 L108,80 L140,50 L164,78 L184,58 L200,74 L200,162 L0,162 Z", far, None)]
    if snow:
        p.append(s("M78,36 L64,57 L73,54 L79,62 L86,53 L94,59 Z M140,50 L129,60 L137,59 L143,66 L152,64 Z M184,58 L176,66 L184,66 L192,66 Z", WHITE, None))
    return p + [s("M0,118 C40,102 70,116 104,110 C140,102 170,112 200,104 L200,162 L0,162 Z", near, None)]


def tree(x, y, crown, dots=None, k=1.0):
    p = [line("M0,40 L0,8 M0,22 L10,10 M0,26 L-10,14", BROWN, 5), s("M-22,6 C-30,-10 -14,-26 0,-24 C16,-28 30,-10 22,6 C14,16 -12,16 -22,6 Z", crown, None)]
    if dots:
        p += [s(ell(a, b, 3), dots, None) for a, b in ((-14, -6), (-4, -16), (8, -12), (15, -2), (2, -2), (-8, 6), (9, 8))]
    return move(p, x, y, k)


# ---- Kopf und Körper, Mitte bei x = 0, Kinn bei y = 88 ----

def head(hair, beard="", eyes=INK, old=False, woman=False, brow=2.6, smile=False):
    p = [s("M-12,76 L-13,100 L13,100 L12,76 Z", SKIN), s("M-12,84 C-5,92 6,92 12,84 L12,90 C5,97 -5,97 -12,90 Z", SHADE, None),
         s("M-23,46 C-23,28 23,28 23,46 L22,62 C20,78 9,89 0,89 C-9,89 -20,78 -22,62 Z", SKIN),
         s("M10,34 C22,38 22,46 21,62 C19,76 11,86 3,88 C14,76 16,56 10,34 Z", "#22A0501E", None),
         s(ell(-13, 68, 4.5, 3.5), "#80E98B78", None), s(ell(13, 68, 4.5, 3.5), "#80E98B78", None)]
    if beard == "full":
        p += [s("M-22,58 C-19,66 -14,67 -9,68 L9,68 C14,67 19,66 22,58 C25,82 15,104 1,112 C-14,104 -25,82 -22,58 Z", hair),
              line("M-12,84 C-10,92 -7,98 -3,103 M12,84 C10,92 8,97 5,102 M0,88 L0,104", "#50000000", 1.6)]
    if beard == "point":
        p.append(s("M-7,79 C-3,82 3,82 7,79 C7,90 3,98 0,102 C-3,98 -7,90 -7,79 Z", hair))
    p += [s("M-16,56 C-13,51.5 -6,51.5 -4,56 C-7,59.5 -13,59.5 -16,56 Z", WHITE, INK, 1.4), s("M16,56 C13,51.5 6,51.5 4,56 C7,59.5 13,59.5 16,56 Z", WHITE, INK, 1.4),
          s(ell(-9.5, 55.8, 2.7), eyes, None), s(ell(10.5, 55.8, 2.7), eyes, None),
          line("M-17,48 C-14,45 -8,45 -4,48 M17,48 C14,45 8,45 4,48", GREY if old else hair if not woman else BROWN, brow),
          line("M1,55 C1,61 -4,65 -3,67 C-1,69 2,69 4,67", "#9C5A34", 1.8)]
    if beard in ("full", "point", "moustache"):
        p.append(s("M0,71 C-6,67 -13,70 -18,77 C-10,79 -4,78 0,74 C4,78 10,79 18,77 C13,70 6,67 0,71 Z", hair, INK, 1.6))
        if beard != "moustache":
            p.append(line("M-4,79 C-1,81 2,81 5,79", DARKRED, 2.4))
    if smile and beard in ("", "moustache"):
        p.append(s("M-10,75.5 C-4,78 4,78 10,75.5 C7,84.5 -7,84.5 -10,75.5 Z", WHITE, DARKRED if woman else "#8A3B2A", 2.2))
    elif beard in ("", "moustache"):
        p.append(s("M-7,78 C-3,76 3,76 7,78 C3,82.5 -3,82.5 -7,78 Z", RED if woman else "#C4705C", DARKRED, 1.2))
    if old:
        p.append(line("M-20,63 L-16,65 M20,63 L16,65 M-8,40 C-3,38 3,38 8,40", "#A9714C", 1.3))
    return p


def coat(color, trim=GOLD, width=66):
    """Schultern und Brust; darüber kommen Kragen und Beiwerk."""
    w = width
    return [s(f"M{-w},166 C{-w},128 {-w + 16},108 -18,98 L18,98 C{w - 16},108 {w},128 {w},166 Z", color),
            s(f"M18,98 C{w - 16},108 {w},128 {w},166 L{w - 26},166 C{w - 22},136 {w - 34},114 18,98 Z", SHADE, None),
            line(f"M{-w + 24},166 C{-w + 24},146 {-w + 20},134 {-w + 15},126 M{w - 24},166 C{w - 24},146 {w - 20},134 {w - 15},126", INK, 1.8),
            line(f"M{-w + 5},141 C{-w + 12},137 {-w + 19},137 {-w + 24},140 M{w - 5},141 C{w - 12},137 {w - 19},137 {w - 24},140", trim, 4)]


def ruff():
    return [s("M-26,96 C-30,88 -22,86 -18,90 C-14,84 -6,86 -5,91 C-2,86 4,86 6,91 C9,85 17,85 19,90 C24,86 30,89 26,97 C28,104 20,107 16,103 "
              "C12,109 5,108 2,104 C-2,109 -9,108 -12,103 C-17,108 -27,104 -26,96 Z", WHITE, INK, 2),
            line("M-17,92 L-14,101 M-5,93 L-4,103 M6,93 L6,103 M18,92 L16,101", GREY, 1.5)]


def buttons(color=GOLD):
    return [line("M0,108 L0,166", INK, 1.6)] + [s(ell(0, y, 3), color, INK, 1.4) for y in (116, 130, 144)]


def fist(x, y):
    return [s(ell(x, y, 9.5, 8.5), SKIN, INK, 2), line(f"M{x - 5},{y - 3} L{x + 5},{y - 3} M{x - 5},{y + 1.5} L{x + 5},{y + 1.5}", "#9C5A34", 1.4)]


def feather(x, y, color, k=1.0, flip=False):
    return move([s("M0,0 C4,-16 18,-30 40,-28 C36,-24 38,-21 33,-19 C34,-15 28,-15 26,-12 C24,-7 18,-8 15,-5 C10,-1 5,0 0,0 Z", color, INK, 1.8),
                 line("M0,0 C10,-12 22,-22 37,-26", INK, 1.2)], x, y, k, flip)


def hair_back(color, bottom=84, w=27):
    return s(f"M{-w + 2},42 C{-w - 5},{bottom - 24} {-w - 3},{bottom - 6} {-w + 5},{bottom + 4} C-12,{bottom + 8} 12,{bottom + 8} {w - 5},{bottom + 4} "
             f"C{w + 3},{bottom - 6} {w + 5},{bottom - 24} {w - 2},42 C{w - 8},22 {-w + 8},22 {-w + 2},42 Z", color)


# ---- Könige zu Pferd ----

def horse(color, mane, bridle):
    """Hals und Kopf, nach rechts blickend."""
    return [s("M96,166 C92,132 100,104 126,88 L132,74 L139,86 C156,90 170,104 188,120 C194,126 192,136 184,137 C176,140 168,136 161,132 C152,130 146,132 144,140 "
              "C142,150 146,158 150,166 Z", color),
            s("M126,88 C110,92 90,112 88,140 C84,146 86,158 82,166 L104,166 C100,150 104,146 102,138 C108,136 106,126 110,122 C114,120 112,110 120,106 C124,102 124,96 130,92 Z", mane, INK, 2),
            s(ell(146, 101, 3), INK, None), s(ell(185, 126, 2), INK, None), line("M176,136 C180,133 184,133 188,133", INK, 1.6),
            line("M136,90 C134,104 138,120 146,131 M164,104 C158,112 158,124 161,132 M138,102 L161,115", INK, 5.5),
            line("M136,90 C134,104 138,120 146,131 M164,104 C158,112 158,124 161,132 M138,102 L161,115", bridle, 3),
            line("M160,124 C146,150 120,152 96,146", LEATHER, 3.5), s(ell(161, 121, 3.5), GOLD, INK, 1.4)]


def crown(jewel):
    return [s("M-26,42 L-31,12 L-15,26 L0,4 L15,26 L31,12 L26,42 C12,35 -12,35 -26,42 Z", GOLD), s("M8,37 L15,26 L31,12 L26,42 Z", SHADE, None),
            s("M-26,42 C-12,34 12,34 26,42 L27,34 C12,27 -12,27 -27,34 Z", jewel, INK, 1.8),
            *[s(ell(x, y, 3.6), WHITE, INK, 1.6) for x, y in ((-31, 11), (0, 4), (31, 11))],
            *[s(ell(x, y, 2.4), GOLD, INK, 1) for x, y in ((-14, 34), (0, 32.5), (14, 34))]]


def king_german(robe, jewel, hair, coat_of_horse, mane, old, sky, near):
    ermine = [s("M-44,120 C-38,98 -14,92 0,104 C14,92 38,98 44,120 C28,132 12,130 0,122 C-12,130 -28,132 -44,120 Z", WHITE)]
    ermine += [s(f"M{x},{y} L{x + 2.4},{y + 7} L{x - 2.4},{y + 7} Z", INK, None) for x, y in ((-34, 112), (-22, 107), (-12, 115), (12, 115), (22, 107), (34, 112), (0, 109))]
    rider = [hair_back(hair, 92), *coat(robe, GOLD), *ermine, *head(hair, "full", old=old), *crown(jewel)]
    sceptre = pole("M34,150 L20,96", GOLD, 4) + [s(ell(18, 88, 7), GOLD), s("M18,70 L22,78 L18,84 L14,78 Z", jewel, INK, 1.6)]
    return scene(sky, "#C9D6E2", near) + move(rider, 98, 0) + horse(coat_of_horse, mane, jewel) + move(sceptre + fist(31, 140), 30, 4)


# ---- Ober ----

def tell():
    bow = [*pole("M0,74 L0,150", LEATHER, 7), s("M-34,70 C-22,46 22,46 34,70 C20,60 -20,60 -34,70 Z", STEEL), line("M-33,70 L0,92 L33,70", INK, 1.6),
           line("M0,40 L0,92", INK, 4), line("M0,42 L0,92", STRAW, 2), s("M0,32 L5,44 L-5,44 Z", STEEL, INK, 1.6)]
    man = [hair_back("#5A3418", 86), *coat("#8B5E34", GREEN), s("M-18,98 L-34,166 L34,166 L18,98 L0,118 Z", PALE), line("M-10,122 L10,130 M10,122 L-10,130 M-11,136 L11,144 M11,136 L-11,144", RED, 2.4),
           s("M-22,96 L0,118 L22,96 L28,104 L2,128 L-28,104 Z", GREEN), *head("#5A3418", "full"),
           s("M-46,44 C-30,28 30,26 48,40 C32,50 -28,52 -46,44 Z", GREEN), s("M-24,38 C-22,14 -8,10 2,12 C18,10 24,22 25,37 C10,32 -10,32 -24,38 Z", GREEN),
           s("M-25,39 C-10,32 12,32 25,38 L25,32 C10,26 -10,26 -24,33 Z", RED, INK, 1.6), *feather(20, 34, WHITE, 1.0), *feather(18, 32, RED, .8)]
    return scene("#DCEBF5", "#B9CAD9", "#A9C48B") + move(man, 112, 4) + move(bow, 174, 22, .85) + fist(174, 136)


def rudenz():
    sword = [*pole("M0,12 L0,112", STEEL, 6), line("M0,18 L0,108", WHITE, 1.4), *pole("M-15,114 L15,114", GOLD, 5), *pole("M0,118 L0,138", LEATHER, 6), s(ell(0, 144, 5), GOLD)]
    man = [hair_back("#C98B2B", 92, 29), *coat(BLUE, GOLD), s("M-40,112 L-28,108 L-16,166 L-34,166 Z M40,112 L28,108 L16,166 L34,166 Z", GOLD, INK, 1.8), *buttons(),
           *ruff(), *head("#C98B2B", eyes=BLUE), s("M-24,48 C-20,36 -8,34 0,40 C8,34 20,36 24,48 C26,32 14,26 0,26 C-14,26 -26,32 -24,48 Z", "#C98B2B", INK, 1.8),
           s("M-42,34 C-40,12 -8,6 14,10 C36,10 44,24 38,36 C18,26 -22,26 -42,34 Z", "#7A1F3D"), line("M-38,33 C-18,25 18,25 36,34", GOLD, 4),
           *feather(-20, 26, WHITE, 1.1, True), *feather(-12, 24, "#F3C9D3", .95, True)]
    return scene("#E6F0E3", "#BFD0C2", "#9DBF7C") + move(man, 114, 2) + move(sword, 176, 4) + fist(176, 130)


def gessler():
    hat = [*pole("M0,46 L0,166", LEATHER, 5), s("M-26,44 C-14,34 14,34 26,44 C14,52 -14,52 -26,44 Z", NIGHT), s("M-14,40 C-14,18 14,18 14,40 C6,44 -6,44 -14,40 Z", NIGHT),
           line("M-14,38 C-6,42 6,42 14,38", GOLD, 3.5), *feather(8, 26, RED, .7), *feather(4, 24, GOLD, .55)]
    man = [hair_back("#1E1A1A", 84), *coat(DARKRED, GOLD), s("M-52,120 C-34,104 -20,104 -16,108 L-10,166 L-46,166 Z M52,120 C34,104 20,104 16,108 L10,166 L46,166 Z", STEEL),
           line("M-42,130 L-14,128 M-42,146 L-12,146 M42,130 L14,128 M42,146 L12,146", INK, 1.8), line("M-20,106 C-10,130 10,130 20,106", GOLD, 5), s(ell(0, 128, 8), GOLD), s(ell(0, 128, 4), RED, INK, 1.4),
           *ruff(), *head("#1E1A1A", "point", brow=4), s("M-46,40 C-34,24 34,22 48,38 C30,46 -28,48 -46,40 Z", NIGHT), s("M-25,36 C-26,12 -10,6 4,8 C20,6 28,18 26,35 C10,29 -10,29 -25,36 Z", NIGHT),
           s("M-25,36 C-10,29 10,29 26,35 L26,28 C10,22 -10,22 -26,29 Z", GOLD, INK, 1.6), *feather(-16, 28, RED, 1.15, True)]
    return scene("#F6E3D3", "#D3C2BF", "#B7B08A") + move(man, 110, 4) + move(hat, 177, 30, .8)


def stauffacher():
    halberd = [*pole("M0,20 L0,166", LEATHER, 5), s("M0,-2 L5,20 L0,34 L-5,20 Z", STEEL), s("M4,26 C18,16 26,30 22,46 C16,38 10,38 4,44 Z", STEEL), s("M-4,28 L-18,34 L-4,40 Z", STEEL)]
    man = [hair_back(SILVER, 90), *coat("#C9772B", GREEN), s("M-20,98 L-28,166 L-4,166 L0,112 Z M20,98 L28,166 L4,166 L0,112 Z", LEATHER, INK, 2), line("M0,112 L0,166", INK, 1.6),
           *head(SILVER, "full", old=True),
           s("M-50,42 C-38,24 -18,30 0,28 C18,30 38,22 50,40 C32,50 -30,52 -50,42 Z", LEATHER), s("M-25,35 C-24,14 -12,10 0,14 C12,10 24,14 25,34 C10,29 -10,29 -25,35 Z", LEATHER),
           line("M-25,33 C-10,27 10,27 25,32", GOLD, 4), *feather(16, 30, GREEN, .9)]
    return scene("#FBF0D2", "#D6CDB8", "#C8BF7A") + move(man, 112, 4) + move(halberd, 174, 6) + fist(174, 130)


# ---- Unter ----

def kuoni():
    crook = pole("M0,166 L0,34 C0,14 24,14 22,32 C21,40 12,40 12,34", LEATHER, 5)
    lamb = [s("M-22,20 C-34,16 -34,2 -24,0 C-24,-10 -10,-14 -4,-8 C4,-16 18,-12 18,-2 C28,0 28,14 20,18 C10,28 -12,28 -22,20 Z", "#FBF8EF"), line("M-18,6 C-14,2 -10,6 -8,10 M0,2 C4,-2 8,2 10,6 M-6,16 C-2,12 4,14 6,18", GREY, 1.6),
            s("M16,-8 C22,-16 36,-12 37,-2 C38,6 30,12 24,10 C16,8 12,0 16,-8 Z", "#EADFCB"), s("M18,-8 C10,-10 6,-4 8,0 C13,2 17,-2 18,-8 Z", "#D8C7AB", INK, 1.6), s(ell(28, -3, 1.8), INK, None), line("M33,4 L36,3", INK, 1.6)]
    man = [hair_back("#A8692B", 80), *coat(PALE, RED), s("M-22,98 L-46,112 L-38,166 L-12,166 Z M22,98 L46,112 L38,166 L12,166 Z", RED), *buttons(LEATHER), s("M-18,96 L0,112 L18,96 L22,103 L0,121 L-22,103 Z", WHITE, INK, 1.8),
           *head("#A8692B"), s("M-23,46 C-20,36 20,36 23,46 C26,32 14,28 0,28 C-14,28 -26,32 -23,46 Z", "#A8692B", INK, 1.6),
           s("M-52,40 C-36,26 36,26 52,40 C34,48 -34,48 -52,40 Z", STRAW), s("M-23,35 C-22,12 22,12 23,35 C8,30 -8,30 -23,35 Z", STRAW), line("M-23,33 C-8,27 8,27 23,33", RED, 4.5),
           line("M-40,39 L-30,36 M40,39 L30,36 M-12,20 L-6,24 M12,20 L6,24 M0,16 L0,22", "#B78A32", 1.5)]
    return scene("#DDF0F6", "#BCD2DA", "#8FBF6B") + move(man, 112, 4) + move(lamb, 122, 140, .95) + move(crook, 170, 6) + fist(170, 118)


def reding():
    scroll = [s("M-22,-30 L18,-34 L22,30 L-18,34 Z", "#FFF6DD"), line("M-14,-18 L12,-21 M-13,-8 L13,-11 M-12,2 L14,-1 M-11,12 L8,10", "#8A7A58", 2), s("M-26,-30 C-26,-38 18,-42 22,-36 C22,-28 -20,-22 -26,-30 Z", "#EBDDB6", INK, 2),
              s("M-22,34 C-22,26 22,22 26,28 C26,36 -16,42 -22,34 Z", "#EBDDB6", INK, 2), s(ell(12, 20, 5.5), RED, DARKRED, 1.6)]
    man = [hair_back("#9A9A98", 90, 29), *coat(NIGHT, GOLD), s("M-26,97 L-44,166 L-20,166 L-6,110 Z M26,97 L44,166 L20,166 L6,110 Z", "#8A5A2B"), line("M-24,104 L-34,150 M24,104 L34,150", "#C79A62", 2.5), *buttons(),
           line("M-24,104 C-16,132 16,132 24,104", GOLD, 4), s(ell(0, 126, 7), GOLD), *head("#9A9A98", "moustache", old=True),
           s("M-34,40 C-38,18 -20,8 0,10 C20,8 38,18 34,40 C20,30 -20,30 -34,40 Z", DARKRED), s("M-32,42 C-14,30 14,30 32,42 L33,34 C14,22 -14,22 -33,34 Z", "#8A5A2B"), s(ell(0, 9, 4), GOLD)]
    return scene("#FAECC8", "#DCCFAE", "#CDB86E") + move(man, 108, 4) + move(scroll, 170, 104) + fist(158, 136)


def fuerst():
    staff = [*pole("M0,60 L0,166", LEATHER, 6), s("M-10,60 L-7,44 L7,44 L10,60 Z", STEEL), s("M0,8 C14,22 13,36 6,45 L-6,45 C-14,36 -10,28 -5,24 C-4,28 -2,30 0,30 C2,24 2,16 0,8 Z", "#F28C28", RED, 2),
             s("M1,26 C6,34 5,40 2,44 L-3,44 C-6,38 -2,34 1,26 Z", "#FFE27A", None)]
    man = [hair_back(WHITE, 92), *coat(DARKGREEN, GOLD), s("M-24,96 C-40,104 -48,122 -48,166 L-26,166 C-26,140 -20,122 -8,110 Z M24,96 C40,104 48,122 48,166 L26,166 C26,140 20,122 8,110 Z", "#C9B79C"),
           line("M-34,118 L-30,122 M-40,136 L-34,138 M-38,152 L-32,152 M34,118 L30,122 M40,136 L34,138 M38,152 L32,152", "#8C7758", 2), *buttons(), *head(SILVER, "full", old=True),
           s("M-29,40 C-30,12 -8,4 4,8 C26,6 32,22 29,40 C12,32 -12,32 -29,40 Z", GREEN), s("M-32,42 C-14,30 14,30 32,42 C34,34 32,30 28,29 C10,22 -10,22 -28,29 C-32,30 -34,34 -32,42 Z", "#C9B79C")]
    return scene("#DDE8D6", "#B4C6B0", "#8DB06A") + move(man, 112, 4) + move(staff, 174, 4) + fist(174, 126)


def harras():
    lance = [*pole("M0,24 L0,166", LEATHER, 5), s("M0,-4 L6,16 L0,28 L-6,16 Z", STEEL), s("M-3,30 C-20,24 -26,40 -44,32 L-34,46 L-42,58 C-26,64 -18,50 -3,56 Z", RED), s("M-3,40 C-18,34 -24,48 -38,43 L-36,49 C-24,54 -16,42 -3,47 Z", GOLD, None)]
    man = [hair_back("#6B3E1C", 82), *coat("#3F5E8C", RED), s("M-34,106 C-20,98 20,98 34,106 L30,166 L-30,166 Z", STEEL), s("M8,100 C20,100 28,103 34,106 L30,166 L16,166 C22,140 18,116 8,100 Z", SHADE, None),
           line("M0,104 L0,166 M-31,130 C-16,136 16,136 31,130 M-30,148 C-16,154 16,154 30,148", INK, 1.8), s("M-62,128 C-60,108 -44,100 -30,104 C-32,118 -44,128 -62,128 Z M62,128 C60,108 44,100 30,104 C32,118 44,128 62,128 Z", STEEL),
           s("M-22,94 C-10,104 10,104 22,94 L24,102 C10,112 -10,112 -24,102 Z", RED, INK, 2), *head("#6B3E1C", "point"),
           s("M-27,46 C-32,14 -12,6 0,6 C12,6 32,14 27,46 C22,34 -22,34 -27,46 Z", STEEL), s("M8,8 C24,12 31,22 27,46 C24,40 20,38 14,37 C18,28 16,16 8,8 Z", SHADE, None),
           line("M-26,38 C-12,30 12,30 26,38", GOLD, 3.5), line("M0,7 L0,32", INK, 2), s("M-3,8 C-12,-6 -34,-4 -40,10 C-30,8 -28,14 -20,12 C-14,16 -8,12 -3,8 Z", RED, INK, 2)]
    return scene("#E2E7EE", "#BCC6D2", "#A7A98C") + move(man, 108, 4) + move(lance, 172, 6) + fist(172, 126)


# ---- Asse: die vier Jahreszeiten ----

def spring():
    blossoms = lambda points, color: [x for a, b in points for x in
                                      [s(ell(a + dx, b + dy, 4), color, INK, 1) for dx, dy in ((0, -5), (5, -1), (3, 5), (-3, 5), (-5, -1))] + [s(ell(a, b, 2.8), GOLD, INK, .8)]]
    basket = [s("M-30,0 L30,0 L22,26 L-22,26 Z", STRAW), line("M-27,9 L27,9 M-25,18 L25,18 M-14,0 L-11,26 M0,0 L0,26 M14,0 L11,26", LEATHER, 1.6), line("M-27,0 C-24,-44 24,-44 27,0", INK, 5), line("M-27,0 C-24,-44 24,-44 27,0", STRAW, 2.6),
              *blossoms(((-19, -4), (0, -9), (18, -4)), "#F48FB1"), *blossoms(((-9, -1), (10, 0)), WHITE)]
    girl = [hair_back("#E0B04A", 104, 28), *coat("#F2A7BC", WHITE, 58), s("M-26,100 C-14,120 14,120 26,100 L18,97 C8,106 -8,106 -18,97 Z", WHITE, INK, 1.8), s("M-22,128 L22,128 L30,166 L-30,166 Z", GREEN),
            line("M-10,132 L10,140 M10,132 L-10,140 M-11,146 L11,154 M11,146 L-11,154", WHITE, 2), *head("#E0B04A", woman=True, eyes=BLUE),
            s("M-24,54 C-22,38 -10,34 0,38 C10,34 22,38 24,54 C28,34 14,24 0,24 C-14,24 -28,34 -24,54 Z", "#E0B04A", INK, 1.8), line("M-26,36 C-14,24 14,24 26,36", GREEN, 5),
            *blossoms(((-23, 33), (-9, 25), (9, 25), (23, 33)), "#F06292")]
    return scene("#DFF3FB", "#CFE3EA", "#A5D07E", False) + tree(174, 66, "#F8C6D6", WHITE, 1.25) + tree(72, 78, "#F8C6D6", WHITE, .9) + move(girl, 112, 4) + move(basket, 158, 130, .95) + fist(158, 95)


def summer():
    ear = lambda x, y, k: move([line("M0,70 L0,0", "#B78A32", 2.4), *[s(f"M0,{b} C{c * 9},{b - 3} {c * 9},{b - 12} {c * 2},{b - 13} C0,{b - 8} 0,{b - 4} 0,{b} Z", STRAW, "#9A6B1E", 1) for b in (30, 21, 12, 3) for c in (-1, 1)]], x, y, k)
    sheaf = [q for i, (x, y) in enumerate(((-20, 8), (20, 8), (-11, 0), (11, 0), (0, -5))) for q in ear(x, y, 1)] + [s("M-24,58 C-10,64 10,64 24,58 L22,70 C8,76 -8,76 -22,70 Z", RED, INK, 2)]
    sickle = [s("M0,0 C-34,-6 -44,-44 -14,-60 C-32,-38 -20,-16 4,-10 Z", STEEL), *pole("M3,-3 L10,20", LEATHER, 6)]
    man = [hair_back("#7A4A1E", 80), *coat(WHITE, BLUE, 60), s("M-22,99 L-30,166 L-14,166 L-10,103 Z M22,99 L30,166 L14,166 L10,103 Z", BLUE), s("M-18,96 L0,108 L18,96 L20,104 L4,114 L8,128 L-2,116 L-20,104 Z", RED, INK, 1.8), *head("#7A4A1E"),
           s("M-23,48 C-20,38 20,38 23,48 C26,34 14,30 0,30 C-14,30 -26,34 -23,48 Z", "#7A4A1E", INK, 1.6),
           s("M-56,42 C-38,24 38,24 56,42 C36,50 -36,50 -56,42 Z", STRAW), s("M-24,36 C-22,10 22,10 24,36 C8,31 -8,31 -24,36 Z", STRAW), line("M-24,34 C-8,28 8,28 24,34", BLUE, 4.5),
           line("M-44,41 L-32,37 M44,41 L32,37 M-10,20 L-5,25 M10,20 L5,25", "#B78A32", 1.6)]
    sun = [s(ell(178, 26, 13), "#FFD54F", "#F2A51D", 2), line("M178,4 L178,8 M160,14 L163,16 M196,14 L193,16 M156,30 L160,30 M164,44 L167,41 M192,44 L189,41 M178,48 L178,45", "#F2A51D", 2.5)]
    return scene("#CDEBFA", "#CFE0C2", "#EBCB6B", False) + sun + move(man, 108, 4) + move(sheaf, 164, 84, .95) + move(sickle, 80, 150, .75) + fist(164, 146)


def autumn():
    grape = lambda x, y: [s(ell(x + a, y + b, 5), "#6A3D8F", "#3E1F59", 1.4) for a, b in ((-9, 0), (0, 0), (9, 0), (-5, 8), (4, 8), (0, 16))] + [s(ell(x + a - 1.5, y + b - 1.5, 1.4), "#C9A7E3", None) for a, b in ((-9, 0), (0, 0), (9, 0), (-5, 8), (4, 8), (0, 16))]
    leaf = lambda x, y, c: [s(f"M{x},{y + 9} L{x - 9},{y + 5} L{x - 6},{y - 1} L{x - 10},{y - 6} L{x - 3},{y - 6} L{x},{y - 12} L{x + 3},{y - 6} L{x + 10},{y - 6} L{x + 6},{y - 1} L{x + 9},{y + 5} Z", c, INK, 1.2)]
    goblet = [s("M-13,0 L13,0 C14,18 6,26 0,26 C-6,26 -14,18 -13,0 Z", GOLD), s("M-13,0 C-6,-4 6,-4 13,0 C6,4 -6,4 -13,0 Z", DARKRED, INK, 1.8), line("M0,26 L0,38", INK, 6), line("M0,26 L0,38", GOLD, 3), s("M-10,38 L10,38 L12,43 L-12,43 Z", GOLD, INK, 1.8)]
    man = [hair_back("#8A3E1C", 86), *coat("#A5522A", GOLD), s("M-20,98 L-32,166 L32,166 L20,98 L0,114 Z", PALE), s("M-34,136 L34,136 L38,166 L-38,166 Z", GREEN), line("M0,116 L0,134", INK, 1.5), s("M-20,96 L0,112 L20,96 L24,103 L0,121 L-24,103 Z", DARKRED, INK, 2),
           *head("#8A3E1C", "full"), s("M-26,44 C-30,22 -14,16 0,16 C14,16 30,22 26,44 C14,34 -14,34 -26,44 Z", "#8A3E1C"),
           *[q for x, y, c in ((-24, 34, GREEN), (24, 34, "#C9772B"), (-11, 24, "#D9A02B"), (12, 24, GREEN), (0, 19, "#B5402A")) for q in leaf(x, y, c)], *grape(-28, 44), *grape(28, 44)]
    return scene("#FBE8CC", "#DCC7B0", "#C9A25B", False) + tree(176, 66, "#D98032", "#F2B51D", 1.2) + tree(70, 76, "#C0532B", "#E9A13B", .9) + move(man, 112, 4) + move(goblet, 170, 96, 1.05) + fist(170, 136) + [q for q in leaf(186, 118, "#D98032")]


def winter():
    bare = [line("M0,60 L0,0 M0,34 L20,12 M10,23 L10,8 M0,24 L-18,4 M-9,14 L-10,0 M0,8 L8,-8 M0,4 L-6,-10", "#6B5647", 4), line("M2,32 L20,10 M-1,22 L-18,2", WHITE, 1.8)]
    sticks = [q for x in (-12, 4, -4, 12) for q in pole(f"M{-26 + x / 3},{x} L{26 + x / 3},{x - 6}", "#8A6A4A" if x % 8 else LEATHER, 5)] + [line("M-10,-16 L-8,16 M10,-18 L12,14", STRAW, 3.5)]
    fur = [s("M-34,60 C-38,24 -18,8 0,8 C18,8 38,24 34,60 C36,80 30,98 20,106 C26,88 28,72 25,54 C22,34 -22,34 -25,54 C-28,72 -26,88 -20,106 C-30,98 -36,80 -34,60 Z", WHITE),
           line("M-30,50 L-27,52 M-31,66 L-27,66 M30,50 L27,52 M31,66 L27,66 M-16,20 L-14,25 M0,14 L0,20 M16,20 L14,25", GREY, 2)]
    man = [s("M-38,70 C-44,20 -20,0 4,0 C26,2 44,22 38,70 C40,92 30,110 0,112 C-30,110 -40,92 -38,70 Z", "#5E4B8B"), *coat("#5E4B8B", WHITE), s("M-9,110 L9,110 L12,166 L-12,166 Z", WHITE), line("M-5,122 L-2,125 M5,132 L2,135 M-5,144 L-2,147", GREY, 2),
           *head(WHITE, "full", old=True, eyes=BLUE), *fur]
    flakes = [s(ell(x, y, r), WHITE, None) for x, y, r in ((62, 30, 2.6), (76, 60, 2), (60, 92, 2.6), (150, 20, 2.4), (196, 40, 2.4), (166, 10, 2), (156, 60, 2.2), (190, 88, 2.6), (62, 130, 2.6), (72, 8, 2.2))]
    return scene("#BFD3E6", "#DCE8F2", "#F7FAFD", False) + move(bare, 180, 56, 1.1) + move(man, 112, 4) + flakes + move(sticks, 160, 140) + fist(150, 143)


# ---- Französisches Bild ----

def plain(robe):
    """Heller Grund mit Rauten in der Farbe des Gewands."""
    p = [s("M0,0 L200,0 L200,162 L0,162 Z", "#FFFBEF", None)]
    lines = " ".join(f"M{x},0 L{x + 162},162 M{x + 162},0 L{x},162" for x in range(-160, 201, 27))
    return p + [line(lines, "#1E" + robe[1:], 2)]


def king_french(robe, trim, hair):
    ermine = [s("M-44,120 C-38,98 -14,92 0,104 C14,92 38,98 44,120 C28,132 12,130 0,122 C-12,130 -28,132 -44,120 Z", WHITE)]
    ermine += [s(f"M{x},{y} L{x + 2.4},{y + 7} L{x - 2.4},{y + 7} Z", INK, None) for x, y in ((-34, 112), (-22, 107), (-12, 115), (12, 115), (22, 107), (34, 112), (0, 109))]
    man = [hair_back(hair, 92), *coat(robe, trim), s("M-12,104 L12,104 L18,166 L-18,166 Z", trim), *buttons(), *ermine, *head(hair, "full"), *crown(trim)]
    sceptre = [*pole("M0,44 L0,150", GOLD, 5), s(ell(0, 34, 9), GOLD), line("M0,13 L0,25 M-6,18 L6,18", INK, 6), line("M0,13 L0,25 M-6,18 L6,18", GOLD, 3)]
    return plain(robe) + move(man, 112, 4) + move(sceptre, 176, 4) + fist(176, 126)


def queen_french(robe, trim, hair):
    rose = [line("M0,54 C-2,36 -2,24 0,8", GREEN, 4.5), s("M0,38 C10,38 14,30 14,23 C6,24 0,30 0,38 Z", GREEN, INK, 1.6),
            *[s(ell(dx, dy, 8), RED, INK, 1.6) for dx, dy in ((0, -11), (10, -3), (6, 9), (-6, 9), (-10, -3))], s(ell(0, 0, 5.5), GOLD, INK, 1.6)]
    lady = [hair_back(hair, 112, 31), *coat(robe, trim, 60), s("M-24,100 C-14,122 14,122 24,100 L30,166 L-30,166 Z", trim), line("M-24,100 C-14,122 14,122 24,100", GOLD, 4.5), s(ell(0, 118, 6.5), RED), *buttons()[2:],
            *head(hair, woman=True), s("M-24,54 C-22,38 -10,34 0,38 C10,34 22,38 24,54 C28,34 14,24 0,24 C-14,24 -28,34 -24,54 Z", hair, INK, 1.8), *move(crown(robe), 0, -2, .92)]
    return plain(robe) + move(lady, 112, 4) + move(rose, 176, 72) + fist(176, 128)


def jack_french(robe, trim, hair):
    halberd = [*pole("M0,20 L0,166", LEATHER, 5), s("M0,-2 L5,20 L0,34 L-5,20 Z", STEEL), s("M4,26 C18,16 26,30 22,46 C16,38 10,38 4,44 Z", STEEL), s("M-4,28 L-18,34 L-4,40 Z", STEEL)]
    man = [hair_back(hair, 86, 29), *coat(robe, trim), s("M-40,112 L-28,108 L-16,166 L-34,166 Z M40,112 L28,108 L16,166 L34,166 Z", trim, INK, 1.8), *buttons(), *ruff(), *head(hair),
           s("M-24,48 C-20,36 -8,34 0,40 C8,34 20,36 24,48 C26,32 14,26 0,26 C-14,26 -26,32 -24,48 Z", hair, INK, 1.8),
           s("M-40,36 C-40,12 -8,6 14,10 C36,10 42,24 38,37 C18,27 -22,27 -40,36 Z", robe), line("M-37,34 C-18,26 18,26 36,35", trim, 5), *feather(-18, 26, WHITE, 1.1, True)]
    return plain(robe) + move(man, 112, 4) + move(halberd, 172, 6) + fist(172, 128)


# Je Farbe: Gewand, Besatz, Haar
FRENCH = {"heart": (RED, GOLD, "#C98B2B"), "diamond": ("#D9822B", BLUE, "#7A4A1E"), "spade": (BLUE, GOLD, "#3A2A1E"), "club": (GREEN, RED, "#8A5A2B")}

PICTURES = {
    "king-eichel": king_german("#2F5597", RED, "#4A2C17", "#8A5430", "#3A2313", False, "#E4ECF5", "#A9C48B"),
    "king-laub": king_german(DARKGREEN, GOLD, "#B9822E", "#F3F0E8", "#CFC8B8", False, "#E6F0E3", "#9DBF7C"),
    "king-herz": king_german("#B3202A", BLUE, "#9A9A98", "#3B3531", "#1E1A18", True, "#F8E6DC", "#C5BE92"),
    "king-schellen": king_german("#D08A1E", GREEN, "#7A3B1A", "#B9763F", "#F0DFB8", False, "#FBF0D2", "#C8BF7A"),
    "ober-eichel": tell(), "ober-laub": rudenz(), "ober-herz": gessler(), "ober-schellen": stauffacher(),
    "unter-eichel": harras(), "unter-laub": fuerst(), "unter-herz": kuoni(), "unter-schellen": reding(),
    "ace-eichel": winter(), "ace-laub": autumn(), "ace-herz": spring(), "ace-schellen": summer(),
    **{f"{name}-{suit}": draw(*look) for suit, look in FRENCH.items() for name, draw in (("king", king_french), ("queen", queen_french), ("jack", jack_french))},
}


# ---- Bilder der Mitspieler (120 × 120, in der Oberfläche rund ausgeschnitten) ----

def glasses(color=INK):
    return [s(ell(-10.5, 57, 8.6, 7.6), "#30FFFFFF", color, 2), s(ell(10.5, 57, 8.6, 7.6), "#30FFFFFF", color, 2),
            line("M-2,56 C-1,54.5 1,54.5 2,56 M-19,55 L-23,53 M19,55 L23,53", color, 2)]


def ears():
    return [s(ell(-23.5, 61, 4, 6.5), SKIN, INK, 2), s(ell(23.5, 61, 4, 6.5), SKIN, INK, 2)]


def short_hair(color):
    return [s("M-25,56 C-31,22 -14,14 2,15 C21,13 31,28 25,56 C24,47 21,41 15,37 C5,41 -8,40 -15,35 C-20,40 -23,47 -25,56 Z", color)]


def fringe(color):
    return [s("M-25,58 C-31,24 -12,15 1,16 C16,14 31,26 25,58 C23,47 17,40 6,33 C-2,41 -16,43 -21,45 C-23,48 -24,52 -25,58 Z", color)]


def side_hair(color):
    return [s("M-24,62 C-31,56 -30,42 -23,37 C-20,44 -21,54 -24,62 Z M24,62 C31,56 30,42 23,37 C20,44 21,54 24,62 Z", color)]


def curls(color):
    spots = ((-24, 66, 9), (-28, 52, 10), (-24, 37, 11), (-12, 25, 11), (4, 21, 11), (18, 28, 11), (27, 41, 10), (28, 56, 10), (24, 68, 8))
    return [s(ell(x, y, r), color, INK, 2) for x, y, r in spots]


def shirt(color, collar=WHITE):
    return coat(color, color) + [s("M-14,97 L0,112 L-9,122 L-22,102 Z M14,97 L0,112 L9,122 L22,102 Z", collar, INK, 2)]


def pullover(color, trim):
    return coat(color, color) + [s("M-19,97 C-9,110 9,110 19,97 L22,103 C10,119 -10,119 -22,103 Z", trim, INK, 2)]


def pearls():
    return [s(ell(x, y, 2.8), WHITE, INK, 1) for x, y in ((-14, 99), (-9, 104), (-3, 107), (4, 107), (10, 104), (15, 99))]


def alpine_hat(color, band):
    return [s("M-36,38 C-18,46 18,46 36,38 C32,31 25,31 20,31 C19,14 13,6 4,11 C-6,3 -18,12 -20,31 C-26,31 -32,32 -36,38 Z", color),
            s("M-20,31 C-8,36 8,36 20,31 L19,24 C8,29 -8,29 -19,24 Z", band, INK, 1.8)] + feather(15, 26, WHITE, 0.6)


def flat_cap(color):
    return [s("M-27,40 C-31,20 -12,12 4,14 C22,15 30,25 28,38 C16,32 -8,33 -27,40 Z", color),
            s("M-27,40 C-12,31 14,31 29,38 C33,42 26,44 20,42 C6,38 -10,39 -20,44 C-26,46 -30,44 -27,40 Z", color),
            line("M4,14 C6,20 6,26 4,32", SHADE, 2)]


def avatar(sky, *parts):
    return [s("M0,0 L120,0 L120,120 L0,120 Z", sky, None)] + move([x for p in parts for x in (p if isinstance(p, list) else [p])], 60, 4)


SNOW, ASH, CHESTNUT, BLOND, DARK, COPPER = "#ECEAE4", "#A7A9AC", "#6B3F22", "#E3BC63", "#33261E", "#B5562B"

AVATARS = {
    # Frauen
    "w1": avatar("#CFE6F5", curls(SNOW), pullover("#7E57A0", "#B79AD0"), head(SNOW, old=True, woman=True, smile=True), fringe(SNOW), glasses("#7A3E3E"), pearls()),
    "w2": avatar("#FBE3C8", hair_back(CHESTNUT, 92, 30), pullover(DARKRED, "#D96A6A"), head(CHESTNUT, woman=True, smile=True), fringe(CHESTNUT)),
    "w3": avatar("#DCEFD9", s(ell(0, 14, 12), ASH), ears(), shirt("#2F7F86"), head(ASH, old=True, woman=True, smile=True), short_hair(ASH), s(ell(-24, 70, 2.6), GOLD, INK, 1), s(ell(24, 70, 2.6), GOLD, INK, 1)),
    "w4": avatar("#E9DDF3", hair_back(BLOND, 104, 31), shirt(BLUE), head(BLOND, eyes=BLUE, woman=True, smile=True), fringe(BLOND)),
    "w5": avatar("#FFF0C2", curls(DARK), pullover("#D9822B", GOLD), head(DARK, woman=True, smile=True), fringe(DARK), glasses(INK)),
    # Männer
    "m1": avatar("#D9E8D2", ears(), side_hair(SNOW), shirt("#3E6B47"), head(SNOW, "moustache", old=True, smile=True), alpine_hat("#4C6B3A", DARKRED)),
    "m2": avatar("#CFE0F2", ears(), side_hair(ASH), shirt("#5E7FA8"), head(ASH, old=True, smile=True), side_hair(ASH), glasses(INK)),
    "m3": avatar("#F7E2CF", ears(), pullover("#35506E", "#8FA9C4"), head(CHESTNUT, "full", smile=True), short_hair(CHESTNUT)),
    "m4": avatar("#E4E6EA", ears(), shirt(DARKRED), head(ASH, "moustache", old=True, smile=True), side_hair(ASH), flat_cap("#6E6353")),
    "m5": avatar("#DDF0EE", ears(), pullover("#2E7D32", "#A5D6A7"), head(COPPER, smile=True), short_hair(COPPER)),
    # Ohne Gesicht: gilt für den Spieler selbst, bis er etwas auswählt.
    "n": [s("M0,0 L120,0 L120,120 L0,120 Z", "#E3EEF9", None), s(ell(60, 47, 22), BLUE, None), s("M16,124 C16,92 36,78 60,78 C84,78 104,92 104,124 Z", BLUE, None)],
}


def drawings():
    for name, shapes in SUITS.items():
        yield "suit-" + name, 100, 100, shapes
    for name, shapes in PICTURES.items():
        yield name, 200, 162, shapes
    for name, shapes in AVATARS.items():
        yield "avatar-" + name, 120, 120, shapes


def xaml():
    lines = ['<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"',
             '                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">',
             "    <!-- Eigene Zeichnungen. Erzeugt mit tools/make-cards.py, nicht von Hand ändern. -->"]
    for name, w, h, shapes in drawings():
        lines.append(f'    <DrawingGroup x:Key="card-{name}" ClipGeometry="M0,0 H{w} V{h} H0 Z">')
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
        svg = lambda c: "none" if not c else "#" + c[3:] + c[1:3] if len(c) == 9 else c
        art = "".join(f'<path d="{p}" fill="{svg(f)}" stroke="{svg(c)}" stroke-width="{t}" stroke-linecap="round" stroke-linejoin="round"/>'
                      for p, f, c, t in shapes)
        html += f'<svg viewBox="0 0 {w} {h}" width="{w * 0.95}" style="background:#fff;margin:4px;border:1px solid #000">{art}</svg>'
    return html


if __name__ == "__main__":
    target = pathlib.Path(__file__).parent.parent / "src/MyOldschoolMail.App/Cards.xaml"
    target.write_text(xaml(), encoding="utf-8")
    if len(sys.argv) > 1:
        pathlib.Path(sys.argv[1]).write_text(preview(), encoding="utf-8")
