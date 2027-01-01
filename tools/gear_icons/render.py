"""Render stylized inventory thumbnails in a disposable Blender process."""
import argparse
import json
import re
import shutil
import sys
from pathlib import Path

import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
ASSETS = ROOT / "Assets"
MODELS = ASSETS / "models"
OUTPUT = ROOT / "logs/gear_icons"
GEAR = ASSETS / "ui/gear"


def stylize(texture, accent, weapon_material, red):
    material = bpy.data.materials.new("Gear")
    material.use_nodes = True
    nodes = material.node_tree.nodes
    link = material.node_tree.links.new

    def ramp(source, stops):
        node = nodes.new("ShaderNodeValToRGB")
        colors = node.color_ramp.elements
        colors.remove(colors[1])
        for i, (position, rgb) in enumerate(stops):
            stop = colors.new(position) if i else colors[0]
            stop.position = position
            stop.color = (*rgb, 1)
        link(source, node.inputs[0])
        return node.outputs[0]

    # Fixed world-space lighting with short transitions between broad bands.
    dot = nodes.new("ShaderNodeVectorMath")
    dot.operation = "DOT_PRODUCT"
    link(nodes.new("ShaderNodeNewGeometry").outputs["Normal"], dot.inputs[0])
    dot.inputs[1].default_value = Vector((-.48, -.64, .6)).normalized()
    shade = ramp(dot.outputs["Value"], [
        (0, (.25, .31, .43)), (.08, (.28, .35, .47)), (.14, (.51, .59, .7)),
        (.52, (.56, .63, .74)), (.59, (.88, .93, 1)), (.86, (.95, .98, 1)),
        (.92, (1.24, 1.24, 1.22)),
    ])
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(str(texture))
    base = ramp(tex.outputs[0], [
        (0, (.009, .014, .025)), (.052, (.023, .033, .052)),
        (.12, (.125, .17, .23)), (.24, (.52, .62, .75)),
        (.34, (.71, .76, .83)), (1, (.78, .82, .87)),
    ])

    if weapon_material:
        # Keep the armor palette separate from the blued metal and luminous optics.
        base = ramp(tex.outputs[0], [
            (0, (.006, .013, .028)), (.052, (.019, .042, .085)),
            (.12, (.038, .105, .205)), (.24, (.065, .22, .39)),
            (.34, (.12, .36, .55)), (1, (.27, .61, .8)),
        ])
        if weapon_material in {"emissive_cyan", "scope_lens"}:
            base = ramp(tex.outputs[0], [(0, (.015, .42, .78)), (1, (.24, 1, 1))])

    # Isolate the blue legion markings from neutral armor by B - R.
    channels = nodes.new("ShaderNodeSeparateColor")
    link(tex.outputs[0], channels.inputs[0])
    diff = nodes.new("ShaderNodeMath")
    diff.operation = "SUBTRACT"
    link(channels.outputs[0 if red else 2], diff.inputs[0])
    link(channels.outputs[2 if red else 0], diff.inputs[1])
    paint = nodes.new("ShaderNodeMixRGB")
    link(ramp(diff.outputs[0], [(.038, (0, 0, 0)), (.088, (1, 1, 1))]), paint.inputs[0])
    link(base, paint.inputs[1])
    paint.inputs[2].default_value = (*accent, 1)

    multiply = nodes.new("ShaderNodeMixRGB")
    multiply.blend_type = "MULTIPLY"
    multiply.inputs[0].default_value = 1
    link(base if weapon_material else paint.outputs[0], multiply.inputs[1])
    link(shade, multiply.inputs[2])
    emission = nodes.new("ShaderNodeEmission")
    link(multiply.outputs[0], emission.inputs[0])
    link(emission.outputs[0], nodes.get("Material Output").inputs[0])
    return material


