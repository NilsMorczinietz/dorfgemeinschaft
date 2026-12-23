# Draws the pictures of the wooden hearts (our own drawing): the wood their blocks on the board are covered with
# (heart-wood.png, gray, tinted in the game) and the two icons of the stock (heart-red.png, heart-gold.png), rendered
# from the same block as the game shows (Ui/HeartMesh.cs builds it by the same rules). Needs Blender 4.2 or later. Usage:
#   blender -b --factory-startup -P tools/make-heart-images.py -- src/Dorfgemeinschaft.Plugin/Resources
import math, os, sys
import bpy
import numpy as np

out_dir = os.path.abspath(sys.argv[sys.argv.index('--') + 1])
WOOD = 256
ICON = 160

# The same numbers as in HeartMesh.cs: points along the outline, smoothing passes, thickness, radius of the rounded
# edge, steps of the rounding and the height of the point the flat sides are drawn from (the heart is about 1 wide).
POINTS, SMOOTHING, THICKNESS, BEVEL, ROUNDING, MIDDLE = 96, 6, 0.30, 0.055, 4, -0.12
RED = (0.74, 0.075, 0.055)
GOLD = (0.90, 0.47, 0.045)


def wood():
    """Fine grain along v: long soft streaks of different widths, a few darker year lines, all close to white."""
    rng = np.random.default_rng(7)
    n = WOOD
    v = np.arange(n) / n
    # Streaks bend a little along their length; the bend repeats, so the picture tiles along v.
    bend = 0.018 * np.sin(2 * np.pi * v) + 0.008 * np.sin(4 * np.pi * v + 1.3)
    u = (np.arange(n)[None, :] / n + bend[:, None]) % 1.0
    image = np.ones((n, n))
    for count, depth in ((9, 0.09), (23, 0.06), (61, 0.05)):
        heights = rng.uniform(-1, 1, count)
        at = u * count
        low = np.floor(at).astype(int) % count
        part = at - np.floor(at)
        part = part * part * (3 - 2 * part)
        image += depth * (heights[low] * (1 - part) + heights[(low + 1) % count] * part)
    for line in rng.uniform(0, 1, 7):
        gap = np.abs((u - line + 0.5) % 1.0 - 0.5)
        image -= 0.13 * np.exp(-(gap / 0.006) ** 2)
    # Short pores.
    for _ in range(170):
        x, y, length = rng.integers(0, n), rng.integers(0, n), rng.integers(5, 16)
        image[(y + np.arange(length)) % n, x] -= 0.09
    return np.clip(image * 0.90, 0, 1)


def save(pixels, path):
    n = pixels.shape[0]
    data = np.ones((n, n, 4), dtype=np.float32)
    data[..., :3] = pixels[..., None]
    image = bpy.data.images.new('wood', n, n)
    image.pixels.foreach_set(data.ravel())
    image.filepath_raw = path
    image.file_format = 'PNG'
    image.save()
    return image


def outline():
    """The edge of the flat top, and which way is out at each of its points."""
    t = np.linspace(0, 2 * np.pi, 4000, endpoint=False)
    x = 16 * np.sin(t) ** 3
    y = 13 * np.cos(t) - 5 * np.cos(2 * t) - 2 * np.cos(3 * t) - np.cos(4 * t)
    p = np.stack([x, y], 1) / 32.0 * (1 - 2 * BEVEL)
    closed = np.vstack([p, p[:1]])
    length = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(closed, axis=0), axis=1))])
    wanted = np.arange(POINTS) / POINTS * length[-1]
    p = np.stack([np.interp(wanted, length, closed[:, i]) for i in (0, 1)], 1)
    for _ in range(SMOOTHING):
        p = 0.5 * p + 0.25 * (np.roll(p, 1, 0) + np.roll(p, -1, 0))
    p[:, 1] -= (p[:, 1].max() + p[:, 1].min()) / 2
    along = np.roll(p, -1, 0) - np.roll(p, 1, 0)
    normal = np.stack([-along[:, 1], along[:, 0]], 1)      # clockwise outline: outwards is to the left
    return p, normal / np.linalg.norm(normal, axis=1)[:, None]


