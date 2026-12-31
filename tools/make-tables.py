#!/usr/bin/env python3
"""Rechnet die Tischflächen für das Schnapsen und schreibt sie nach src/MyOldschoolMail.App/Tables.

Aufruf: python3 tools/make-tables.py   (braucht numpy und Pillow)
Alles entsteht aus Zufallszahlen mit fester Startzahl; es gibt keine Fotos als Vorlage.
"""
import pathlib

import numpy as np
from PIL import Image

W, H = 1600, 1000
rng = np.random.default_rng(66)


def noise(cells_x, cells_y, w=W, h=H, octaves=5, gain=0.5):
    """Weiches Rauschen zwischen −1 und 1, mit jeder Stufe feiner."""
    total, weight, amount = np.zeros((h, w)), 0.0, 1.0
    for i in range(octaves):
        nx, ny = min(cells_x << i, w), min(cells_y << i, h)
        grid = rng.uniform(-1, 1, (ny + 2, nx + 2))
        x, y = np.linspace(0, nx, w, endpoint=False), np.linspace(0, ny, h, endpoint=False)
        ix, iy = x.astype(int), y.astype(int)
        fx, fy = x - ix, (y - iy)[:, None]
        fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
        top = grid[iy][:, ix] * (1 - fx) + grid[iy][:, ix + 1] * fx
        bottom = grid[iy + 1][:, ix] * (1 - fx) + grid[iy + 1][:, ix + 1] * fx
        total += (top * (1 - fy) + bottom * fy) * amount
        weight += amount
        amount *= gain
    return total / weight


def mix(a, b, t):
    t = np.clip(t, 0, 1)[..., None]
    return np.array(a) * (1 - t) + np.array(b) * t


def shade(strength):
    """Zum Rand hin dunkler, wie unter einer Lampe über dem Tisch."""
    y, x = np.mgrid[-1:1:H * 1j, -1:1:W * 1j]
    return (1 - strength * np.clip((x * x + y * y) / 2, 0, 1) ** 1.3)[..., None]


def felt():
    fibres = rng.normal(0, 1, (H, W))
    fibres = (fibres + np.roll(fibres, 1, 0) + np.roll(fibres, 1, 1) + np.roll(fibres, (1, 1), (0, 1))) / 2
    tone = 1 + 0.045 * fibres + 0.05 * noise(6, 4)
    return np.array([48, 118, 58]) * tone[..., None] * shade(0.42)


def wood():
    boards, height = 5, H // 5
    image = np.zeros((H, W, 3))
    for b in range(boards):
        y = np.linspace(0, 1, height)[:, None]
        x = np.linspace(0, 1, W)[None, :]
        wave = noise(3, 2, W, height, 3)
        rings = np.sin((y * 9 + wave * 2.6 + x * rng.uniform(-1, 1) + rng.uniform(0, 9)) * 6.28)
        grain = noise(14, 60, W, height, 3)
        board = mix((104, 62, 33), (138, 88, 50), 0.5 + 0.22 * rings + 0.75 * grain) * rng.uniform(0.9, 1.06)
        edge = np.clip(np.minimum(np.arange(height), height - 1 - np.arange(height)) / 3, 0.35, 1)[:, None, None]
        image[b * height:(b + 1) * height] = board * edge
    return image * shade(0.3)


def marble(base, cloud, vein, seeds):
    y, x = np.mgrid[0:1:H * 1j, 0:1.6:W * 1j]
    image = mix(base, cloud, 0.5 + 0.9 * noise(4, 3))
    for slope, width, strength in seeds:
        line = np.abs(np.sin((x * slope + y * 2.1 + 1.5 * noise(3, 2, octaves=6)) * 3.1))
        strength = strength * np.clip(0.55 + noise(5, 3), 0, 1)
        image = image + (np.array(vein) - image) * (np.exp(-line / width) * strength)[..., None]
    return image


def save(name, image, quality=82):
    folder = pathlib.Path(__file__).parent.parent / "src/MyOldschoolMail.App/Tables"
    folder.mkdir(exist_ok=True)
    Image.fromarray(np.clip(image, 0, 255).astype(np.uint8)).save(folder / f"{name}.jpg", quality=quality)


if __name__ == "__main__":
    save("filz", felt(), 72)
    save("holz", wood())
    save("marmor-hell", marble((236, 234, 230), (214, 213, 212), (140, 143, 150), ((1.3, 0.05, 0.8), (-1.8, 0.03, 0.6), (3.1, 0.02, 0.45))))
    save("marmor-dunkel", marble((38, 50, 47), (52, 68, 63), (176, 190, 180), ((1.3, 0.035, 0.6), (-1.8, 0.02, 0.5), (3.1, 0.015, 0.4))) * shade(0.2))
