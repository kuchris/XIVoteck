"""Draws XIVoteck/images/icon.png (512x512): a ballot box with a magnifier revealing a voter.

Run: python tools/make_icon.py
Drawn at 4x and downscaled for smooth edges.
"""
import math
from pathlib import Path

from PIL import Image, ImageDraw

S = 2048
OUT = Path(__file__).resolve().parent.parent / "XIVoteck" / "images" / "icon.png"

NAVY_TOP = (36, 50, 82)
NAVY_BOTTOM = (16, 23, 41)
BOX = (226, 231, 241)
BOX_SHADE = (176, 185, 204)
SLOT = (22, 30, 52)
PAPER = (255, 255, 255)
GOLD = (255, 209, 77)  # matches the starter name colour in the window
LENS = (24, 34, 60, 235)


def p(x, y):
    return (x * S, y * S)


def rect(x0, y0, x1, y1):
    return [x0 * S, y0 * S, x1 * S, y1 * S]


def main():
    # Rounded-square background with a vertical gradient.
    grad = Image.new("RGBA", (S, S))
    gd = ImageDraw.Draw(grad)
    for y in range(S):
        t = y / (S - 1)
        c = tuple(round(a + (b - a) * t) for a, b in zip(NAVY_TOP, NAVY_BOTTOM))
        gd.line([(0, y), (S, y)], fill=c + (255,))
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, S - 1, S - 1], radius=int(0.22 * S), fill=255)
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    img.paste(grad, (0, 0), mask)
    d = ImageDraw.Draw(img)

    # Ballot paper going into the slot (drawn first; the box front covers its lower half).
    paper = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    pd = ImageDraw.Draw(paper)
    pd.rounded_rectangle(rect(0.33, 0.20, 0.55, 0.52), radius=int(0.02 * S), fill=PAPER)
    # Check mark on the paper.
    pd.line([p(0.375, 0.315), p(0.425, 0.365), p(0.51, 0.26)], fill=(46, 160, 90), width=int(0.032 * S), joint="curve")
    paper = paper.rotate(-8, center=p(0.44, 0.50), resample=Image.BICUBIC)
    img.alpha_composite(paper)
    d = ImageDraw.Draw(img)

    # Ballot box: lid, slot, body.
    d.rounded_rectangle(rect(0.16, 0.46, 0.72, 0.54), radius=int(0.025 * S), fill=BOX_SHADE)
    d.rounded_rectangle(rect(0.28, 0.485, 0.60, 0.515), radius=int(0.015 * S), fill=SLOT)
    d.rounded_rectangle(rect(0.19, 0.53, 0.69, 0.84), radius=int(0.035 * S), fill=BOX)
    # Front label band.
    d.rounded_rectangle(rect(0.27, 0.63, 0.61, 0.70), radius=int(0.02 * S), fill=BOX_SHADE)

    # Magnifier: handle, lens, ring, voter silhouette.
    cx, cy, r = 0.665, 0.455, 0.175
    a = math.radians(45)
    hx0, hy0 = cx + (r + 0.01) * math.cos(a), cy + (r + 0.01) * math.sin(a)
    d.line([p(hx0, hy0), p(0.865, 0.855)], fill=GOLD, width=int(0.075 * S))
    d.ellipse(rect(0.865 - 0.0375, 0.855 - 0.0375, 0.865 + 0.0375, 0.855 + 0.0375), fill=GOLD)

    lens = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ld = ImageDraw.Draw(lens)
    ld.ellipse(rect(cx - r, cy - r, cx + r, cy + r), fill=LENS)
    # Voter: head + shoulders, clipped to the lens.
    person = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    pdp = ImageDraw.Draw(person)
    pdp.ellipse(rect(cx - 0.055, cy - 0.105, cx + 0.055, cy + 0.005), fill=GOLD)
    pdp.ellipse(rect(cx - 0.11, cy + 0.03, cx + 0.11, cy + 0.25), fill=GOLD)
    clip = Image.new("L", (S, S), 0)
    ImageDraw.Draw(clip).ellipse(rect(cx - r + 0.02, cy - r + 0.02, cx + r - 0.02, cy + r - 0.02), fill=255)
    lens.paste(person, (0, 0), Image.composite(person.getchannel("A"), Image.new("L", (S, S), 0), clip))
    img.alpha_composite(lens)
    d = ImageDraw.Draw(img)
    d.ellipse(rect(cx - r, cy - r, cx + r, cy + r), outline=GOLD, width=int(0.04 * S))

    OUT.parent.mkdir(parents=True, exist_ok=True)
    img.resize((512, 512), Image.LANCZOS).save(OUT)
    print(OUT)


if __name__ == "__main__":
    main()
