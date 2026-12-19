#!/usr/bin/env python3
# Draws the back of a face-down tile for shared games (our own drawing): a hexagon, points left
# and right, with a cream rim, a muted teal field with a fine cream lattice, an inner border line
# and in the middle a rosette of seven small hexagons, like the start of a landscape.
# The image is mapped flat onto the tile's top: its hexagon touches the left and right edges.
# Needs Pillow. Usage:
#   python3 -I tools/make-tile-back.py src/Dorfgemeinschaft.Plugin/Resources
import math, os, sys
from PIL import Image, ImageDraw, ImageFilter

out_dir = sys.argv[1]
N = 512
S = 4                                  # supersampling
M = N * S
C = M / 2

FIELD = (79, 127, 134, 255)
FIELD_DARK = (66, 109, 116, 255)
CREAM = (242, 227, 194, 255)
LATTICE = (242, 227, 194, 70)


def hexagon(radius, cx=C, cy=C, angle=0.0):
    """Corners of a hexagon with points left and right (angle 0), radius = centre to corner."""
    return [(cx + radius * math.cos(math.radians(angle + 60 * i)), cy + radius * math.sin(math.radians(angle + 60 * i))) for i in range(6)]


def mask(points):
    m = Image.new('L', (M, M), 0)
    ImageDraw.Draw(m).polygon(points, fill=255)
    return m


R = C                                   # the hexagon fills the width
image = Image.new('RGBA', (M, M), CREAM)
draw = ImageDraw.Draw(image)

# Field inside the rim, a touch darker towards its edge.
rim = 0.085 * R
field_points = hexagon(R - rim)
field = Image.new('RGBA', (M, M), FIELD_DARK)
inner = mask(hexagon(R - rim - 0.10 * R)).filter(ImageFilter.GaussianBlur(0.06 * R))
field.paste(Image.new('RGBA', (M, M), FIELD), (0, 0), inner)

# Fine lattice of two families of lines at plus and minus 30 degrees.
lattice = Image.new('RGBA', (M, M), (0, 0, 0, 0))
ld = ImageDraw.Draw(lattice)
step = 0.115 * R
width = max(1, int(0.012 * R))
for k in range(-40, 41):
    for slope in (math.tan(math.radians(30)), -math.tan(math.radians(30))):
        # Lines y = slope * x + b, spaced evenly perpendicular to their direction.
        b = C + k * step / math.cos(math.radians(30)) - slope * C
        ld.line([(0, b), (M, slope * M + b)], fill=LATTICE, width=width)
field = Image.alpha_composite(field, lattice)

# The rosette sits on a plain patch of the field, so the lattice does not cross it.
small = 0.115 * R
gap = small * math.sqrt(3) * 1.04
centres = [(C, C)] + [(C + gap * math.cos(math.radians(30 + 60 * i)), C + gap * math.sin(math.radians(30 + 60 * i))) for i in range(6)]
patch = mask(hexagon(gap + small * 1.45, angle=30)).filter(ImageFilter.GaussianBlur(0.01 * R))
field.paste(Image.new('RGBA', (M, M), FIELD), (0, 0), patch)
fd = ImageDraw.Draw(field)
fd.polygon(hexagon(gap + small * 1.45, angle=30), outline=CREAM, width=int(0.014 * R))
for i, (x, y) in enumerate(centres):
    points = hexagon(small, x, y)
    if i == 0:
        fd.polygon(points, fill=CREAM)
    else:
        fd.polygon(points, outline=CREAM, width=int(0.022 * R))

image.paste(field, (0, 0), mask(field_points))

# An inner border line, parallel to the rim.
draw.polygon(hexagon(R - rim - 0.045 * R), outline=CREAM, width=int(0.014 * R))

# Outside the hexagon stays transparent (it is never shown, but keeps the edges clean when filtered).
image.putalpha(Image.eval(mask(hexagon(R)), lambda v: v))
image = image.resize((N, N), Image.LANCZOS)
os.makedirs(out_dir, exist_ok=True)
image.save(os.path.join(out_dir, 'tile-back.png'), optimize=True)
print(os.path.join(out_dir, 'tile-back.png'))
