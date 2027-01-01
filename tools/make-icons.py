#!/usr/bin/env python3
"""Erzeugt src/MyOldschoolMail.App/Icons.xaml aus Lucide-Symbolen (npm: lucide-static).

Aufruf: python3 tools/make-icons.py <Ordner lucide-static/icons>
Ein neues Symbol: Namen in NAMES ergänzen und das Skript noch einmal starten.
"""
import pathlib
import sys
import xml.etree.ElementTree as ET

NAMES = """
mail mail-open square-pen refresh-cw reply reply-all forward printer trash-2 inbox send file-pen shield-alert
notebook-tabs calendar-days settings search x arrow-left paperclip image archive-restore pencil plus user-plus check
chevron-left chevron-right triangle-alert info save folder-open hard-drive external-link circle-check undo-2 ban bug
grid-3x3 lightbulb eraser trophy download puzzle spade lock arrow-left-right
folder folders folder-input eye minus landmark shield-check
bold italic underline list a-large-small palette layers shuffle megaphone
""".split()

F = lambda e, k, d="0": float(e.get(k, d))
N = lambda v: f"{v:g}"


def circle(cx, cy, rx, ry):
    return (f"M{N(cx - rx)} {N(cy)}A{N(rx)} {N(ry)} 0 1 0 {N(cx + rx)} {N(cy)}"
            f"A{N(rx)} {N(ry)} 0 1 0 {N(cx - rx)} {N(cy)}Z")


def rect(e):
    x, y, w, h = F(e, "x"), F(e, "y"), F(e, "width"), F(e, "height")
    r = float(e.get("rx") or e.get("ry") or 0)
    if r == 0:
        return f"M{N(x)} {N(y)}h{N(w)}v{N(h)}h{N(-w)}Z"
    a = lambda dx, dy: f"a{N(r)} {N(r)} 0 0 1 {N(dx)} {N(dy)}"
    return (f"M{N(x + r)} {N(y)}h{N(w - 2 * r)}{a(r, r)}v{N(h - 2 * r)}{a(-r, r)}"
            f"h{N(2 * r - w)}{a(-r, -r)}v{N(2 * r - h)}{a(r, -r)}Z")


def data(e):
    tag = e.tag.split("}")[-1]
    if tag == "path":
        return e.get("d")
    if tag == "circle":
        return circle(F(e, "cx"), F(e, "cy"), F(e, "r"), F(e, "r"))
    if tag == "ellipse":
        return circle(F(e, "cx"), F(e, "cy"), F(e, "rx"), F(e, "ry"))
    if tag == "rect":
        return rect(e)
    if tag == "line":
        return f"M{e.get('x1')} {e.get('y1')}L{e.get('x2')} {e.get('y2')}"
    if tag in ("polyline", "polygon"):
        return "M" + e.get("points") + ("Z" if tag == "polygon" else "")
    raise SystemExit(f"unbekanntes Element {tag}")


def main():
    source = pathlib.Path(sys.argv[1])
    target = pathlib.Path(__file__).parent.parent / "src/MyOldschoolMail.App/Icons.xaml"
    lines = ['<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"',
             '                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">',
             "    <!-- Lucide (https://lucide.dev), Lizenz: docs/lucide-LICENSE.txt. Erzeugt mit tools/make-icons.py, nicht von Hand ändern. -->"]
    for name in sorted(NAMES):
        # Jeder Pfad beginnt neu; ein kleines m am Anfang wäre sonst relativ zum vorigen Pfad.
        parts = [data(e) for e in ET.parse(source / f"{name}.svg").getroot()]
        parts = ["M0 0" + p if p[0] == "m" else p for p in parts]
        lines.append(f'    <Geometry x:Key="icon-{name}">{" ".join(parts)}</Geometry>')
    lines.append("</ResourceDictionary>")
    target.write_text("\n".join(lines) + "\n", encoding="utf-8")


main()
