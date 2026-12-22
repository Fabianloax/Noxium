"""Generate the Noxium app icon: a simple blue rounded tile with a white asterisk mark.

Original artwork, drawn procedurally so every size stays crisp.
Outputs:
  Assets/noxium.ico        multi-size Windows icon (16..256)
  Assets/noxium_256.png    256 px master (title bar image)
  Assets/Web/img/noxium.png 64 px web mark (internal pages / favicon)
"""
from __future__ import annotations

import io
import math
import os
import sys

from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSETS = os.path.join(ROOT, "Assets")
WEB_IMG = os.path.join(ASSETS, "Web", "img")

TOP = (64, 132, 255)      # #4084FF  vivid blue, top
BOTTOM = (29, 86, 235)    # #1D56EB  deeper blue, bottom
HI = (255, 255, 255)


def rounded_mask(size: int, inset: float, radius: float) -> Image.Image:
    m = Image.new("L", (size, size), 0)
    d = ImageDraw.Draw(m)
    d.rounded_rectangle([inset, inset, size - inset - 1, size - inset - 1], radius=radius, fill=255)
    return m


def vertical_gradient(size: int, top, bottom) -> Image.Image:
    g = Image.new("RGB", (size, size))
    px = g.load()
    for y in range(size):
        t = y / max(1, size - 1)
        # soft ease so the lighter blue sits near the top third
        e = t ** 0.85
        c = tuple(int(round(top[i] + (bottom[i] - top[i]) * e)) for i in range(3))
        for x in range(size):
            px[x, y] = c
    return g


def render(size: int, ss: int = 4) -> Image.Image:
    """Render the icon at `size` px using `ss`x supersampling."""
    S = size * ss
    inset = 0.070 * S           # tile inset from the canvas edge
    radius = 0.255 * S          # corner radius
    mask = rounded_mask(S, inset, radius)

    # tile fill (clipped by the rounded mask)
    base = vertical_gradient(S, TOP, BOTTOM).convert("RGBA")

    # soft top highlight for a little depth (kept subtle, stays flat at small sizes)
    hi = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    hd = ImageDraw.Draw(hi)
    hd.ellipse([inset - 0.25 * S, inset - 0.62 * S, S - inset + 0.25 * S, 0.58 * S], fill=(255, 255, 255, 30))
    hi = hi.filter(ImageFilter.GaussianBlur(0.05 * S))
    base = Image.alpha_composite(base, Image.composite(hi, Image.new("RGBA", (S, S), (0, 0, 0, 0)), mask))

    # inner edge highlight
    edge = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ed = ImageDraw.Draw(edge)
    ed.rounded_rectangle([inset + 0.008 * S, inset + 0.008 * S, S - inset - 0.008 * S, S - inset - 0.008 * S],
                         radius=radius - 0.008 * S, outline=(255, 255, 255, 46), width=max(1, int(0.012 * S)))
    base = Image.alpha_composite(base, Image.composite(edge, Image.new("RGBA", (S, S), (0, 0, 0, 0)), mask))

    # asterisk: three rounded bars through the centre at 0deg, +60deg, -60deg from vertical
    mark = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    md = ImageDraw.Draw(mark)
    cx = cy = S / 2
    arm = 0.212 * S             # reach of each arm from centre
    thickness = max(2, int(round(0.098 * S)))
    r = thickness / 2
    for deg in (0, 60, 120):
        a = math.radians(deg)
        dx, dy = math.sin(a), math.cos(a)
        x1, y1 = cx - dx * arm, cy - dy * arm
        x2, y2 = cx + dx * arm, cy + dy * arm
        md.line([(x1, y1), (x2, y2)], fill=HI + (255,), width=thickness)
        for (x, y) in ((x1, y1), (x2, y2)):
            md.ellipse([x - r, y - r, x + r, y + r], fill=HI + (255,))
    md.ellipse([cx - r, cy - r, cx + r, cy + r], fill=HI + (255,))
    base = Image.alpha_composite(base, mark)

    out = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    out.paste(base, (0, 0), mask)
    return out.resize((size, size), Image.Resampling.LANCZOS)


def main() -> None:
    os.makedirs(ASSETS, exist_ok=True)
    os.makedirs(WEB_IMG, exist_ok=True)

    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    imgs = {}
    for s in sizes:
        ss = 4 if s <= 64 else 2
        imgs[s] = render(s, ss)

    # master png
    imgs[256].save(os.path.join(ASSETS, "noxium_256.png"))

    # windows ico with explicit frames (PIL picks the best of these on its own otherwise)
    ico_path = os.path.join(ASSETS, "noxium.ico")
    frames = [imgs[s] for s in sizes if s <= 256]
    frames[-1].save(ico_path, format="ICO", sizes=[(s, s) for s in sizes], append_images=frames[:-1])

    # web mark
    imgs[64].save(os.path.join(WEB_IMG, "noxium.png"))

    # preview sheet (for review only, not shipped)
    prev = Image.new("RGBA", (760, 300), (12, 14, 19, 255))
    x = 24
    for s in [16, 20, 24, 32, 48, 64, 128, 256]:
        prev.alpha_composite(imgs[s], (x, 22 + (256 - s)))
        x += s + 22
    # blue tile on light + dark strips at small sizes for legibility check
    prev.save(os.path.join(ROOT, "tools", "icon_preview.png"))
    print("wrote", ico_path)


if __name__ == "__main__":
    main()