def frame(scene, points, view, aspect):
    low = Vector([min(p[i] for p in points) for i in range(3)])
    high = Vector([max(p[i] for p in points) for i in range(3)])
    center = (low + high) / 2
    bpy.ops.object.camera_add()
    camera = scene.camera = bpy.context.object
    camera.location = center + Vector(view) * 3
    camera.rotation_euler = (center - camera.location).to_track_quat("-Z", "Y").to_euler()
    camera.data.type = "ORTHO"
    bpy.context.view_layer.update()
    inverse = camera.matrix_world.inverted()
    projected = [inverse @ p for p in points]
    camera.data.ortho_scale = 2.12 * max(max(abs(p.x), abs(p.y) * aspect) for p in projected)


def load_material(source, item):
    match = re.search(r'TextureColor\s+"([^"]+)"', source.read_text(encoding="utf-8"))
    if not match:
        raise ValueError(f"{source}: missing TextureColor")
    weapon = item["model"].startswith("weapons/")
    return stylize(ASSETS / match[1], item.get("accent", [.025, .205, .48]), source.stem if weapon else None, item.get("red", False))


def render(name, item):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    model = MODELS / item["model"]
    if model.suffix == ".obj":
        bpy.ops.wm.obj_import(filepath=str(model))
    else:
        bpy.ops.import_scene.fbx(filepath=str(model))
    scene = bpy.context.scene
    meshes = [obj for obj in scene.objects if obj.type == "MESH"]
    if not meshes or any(not obj.data.uv_layers for obj in meshes):
        raise ValueError(f"{name}: expected mesh with UVs")
    material = load_material(MODELS / item["material"], item) if "material" in item else None
    points = []
    for obj in meshes:
        if "materials" in item:
            for slot in obj.material_slots:
                key = slot.name.split(".")[0]
                slot.material = load_material(model.parent / item["materials"].get(key, f"{key}.vmat"), item)
        else:
            obj.data.materials.clear()
            obj.data.materials.append(material or load_material(model.parent / f"{obj.name}.vmat", item))
        points.extend(obj.matrix_world @ v.co for v in obj.data.vertices)
    if item.get("pair"):
        height = max(v.z for v in points) - min(v.z for v in points)
        offset = Vector((-height * .93, 0, height * .64))
        for obj in meshes:
            twin = obj.copy()
            scene.collection.objects.link(twin)
            twin.location += offset
        points += [v + offset for v in points]
    aspect = 1
    if item["model"].startswith("weapons/"):
        slot = json.loads((ASSETS / "items/weapons" / f"{name}.rpit").read_text(encoding="utf-8-sig"))
        # PreviewStyle sizes the square image to the longer side, with 10 px padding.
        aspect = (44 * slot["Width"] - 10) / (44 * slot["Height"] - 10)
    frame(scene, points, item.get("view", [.47, -1, .23]), aspect)
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = False
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = 256
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.view_settings.view_transform = "Standard"
    scene.render.filepath = str(OUTPUT / f"{name}.png")
    if "FINISHED" not in bpy.ops.render.render(write_still=True):
        raise RuntimeError(f"Render failed for {name}")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--apply", action="store_true")
    parser.add_argument("items", nargs="*")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    catalog = json.loads((HERE / "items.json").read_text(encoding="utf-8-sig"))
    names = args.items or list(catalog)
    for name in names:
        if name not in catalog or not re.fullmatch(r"[a-zA-Z0-9_-]+", name):
            parser.error(f"Invalid item: {name}")
    OUTPUT.mkdir(parents=True, exist_ok=True)
    for name in names:
        render(name, catalog[name])

    page = OUTPUT / "index.html"
    page.write_text(
        '<!doctype html><meta charset="utf-8"><title>Gear</title>'
        '<style>body{background:#181b22;color:white;font:16px system-ui}'
        'figure{display:inline-grid;text-align:center;background:#262932;padding:12px;'
        'margin:6px;justify-items:center;border-radius:8px}img{margin:8px}</style>'
        + "".join(f'<figure><img src="{n}.png"><img width="44" src="{n}.png">'
                  f'<figcaption>{n}</figcaption></figure>' for n in names),
        encoding="utf-8")
    print(f"Preview: {page}")
    if args.apply:
        for name in names:
            shutil.copyfile(OUTPUT / f"{name}.png", GEAR / f"{name}.png")
        print(f"Installed {len(names)} icons in {GEAR}")


if __name__ == "__main__":
    main()
