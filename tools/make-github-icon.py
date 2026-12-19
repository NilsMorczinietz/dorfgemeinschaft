#!/usr/bin/env python3
# Draws the GitHub button icons of the multiplayer menu in the style of the game's menu icons
# (128 px, white): normal = hexagon outline with the Octocat, hover = filled hexagon with the Octocat cut out.
# The Octocat comes from GitHub's Octicons (tools/assets/mark-github-24.svg, MIT, see octicons-LICENSE.txt);
# the hexagon is our own drawing after the proportions of the game's quit icon.
# Needs Pillow and Inkscape. Usage:
#   python3 -I tools/make-github-icon.py tools/assets/mark-github-24.svg src/Dorfgemeinschaft.Plugin/Resources
import sys, subprocess, tempfile, os
from PIL import Image, ImageDraw, ImageChops

svg, out_dir, scale = sys.argv[1], sys.argv[2], float(sys.argv[3]) if len(sys.argv) > 3 else 3.6
S = 8                     # supersampling
N = 128 * S
with tempfile.TemporaryDirectory() as tmp:
    png = os.path.join(tmp, 'mark.png')
    k = 64                 # pixels per viewBox unit for the mark render
    subprocess.run(['inkscape', '--export-type=png', f'--export-filename={png}', '-w', str(24 * k), '-h', str(24 * k), svg],
                   check=True, capture_output=True)
    mark = Image.open(png).convert('RGBA').getchannel('A').point(lambda v: 255 if v > 127 else 0)

# Cat = the disc of the mark minus the mark itself.
disc = Image.new('L', mark.size, 0)
ImageDraw.Draw(disc).ellipse([0.9 * k, 1.4 * k, 23.1 * k, 23.7 * k], fill=255)
cat = ImageChops.subtract(disc, mark)
cat = cat.crop(cat.getbbox())

# Hexagon (points left and right, flat top and bottom), measured on the game's quit icon.
P = [(6, 64), (32, 17), (95, 17), (121, 64), (95, 117), (33, 117)]
P = [(x * S, y * S) for x, y in P]
stroke = 14 * S
hex_fill = Image.new('L', (N, N), 0)
ImageDraw.Draw(hex_fill).polygon(P, fill=255)
outline = Image.new('L', (N, N), 0)
d = ImageDraw.Draw(outline)
d.line(P + [P[0], P[1]], fill=255, width=2 * stroke, joint='curve')
outline = ImageChops.multiply(outline, hex_fill)             # stroke inside the shape only

# Place the cat: centred, its body reaching into the bottom edge like the mark's circle.
cw, ch = cat.size
f = scale * 18.2 * S / ch                                    # cat height in pixels (times S)
catS = cat.resize((max(1, int(cw * f)), max(1, int(ch * f))), Image.LANCZOS).point(lambda v: 255 if v > 127 else 0)
x = (N - catS.size[0]) // 2 + int(1.0 * S)
y = int(117 * S - stroke * 0.6) - catS.size[1]
cat_layer = Image.new('L', (N, N), 0)
cat_layer.paste(catS, (x, y))
cat_layer = ImageChops.multiply(cat_layer, hex_fill)

normal = ImageChops.lighter(outline, cat_layer)
hover = ImageChops.subtract(hex_fill, cat_layer)
for name, mask in (('github-normal', normal), ('github-hover', hover)):
    alpha = mask.resize((128, 128), Image.LANCZOS)
    icon = Image.new('RGBA', (128, 128), (255, 255, 255, 0))
    icon.putalpha(alpha)
    icon.save(os.path.join(out_dir, name + '.png'), optimize=True)
print('written', os.path.join(out_dir, 'github-normal.png'), os.path.join(out_dir, 'github-hover.png'))
