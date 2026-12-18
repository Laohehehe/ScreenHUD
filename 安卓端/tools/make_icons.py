#!/usr/bin/env python3
"""Generate ScreenHUD launcher icons (legacy PNG + adaptive foreground)."""
import os
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
RES = os.path.join(os.path.dirname(HERE), "app", "res")
DENSITIES = {"mdpi": 1.0, "hdpi": 1.5, "xhdpi": 2.0, "xxhdpi": 3.0, "xxxhdpi": 4.0}
BARS = [0.36, 0.60, 0.46, 0.80, 0.64]


def draw_bars(img, box, gap_ratio=0.30):
    x0, y0, x1, y1 = box
    draw = ImageDraw.Draw(img)
    n = len(BARS)
    w = (x1 - x0) / (n + (n - 1) * gap_ratio)
    gap = w * gap_ratio
    for i, frac in enumerate(BARS):
        bx0 = x0 + i * (w + gap)
        h = (y1 - y0) * frac
        by0 = y1 - h
        r = w * 0.42
        draw.rounded_rectangle((bx0, by0, bx0 + w, y1), radius=r, fill=(45, 212, 191, 255))
        top = max(r * 1.5, h * 0.42)
        draw.rounded_rectangle((bx0, by0, bx0 + w, by0 + top), radius=r, fill=(126, 240, 226, 255))
    return img


def make_legacy(size):
    S = size * 4
    bg = Image.new("RGBA", (S, S), (6, 8, 11, 255))
    glow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(glow).ellipse((-S * 0.25, -S * 0.35, S * 0.85, S * 0.75), fill=(45, 212, 191, 46))
    glow = glow.filter(ImageFilter.GaussianBlur(S * 0.10))
    bg = Image.alpha_composite(bg, glow)
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, S - 1, S - 1), radius=int(S * 0.22), fill=255)
    bg.putalpha(mask)
    bars = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    draw_bars(bars, (S * 0.27, S * 0.27, S * 0.73, S * 0.73))
    bg = Image.alpha_composite(bg, bars)
    return bg.resize((size, size), Image.LANCZOS)


def make_foreground(size):
    S = size * 4
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    draw_bars(img, (S * 0.34, S * 0.31, S * 0.66, S * 0.69))
    return img.resize((size, size), Image.LANCZOS)


def main():
    for name, scale in DENSITIES.items():
        folder = os.path.join(RES, "mipmap-" + name)
        os.makedirs(folder, exist_ok=True)
        legacy = make_legacy(int(round(48 * scale)))
        legacy.save(os.path.join(folder, "ic_launcher.png"))
        fg = make_foreground(int(round(108 * scale)))
        fg.save(os.path.join(folder, "ic_launcher_foreground.png"))
        print(name, "legacy", legacy.size, "foreground", fg.size)


if __name__ == "__main__":
    main()
