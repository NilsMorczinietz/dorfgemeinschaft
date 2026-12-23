#!/usr/bin/env python3
# Draws the icons of the multiplayer screen's page tabs in the style of the game's mode icons (256 px, white,
# angular hand-cut shapes, 22 px strokes): "normal" is the outline shown at rest, "hover" the filled shape shown
# under the pointer, like UI_icon_*Mode_default/highlight. The tab adds the underline when it is chosen.
#   players: two figures, the front one before the other
#   history: a clock whose ring runs back (an arrowhead at its open end)
#   settings: a gear with eight teeth, open in the middle
# Needs Pillow. Usage:
#   python3 -I tools/make-tab-icons.py src/Dorfgemeinschaft.Plugin/Resources
import math
import os
import sys

from PIL import Image, ImageChops, ImageDraw

S = 8                       # supersampling
N = 256 * S
STROKE = 22                 # as the game's mode icons
GAP = 14                    # between the front figure and the one behind it


def canvas():
    return Image.new('L', (N, N), 0)


def scaled(points):
    return [(x * S, y * S) for x, y in points]


def fill(points):
    image = canvas()
    ImageDraw.Draw(image).polygon(scaled(points), fill=255)
    return image


def grown(points, by):
    """The shape and a band of the given width around it."""
    image = fill(points)
    p = scaled(points)
    ImageDraw.Draw(image).line(p + [p[0], p[1]], fill=255, width=2 * by * S, joint='curve')
    return image


def outline(points, width=STROKE):
    """A stroke inside the shape only, with sharp outer corners like the game's icons."""
    band = canvas()
    p = scaled(points)
    ImageDraw.Draw(band).line(p + [p[0], p[1]], fill=255, width=2 * width * S, joint='curve')
    return ImageChops.multiply(band, fill(points))


def union(*images):
    result = images[0]
    for image in images[1:]:
        result = ImageChops.lighter(result, image)
    return result


def polygon(cx, cy, radius, corners, turn, wobble):
    """A slightly irregular polygon, as the game's shapes are cut by hand."""
    points = []
    for i in range(corners):
        a = math.radians(turn + 360 * i / corners)
        r = radius * (1 + wobble[i % len(wobble)])
        points.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return points


def players():
    # Big, simple shapes: the icon is shown at about 70 px, where small holes close up.
    front_head = polygon(94, 92, 56, 6, 8, [0.02, -0.03, 0.04, -0.02, 0.03, -0.04])
    front_body = [(6, 250), (20, 188), (50, 160), (138, 158), (168, 184), (182, 250)]
    back_head = polygon(180, 66, 48, 6, -4, [-0.03, 0.03, -0.02, 0.04, -0.04, 0.02])
    back_body = [(150, 214), (160, 148), (180, 132), (230, 130), (246, 148), (254, 214)]

    front = union(fill(front_head), fill(front_body))
    keep_back = ImageChops.invert(union(grown(front_head, GAP), grown(front_body, GAP)))
    filled = union(front, ImageChops.multiply(union(fill(back_head), fill(back_body)), keep_back))
    lines = union(outline(front_head), outline(front_body),
                  ImageChops.multiply(union(outline(back_head), outline(back_body)), keep_back))
    return lines, filled