def block():
    p, normal = outline()
    rings = []
    half = THICKNESS / 2
    for side in (-1, 1):
        steps = range(ROUNDING, -1, -1) if side < 0 else range(ROUNDING + 1)
        for k in steps:
            a = k / ROUNDING * math.pi / 2
            ring = p + normal * BEVEL * math.cos(a)
            # In the notch the two halves meet in the middle instead of running through each other.
            ring[:, 0] = np.where(ring[:, 0] * p[:, 0] <= 0, 0, ring[:, 0])
            rings.append([(x, y, side * (half - BEVEL + BEVEL * math.sin(a))) for x, y in ring])
    vertices = [v for ring in rings for v in ring]
    faces = []
    for r in range(len(rings) - 1):
        for i in range(POINTS):
            j = (i + 1) % POINTS
            faces.append((r * POINTS + i, (r + 1) * POINTS + i, (r + 1) * POINTS + j, r * POINTS + j))
    vertices += [(0, MIDDLE, -half), (0, MIDDLE, half)]
    last = (len(rings) - 1) * POINTS
    for i in range(POINTS):
        j = (i + 1) % POINTS
        faces.append((len(vertices) - 2, i, j))
        faces.append((len(vertices) - 1, last + j, last + i))
    # Seen from the middle, every edge of the top runs the same way round: the fan covers it without folds.
    top = np.array(rings[-1])[:, :2] - (0, MIDDLE)
    turn = top[:, 0] * np.roll(top[:, 1], -1) - top[:, 1] * np.roll(top[:, 0], -1)
    assert (turn < 0).all(), 'the top cannot be drawn from its middle'
    mesh = bpy.data.meshes.new('heart')
    mesh.from_pydata(vertices, [], faces)
    uv = mesh.uv_layers.new()
    for loop in mesh.loops:
        x, y, z = mesh.vertices[loop.vertex_index].co
        uv.data[loop.index].uv = (0.5 + x + z * 0.5, 0.5 + y + z * 0.9)
    mesh.shade_smooth()
    return mesh


def render(mesh, image, color, path):
    scene = bpy.context.scene
    for thing in list(bpy.data.objects):
        bpy.data.objects.remove(thing)
    heart = bpy.data.objects.new('heart', mesh)
    scene.collection.objects.link(heart)
    heart.rotation_euler = (math.radians(-22), math.radians(14), 0)
    material = bpy.data.materials.new('wood')
    material.use_nodes = True
    nodes, links = material.node_tree.nodes, material.node_tree.links
    shader = nodes['Principled BSDF']
    shader.inputs['Roughness'].default_value = 0.55
    texture = nodes.new('ShaderNodeTexImage')
    texture.image = image
    mix = nodes.new('ShaderNodeMix')
    mix.data_type, mix.blend_type = 'RGBA', 'MULTIPLY'
    mix.inputs['Factor'].default_value = 1.0
    colors = [i for i in mix.inputs if i.type == 'RGBA']
    colors[0].default_value = (*color, 1)
    links.new(texture.outputs['Color'], colors[1])
    links.new([o for o in mix.outputs if o.type == 'RGBA'][0], shader.inputs['Base Color'])
    mesh.materials.clear()
    mesh.materials.append(material)

    camera = bpy.data.objects.new('camera', bpy.data.cameras.new('camera'))
    camera.data.type, camera.data.ortho_scale = 'ORTHO', 1.12
    camera.location = (0, 0, 4)
    scene.collection.objects.link(camera)
    scene.camera = camera
    sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN'))
    sun.data.energy, sun.data.angle = 2.3, 0.3
    sun.rotation_euler = (math.radians(-38), math.radians(-28), 0)
    scene.collection.objects.link(sun)
    world = bpy.data.worlds.new('sky')
    world.use_nodes = True
    world.node_tree.nodes['Background'].inputs['Color'].default_value = (0.9, 0.95, 1, 1)
    world.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.5
    scene.world = world
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 128
    scene.render.film_transparent = True
    scene.view_settings.view_transform = 'Standard'
    scene.render.resolution_x = scene.render.resolution_y = ICON
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


picture = save(wood(), os.path.join(out_dir, 'heart-wood.png'))
heart = block()
render(heart, picture, RED, os.path.join(out_dir, 'heart-red.png'))
render(heart, picture, GOLD, os.path.join(out_dir, 'heart-gold.png'))
