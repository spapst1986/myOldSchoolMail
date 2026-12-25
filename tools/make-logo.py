#!/usr/bin/env python3
"""Erzeugt aus assets/logo.svg und assets/logo-klein.svg die Bilder und das Programmsymbol.

Aufruf: python3 tools/make-logo.py   (braucht cairosvg und Pillow)
Kleine Größen verwenden die vereinfachte Fassung, sonst verschwimmt der Rand der Briefmarke.
"""
import io
import pathlib

import cairosvg
from PIL import Image

root = pathlib.Path(__file__).resolve().parent.parent
assets = root / "assets"


def render(name, size):
    png = cairosvg.svg2png(url=str(assets / name), output_width=size, output_height=size)
    return Image.open(io.BytesIO(png)).convert("RGBA")


render("logo.svg", 512).save(assets / "logo.png")
sizes = [256, 128, 64, 48, 32, 24, 16]
images = [render("logo.svg" if s >= 64 else "logo-klein.svg", s) for s in sizes]
images[0].save(root / "src/MyOldschoolMail.App/app.ico", sizes=[(s, s) for s in sizes], append_images=images[1:])
render("logo.svg", 256).save(root / "src/MyOldschoolMail.App/logo.png")