def history():
    cx, cy = 136, 134
    radius = 112
    wobble = [0.0, 0.03, -0.02, 0.02, -0.03, 0.01, 0.03, -0.01]
    ring = polygon(cx, cy, radius, 8, 22.5, wobble)

    def ray(degrees, length=220):
        a = math.radians(degrees)
        return (cx + length * math.cos(a), cy + length * math.sin(a))

    # The ring is open on the left; at its upper end an arrowhead points on round it (down and left): time runs back.
    opening = fill([(cx, cy), ray(148), ray(180), ray(212)])
    keep = ImageChops.invert(opening)
    a = math.radians(212)
    end = (cx + (radius - STROKE / 2) * math.cos(a), cy + (radius - STROKE / 2) * math.sin(a))
    along = (math.sin(a), -math.cos(a))
    across = (-along[1], along[0])
    arrow_points = [(end[0] - 40 * across[0], end[1] - 40 * across[1]),
                    (end[0] + 40 * across[0], end[1] + 40 * across[1]),
                    (end[0] + 54 * along[0], end[1] + 54 * along[1])]
    arrow = fill(arrow_points)

    # Hands to twelve and to four, square-ended like the game's bars.
    hands = canvas()
    d = ImageDraw.Draw(hands)
    w = 24

    def hand(degrees, length):
        a = math.radians(degrees)
        ux, uy = math.cos(a), math.sin(a)
        nx, ny = -uy, ux
        back = (cx - w / 2 * ux, cy - w / 2 * uy)
        tip = (cx + length * ux, cy + length * uy)
        d.polygon(scaled([(back[0] - w / 2 * nx, back[1] - w / 2 * ny), (tip[0] - w / 2 * nx, tip[1] - w / 2 * ny),
                          (tip[0] + w / 2 * nx, tip[1] + w / 2 * ny), (back[0] + w / 2 * nx, back[1] + w / 2 * ny)]), fill=255)

    hand(-90, 66)
    hand(32, 54)

    lines = union(ImageChops.multiply(outline(ring), keep), arrow, hands)

    # Filled: ring and arrow as at rest, the face inside filled (a little apart from the ring), the hands cut out.
    face = fill(polygon(cx, cy, radius - STROKE - 12, 8, 22.5, wobble))
    filled = union(ImageChops.multiply(outline(ring), keep), arrow, ImageChops.subtract(face, hands))
    return lines, filled


def settings():
    cx, cy = 128, 128
    teeth = 8
    wobble = [0.02, -0.02, 0.01, -0.03, 0.03, 0.0, -0.01, 0.02]
    points = []
    for i in range(teeth):
        middle = 360 * i / teeth
        out = 118 * (1 + wobble[i])
        # Up the tooth's side, across its top, down again; the gap to the next tooth is straight.
        for degrees, r in ((-13.5, 86), (-9.5, out), (9.5, out), (13.5, 86)):
            a = math.radians(middle + degrees)
            points.append((cx + r * math.cos(a), cy + r * math.sin(a)))

    # At rest a ring with teeth (as wide as the strokes beside it), under the pointer a full wheel with a small hole.
    def hole(radius):
        return fill(polygon(cx, cy, radius, 8, 22.5, [0.02, -0.02, 0.03, -0.03, 0.01, 0.02, -0.02, 0.0]))

    lines = ImageChops.subtract(fill(points), hole(62))
    filled = ImageChops.subtract(fill(points), hole(32))
    return lines, filled


# Where the game's mode icons stand in their 256 px: at most about 240 wide and 200 high, ending about 46 px above
# the bottom (measured: 205 to 217) and centred across. The tab's underline for the chosen mode goes below.
BOX_WIDTH, BOX_HEIGHT, BOX_BOTTOM = 240, 200, 210


def placed(images):
    """Both states of an icon moved and scaled alike into the mode icons' box (so nothing jumps between them)."""
    box = None
    for image in images:
        b = image.getbbox()
        box = b if box is None else (min(box[0], b[0]), min(box[1], b[1]), max(box[2], b[2]), max(box[3], b[3]))
    width, height = box[2] - box[0], box[3] - box[1]
    factor = min(BOX_WIDTH * S / width, BOX_HEIGHT * S / height)
    size = (round(width * factor), round(height * factor))
    left = round((N - size[0]) / 2)
    top = BOX_BOTTOM * S - size[1]
    result = []
    for image in images:
        moved = canvas()
        moved.paste(image.crop(box).resize(size, Image.LANCZOS), (left, top))
        result.append(moved)
    return result


def save(image, path):
    small = image.resize((256, 256), Image.LANCZOS)
    rgba = Image.new('RGBA', (256, 256), (255, 255, 255, 0))
    rgba.putalpha(small)
    rgba.save(path, optimize=True)


def main():
    out_dir = sys.argv[1]
    for name, draw in (('players', players), ('history', history), ('settings', settings)):
        lines, filled = placed(draw())
        save(lines, os.path.join(out_dir, f'tab-{name}-normal.png'))
        save(filled, os.path.join(out_dir, f'tab-{name}-hover.png'))


if __name__ == '__main__':
    main()
