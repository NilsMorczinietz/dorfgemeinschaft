#!/usr/bin/env python3
# Draws the icon that shows the rules in a shared game, in the style of the game's own icons in the corners (128 px,
# white, angular): normal = hexagon outline with a question mark, hover = filled hexagon with the mark cut out.
# The hexagon stands on its side like the one of the game's menu icon (the tree, top left).
# Needs Pillow. Usage:
#   python3 -I tools/make-rules-icon.py src/Dorfgemeinschaft.Plugin/Resources
import os
import sys

from PIL import Image, ImageChops, ImageDraw

S = 8                     # supersampling
N = 128 * S
STROKE = 10
MARK = 12

HEXAGON = [(5, 66), (31, 18), (93, 12), (123, 62), (97, 112), (35, 116)]
HOOK = [(49, 54), (51, 46), (58, 40), (69, 39), (78, 46), (78, 55), (73, 62), (64, 67), (64, 76)]
DOT = [(57, 89), (60, 83), (68, 83), (71, 89), (68, 95), (60, 95)]


def scaled(points):
    return [(x * S, y * S) for x, y in points]


def layer():
    return Image.new('L', (N, N), 0)


shape = layer()
ImageDraw.Draw(shape).polygon(scaled(HEXAGON), fill=255)
band = layer()
ring = scaled(HEXAGON)
ImageDraw.Draw(band).line(ring + ring[:2], fill=255, width=2 * STROKE * S, joint='curve')
outline = ImageChops.multiply(band, shape)     # the stroke lies inside the shape only

mark = layer()
draw = ImageDraw.Draw(mark)
draw.line(scaled(HOOK), fill=255, width=MARK * S, joint='curve')
draw.polygon(scaled(DOT), fill=255)

for name, mask in (('rules-normal', ImageChops.lighter(outline, mark)), ('rules-hover', ImageChops.subtract(shape, mark))):
    icon = Image.new('RGBA', (128, 128), (255, 255, 255, 0))
    icon.putalpha(mask.resize((128, 128), Image.LANCZOS))
    icon.save(os.path.join(sys.argv[1], name + '.png'), optimize=True)
