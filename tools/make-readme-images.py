#!/usr/bin/env python3
"""Draws the pictures of the README and the docs into docs/images/.

  python3 -I tools/make-readme-images.py <gallery folder> <net-test folder> <installer preview folder>

- banner.png and social-preview.png: own artwork only (the project's hexagon emblem, Open Sans).
  Nothing of the game's logo, font or art is used.
- Screenshots (WebP with transparency): pictures from tools/menu-gallery.sh, tools/net-test.sh
  and the installer's -UiPreview, each set in a window frame with a soft shadow. Whole screens,
  uncut, so every window keeps the screen's own aspect ratio (16:10).

Needs Pillow and the Open Sans fonts (fonts-open-sans; Apache License 2.0).
"""
import math
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "docs" / "images"
FONT_DIRS = [Path("/usr/share/fonts/truetype/open-sans"), Path("/usr/share/fonts/opentype/open-sans")]

MEADOW = (122, 148, 66)
MEADOW_DARK = (88, 112, 46)
MEADOW_LIGHT = (157, 184, 103)
SHADE = (107, 132, 57)
PALE = (232, 238, 214)
INK = (36, 44, 20)


# The screenshots of the README: output name, source folder key, file, crop box (fractions) or None.
SHOTS = [
    ("groups", "gallery", "04-offene-gruppe-bei-freund.png", None),
    ("lobby", "gallery", "15-host-bekannte-gruppe-offene-partie.png", None),
    ("rules", "gallery", "21-host-regeln-anpassen.png", None),
    ("history", "gallery", "24-verlauf.png", None),
    ("start-screen", "gallery", "52-startbildschirm-in-der-lobby.png", None),
    ("group-unlocks", "gallery", "57-freischaltungen-der-gruppe.png", None),
    ("in-game", "net", "net-result-anna.png", None),
]
INSTALLER = [
    ("installer", "01-installieren.png"),
    ("installer-done", "06-fertig.png"),
]


def font(weight, size):
    names = {"extrabold": "OpenSans-ExtraBold.ttf", "bold": "OpenSans-Bold.ttf",
             "semibold": "OpenSans-Semibold.ttf", "regular": "OpenSans-Regular.ttf"}
    for folder in FONT_DIRS:
        path = folder / names[weight]
        if path.exists():
            return ImageFont.truetype(str(path), size)
    sys.exit(f"Open Sans ({names[weight]}) not found; install fonts-open-sans")


def lerp(a, b, t):
    return tuple(round(x + (y - x) * t) for x, y in zip(a, b))


def gradient(size, top_left, bottom_right):
    """A diagonal gradient, drawn small and scaled up (smooth and quick)."""
    w, h = size
    small = Image.new("RGB", (64, 64))
    px = small.load()
    for y in range(64):
        for x in range(64):
            px[x, y] = lerp(top_left, bottom_right, (x + y) / 126)
    return small.resize(size, Image.BICUBIC)


def hexagon(cx, cy, r, flat=True):
    start = 0 if flat else 30
    return [(cx + r * math.cos(math.radians(start + 60 * i)), cy + r * math.sin(math.radians(start + 60 * i)))
            for i in range(6)]


def hex_field(size, r, alpha, seed_skip=7, width=3, colour=(255, 255, 255)):
    """A loose field of hexagon outlines, like tiles laid on a meadow; some cells left out."""
    layer = Image.new("RGBA", size, (0, 0, 0, 0))
    draw = ImageDraw.Draw(layer)
    w, h = size
    dx, dy = 1.5 * r, math.sqrt(3) * r
    col = 0
    x = -r
    while x < w + r:
        y = (dy / 2 if col % 2 else 0) - dy
        row = 0
        while y < h + dy:
            if (col * 31 + row * 17) % seed_skip not in (0, 3):
                draw.polygon(hexagon(x, y, r * 0.94), outline=colour + (alpha,), width=width)
            y += dy
            row += 1
        x += dx
        col += 1
    return layer


def emblem(size):
    """The project's emblem (as in the installer): a white hexagon with two figures."""
    s = size / 120
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    hexpts = [(30, 10), (90, 10), (120, 62), (90, 114), (30, 114), (0, 62)]
    draw.polygon([(x * s, y * s) for x, y in hexpts], fill=(255, 255, 255, 255))

    def figure(head, r, left, right, top, bottom, colour):
        draw.ellipse([(head[0] - r) * s, (head[1] - r) * s, (head[0] + r) * s, (head[1] + r) * s], fill=colour)
        mask = Image.new("L", img.size, 0)
        mdraw = ImageDraw.Draw(mask)
        mdraw.ellipse([left * s, top * s, right * s, (top + 2 * (bottom - top)) * s], fill=255)
        mdraw.rectangle([0, bottom * s, size, size], fill=0)
        img.paste(Image.new("RGBA", img.size, colour), (0, 0), mask)

    figure((47, 41), 11, 25, 69, 64, 98, SHADE + (255,))
    figure((75, 47), 9, 59, 95, 70, 98, MEADOW_LIGHT + (255,))
    return img


def shadow(size, box, radius, blur, opacity, offset):
    layer = Image.new("RGBA", size, (0, 0, 0, 0))
    ImageDraw.Draw(layer).rounded_rectangle(
        [box[0] + offset[0], box[1] + offset[1], box[2] + offset[0], box[3] + offset[1]], radius,
        fill=(20, 28, 8, round(255 * opacity)))
    return layer.filter(ImageFilter.GaussianBlur(blur))


