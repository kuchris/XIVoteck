"""Draws XIVoteck/images/icon.png (512x512): a gold target reticle locked on a voter.

Run: python tools/make_icon.py
Drawn at 4x and downscaled for smooth edges.
"""
import math
from pathlib import Path

from PIL import Image, ImageDraw

S = 2048
OUT = Path(__file__).resolve().parent.parent / "XIVoteck" / "images" / "icon.png"

NAVY_TOP = (34, 46, 78)
NAVY_BOTTOM = (16, 22, 40)
GOLD = (255, 205, 70)  # matches the starter name colour in the window
WHITE = (240, 243, 250)


def main():
    c = S / 2

    # Rounded-square background with a vertical gradient.
    grad = Image.new("RGBA", (S, S))
    gd = ImageDraw.Draw(grad)
    for y in range(S):
        t = y / (S - 1)
        gd.line([(0, y), (S, y)], fill=tuple(round(a + (b - a) * t) for a, b in zip(NAVY_TOP, NAVY_BOTTOM)) + (255,))
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, S - 1, S - 1], radius=int(0.22 * S), fill=255)
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    img.paste(grad, (0, 0), mask)

    r = 0.33 * S          # reticle ring radius (centre of stroke)
    w = int(0.05 * S)     # stroke width

    # Voter: head + shoulders, clipped to the inside of the ring so the shoulders end on it.
    person = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    pd = ImageDraw.Draw(person)
    pd.ellipse([c - 0.115 * S, c - 0.20 * S, c + 0.115 * S, c + 0.03 * S], fill=WHITE)
    pd.ellipse([c - 0.23 * S, c + 0.07 * S, c + 0.23 * S, c + 0.55 * S], fill=WHITE)
    clip = Image.new("L", (S, S), 0)
    inner = r - w / 2
    ImageDraw.Draw(clip).ellipse([c - inner, c - inner, c + inner, c + inner], fill=255)
    person.putalpha(Image.composite(person.getchannel("A"), Image.new("L", (S, S), 0), clip))
    img.alpha_composite(person)

    # Reticle: ring + four ticks crossing it.
    d = ImageDraw.Draw(img)
    d.ellipse([c - r - w / 2, c - r - w / 2, c + r + w / 2, c + r + w / 2], outline=GOLD, width=w)
    for ang in (0, 90, 180, 270):
        a = math.radians(ang)
        x0, y0 = c + math.cos(a) * (r - 0.07 * S), c + math.sin(a) * (r - 0.07 * S)
        x1, y1 = c + math.cos(a) * (r + 0.12 * S), c + math.sin(a) * (r + 0.12 * S)
        d.line([x0, y0, x1, y1], fill=GOLD, width=w)

    OUT.parent.mkdir(parents=True, exist_ok=True)
    img.resize((512, 512), Image.LANCZOS).save(OUT)
    print(OUT)


if __name__ == "__main__":
    main()
