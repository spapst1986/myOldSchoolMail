#!/usr/bin/env python3
"""Erzeugt aus assets/logo.svg und assets/logo-klein.svg die Bilder, das Programmsymbol und die Bilder für den Microsoft Store.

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

# Für den Microsoft Store. Windows wählt nach dem Namen: „targetsize“ für Startmenü und Taskleiste, „scale“ für Kacheln.
# „unplated“ heißt ohne farbige Fläche dahinter.
store = root / "store/Bilder"
store.mkdir(parents=True, exist_ok=True)


def tile(name, size, part=1.0):
    inner = round(size * part)
    image = Image.new("RGBA", (size, size))
    image.paste(render("logo.svg" if inner >= 64 else "logo-klein.svg", inner), ((size - inner) // 2,) * 2)
    image.save(store / name)


for s in [16, 20, 24, 32, 40, 48, 64, 256]:
    tile(f"Symbol.targetsize-{s}.png", s)
    tile(f"Symbol.targetsize-{s}_altform-unplated.png", s)
    tile(f"Symbol.targetsize-{s}_altform-lightunplated.png", s)
for scale in [100, 200]:
    tile(f"Symbol.scale-{scale}.png", 44 * scale // 100)
    tile(f"Kachel.scale-{scale}.png", 150 * scale // 100, 0.66)
    tile(f"Logo.scale-{scale}.png", 50 * scale // 100)