def framed(shot, title, width=1600):
    """The screenshot in a window with a title bar and a soft shadow, on a transparent background."""
    pad_x, pad_top, pad_bottom = 48, 28, 72
    content_w = width - 2 * pad_x
    shot = shot.convert("RGB")
    shot = shot.resize((content_w, round(shot.height * content_w / shot.width)), Image.LANCZOS)
    bar = 44
    win_w, win_h = content_w, shot.height + bar
    size = (win_w + 2 * pad_x, win_h + pad_top + pad_bottom)
    canvas = Image.new("RGBA", size, (0, 0, 0, 0))
    box = (pad_x, pad_top, pad_x + win_w, pad_top + win_h)
    canvas.alpha_composite(shadow(size, box, 14, 26, 0.45, (0, 18)))

    window = Image.new("RGBA", (win_w, win_h), (0, 0, 0, 0))
    wdraw = ImageDraw.Draw(window)
    wdraw.rectangle([0, 0, win_w, bar], fill=(246, 244, 236, 255))
    window.paste(shot, (0, bar))
    wdraw.line([(0, bar - 1), (win_w, bar - 1)], fill=(214, 210, 196, 255), width=1)
    # Title and the three window buttons, drawn as plain lines.
    wdraw.polygon(hexagon(26, bar / 2, 9), fill=MEADOW + (255,))
    wdraw.text((46, bar / 2), title, font=font("semibold", 17), fill=(60, 64, 52, 255), anchor="lm")
    grey = (70, 72, 64, 255)
    cx = win_w - 28
    wdraw.line([(cx - 7, bar / 2 - 7), (cx + 7, bar / 2 + 7)], fill=grey, width=2)
    wdraw.line([(cx - 7, bar / 2 + 7), (cx + 7, bar / 2 - 7)], fill=grey, width=2)
    cx -= 52
    wdraw.rectangle([cx - 7, bar / 2 - 7, cx + 7, bar / 2 + 7], outline=grey, width=2)
    cx -= 52
    wdraw.line([(cx - 7, bar / 2), (cx + 7, bar / 2)], fill=grey, width=2)

    mask = Image.new("L", (win_w, win_h), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, win_w - 1, win_h - 1], 12, fill=255)
    window.putalpha(mask)
    canvas.alpha_composite(window, (pad_x, pad_top))
    return canvas


def borderless(picture, width=1600):
    """A borderless window (the installer, which draws its own shadow), kept with its transparency."""
    picture = picture.convert("RGBA")
    return picture.resize((width, round(picture.height * width / picture.width)), Image.LANCZOS)


def banner(size, subtitle=True):
    w, h = size
    canvas = gradient(size, MEADOW_LIGHT, MEADOW_DARK).convert("RGBA")
    field = hex_field(size, h / 4.2, 30, width=max(3, h // 160))
    # The hexagons fade in from the left, the text side stays calm.
    fade = Image.linear_gradient("L").rotate(90).resize(size)
    fade = fade.point(lambda v: min(255, max(0, (255 - v) * 2 - 120)))
    canvas.paste(field, (0, 0), Image.composite(field, Image.new("RGBA", size), fade).split()[3])

    mark = emblem(round(min(h * 0.52, w * 0.2)))
    left = round(min(h * 0.2, w * 0.07))
    canvas.alpha_composite(mark, (left, round((h - mark.height) / 2)))
    draw = ImageDraw.Draw(canvas)
    x = left + mark.width + round(h * 0.11)
    # The text shrinks as one block when the picture is narrow (the social preview), never clipped.
    scale = min(1.0, (w - x - left) / draw.textlength("Dorfgemeinschaft", font=font("extrabold", round(h * 0.2))))
    title = font("extrabold", round(h * 0.2 * scale))
    draw.text((x, h * (0.5 - 0.03 * scale)), "Dorfgemeinschaft", font=title, fill=(255, 255, 255, 255), anchor="ls")
    draw.text((x, h * (0.5 + 0.12 * scale)), "Co-op multiplayer for Dorfromantik",
              font=font("semibold", round(h * 0.085 * scale)), fill=PALE + (255,), anchor="ls")
    if subtitle:
        draw.text((x, h * (0.5 + 0.25 * scale)), "Up to four players · one shared landscape · taking turns over Steam",
                  font=font("regular", round(h * 0.058 * scale)), fill=(232, 238, 214, 215), anchor="ls")
    return canvas.convert("RGB")


def save(img, name, quality=88):
    OUT.mkdir(parents=True, exist_ok=True)
    if name.endswith(".png"):
        img.save(OUT / name, optimize=True)
    else:
        img.save(OUT / name, "WEBP", quality=quality, alpha_quality=100, method=6)
    print(f"{OUT.relative_to(ROOT)}/{name}  {img.width}x{img.height}")


def main():
    if len(sys.argv) != 4:
        sys.exit(__doc__)
    folders = {"gallery": Path(sys.argv[1]), "net": Path(sys.argv[2]), "installer": Path(sys.argv[3])}
    save(banner((2560, 720)), "banner.png")
    save(banner((1280, 640), subtitle=False), "social-preview.png")
    for name, key, file, crop in SHOTS:
        source = folders[key] / file
        if not source.exists():
            sys.exit(f"missing {source}")
        shot = Image.open(source)
        if crop:
            w, h = shot.size
            shot = shot.crop((round(crop[0] * w), round(crop[1] * h), round(crop[2] * w), round(crop[3] * h)))
        save(framed(shot, "Dorfromantik"), f"{name}.webp")
    for name, file in INSTALLER:
        save(borderless(Image.open(folders["installer"] / file)), f"{name}.webp")


if __name__ == "__main__":
    main()
