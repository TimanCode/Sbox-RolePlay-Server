"""Generates the test ground map prefab and the test scene that places it.

Outputs:
  Assets/prefabs/test_ground_map.prefab (+ .meta)
  Assets/scenes/test_ground.scene      (+ .meta)

Run from anywhere:  python tools/test_ground/build_test_ground.py
"""

import json
import math
import os
import uuid

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
PREFAB_PATH = os.path.join(ROOT, "Assets", "prefabs", "test_ground_map.prefab")
PREFAB_META = PREFAB_PATH + ".meta"
SCENE_PATH = os.path.join(ROOT, "Assets", "scenes", "test_ground.scene")
SCENE_META = SCENE_PATH + ".meta"

NS = uuid.UUID("6f47f39c-6d7a-4d1e-9a3d-6b0f0e8f2c11")


def gid(key: str) -> str:
    return str(uuid.uuid5(NS, key))


def MAT(name: str) -> str:
    return f"materials/dev/{name}.vmat"


# Core dev materials used across the map.
M_FLOOR_A = MAT("dev_measuregeneric01")
M_FLOOR_B = MAT("dev_measuregeneric01b")
M_WALL_128 = MAT("dev_measurewall_128x112")
M_WALL_112 = MAT("dev_measurewall_112")
M_WALL_96 = MAT("dev_measurewall_96x112")
M_DOOR = MAT("dev_measuredoor01")
M_DOOR_SLIDE = MAT("dev_measuredoor_112")
M_GRATING = MAT("dev_grating")
M_METAL_10 = MAT("dev_metal_rough10")
M_METAL_20 = MAT("dev_metal_rough20")
M_METAL_30 = MAT("dev_metal_rough30")
M_METAL_40 = MAT("dev_metal_rough40")
M_METAL_50 = MAT("dev_metal_rough50")
M_METAL_60 = MAT("dev_metal_rough60")
M_METAL_70 = MAT("dev_metal_rough70")
M_NONMETAL_40 = MAT("dev_nonmetal_rough40")
M_NONMETAL_50 = MAT("dev_nonmetal_rough50")
M_NONMETAL_60 = MAT("dev_nonmetal_rough60")
M_NONMETAL_70 = MAT("dev_nonmetal_rough70")

BOX_MODEL = "models/dev/box.vmdl"
QUAT_ID = (0.0, 0.0, 0.0, 1.0)


def fmt_num(v) -> str:
    v = float(v)
    if abs(v) < 1e-9:
        v = 0.0
    s = f"{v:.6f}".rstrip("0").rstrip(".")
    return s if s and s != "-0" else "0"


def fmt_vec(v) -> str:
    return ",".join(fmt_num(c) for c in v)


def quat_yaw(deg: float):
    r = math.radians(deg) * 0.5
    return (0.0, 0.0, math.sin(r), math.cos(r))


def quat_pitch_x(rad: float):
    return (math.sin(rad * 0.5), 0.0, 0.0, math.cos(rad * 0.5))


def quat_y_rot(rad: float):
    return (0.0, math.sin(rad * 0.5), 0.0, math.cos(rad * 0.5))


QUAT_YAW90 = quat_yaw(90)


# ---------------------------------------------------------------------------
# Scene object / component builders (legacy prefab format, string resources)
# ---------------------------------------------------------------------------

def make_object(guid, name, pos=(0, 0, 0), rot=QUAT_ID, scale=(1, 1, 1), tags="", components=None, children=None):
    return {
        "__guid": guid,
        "__version": 2,
        "Flags": 0,
        "Name": name,
        "Position": fmt_vec(pos),
        "Rotation": fmt_vec(rot),
        "Scale": fmt_vec(scale),
        "Tags": tags,
        "Enabled": True,
        "NetworkMode": 2,
        "NetworkFlags": 0,
        "NetworkOrphaned": 0,
        "NetworkTransmit": True,
        "OwnerTransfer": 1,
        "Components": components or [],
        "Children": children or [],
    }


def model_renderer(guid, model, material=None, tint=None, render_type="On"):
    return {
        "__type": "Sandbox.ModelRenderer",
        "__guid": guid,
        "__enabled": True,
        "Flags": 0,
        "BodyGroups": 18446744073709551615,
        "CreateAttachments": False,
        "LightmapOffset": None,
        "LodOverride": None,
        "MaterialGroup": None,
        "MaterialOverride": material,
        "Materials": None,
        "Model": model,
        "OnComponentDestroy": None,
        "OnComponentDisabled": None,
        "OnComponentEnabled": None,
        "OnComponentFixedUpdate": None,
        "OnComponentStart": None,
        "OnComponentUpdate": None,
        "RenderOptions": {
            "GameLayer": True,
            "OverlayLayer": False,
            "BloomLayer": False,
            "AfterUILayer": False,
        },
        "RenderType": render_type,
        "Tint": tint or "1,1,1,1",
    }


def box_collider(guid, center=(0, 0, 0), scale=(50, 50, 50), static=True, trigger=False):
    return {
        "__type": "Sandbox.BoxCollider",
        "__guid": guid,
        "__enabled": True,
        "Flags": 0,
        "Center": fmt_vec(center),
        "ColliderFlags": 0,
        "Elasticity": None,
        "Friction": None,
        "IsTrigger": trigger,
        "OnComponentDestroy": None,
        "OnComponentDisabled": None,
        "OnComponentEnabled": None,
        "OnComponentFixedUpdate": None,
        "OnComponentStart": None,
        "OnComponentUpdate": None,
        "OnObjectTriggerEnter": None,
        "OnObjectTriggerExit": None,
        "OnTriggerEnter": None,
        "OnTriggerExit": None,
        "RollingResistance": None,
        "Scale": fmt_vec(scale),
        "Static": static,
        "Surface": None,
        "SurfaceVelocity": "0,0,0",
    }


def point_light(guid, color="1,0.96,0.88,1", radius=1100.0, attenuation=0.06, shadows=False):
    return {
        "__type": "Sandbox.PointLight",
        "__guid": guid,
        "__enabled": True,
        "Flags": 0,
        "Attenuation": attenuation,
        "FogMode": "Enabled",
        "FogStrength": 1,
        "LightColor": color,
        "OnComponentDestroy": None,
        "OnComponentDisabled": None,
        "OnComponentEnabled": None,
        "OnComponentFixedUpdate": None,
        "OnComponentStart": None,
        "OnComponentUpdate": None,
        "Radius": radius,
        "ShadowBias": 0.0005,
        "ShadowHardness": 0,
        "Shadows": shadows,
    }


# ---------------------------------------------------------------------------
# Map helpers
# ---------------------------------------------------------------------------

class Group:
    def __init__(self, name, key=None):
        self.key = key or name
        self.obj = make_object(gid("map:" + self.key), name)
        self.counter = 0

    def add(self, obj):
        self.obj["Children"].append(obj)


def add_box(group: Group, key: str, name, center, size, material, *, rot=QUAT_ID, tags="",
            collider=True, static=True, tint=None, model=BOX_MODEL):
    obj_guid = gid(f"map:{group.key}:{key}")
    comps = [model_renderer(gid(f"map:{group.key}:{key}:mr"), model, material, tint)]
    if collider:
        comps.append(box_collider(gid(f"map:{group.key}:{key}:bc"), static=static))
    obj = make_object(
        obj_guid,
        name,
        pos=center,
        rot=rot,
        scale=(size[0] / 50.0, size[1] / 50.0, size[2] / 50.0),
        tags=tags,
        components=comps,
    )
    group.add(obj)
    return obj


def add_wall_run(group: Group, key: str, name: str, axis: str, fixed: float, start: float, end: float,
                 thickness: float, z0: float, z1: float, material: str, max_seg: float = 384.0):
    length = end - start
    count = max(1, math.ceil(length / max_seg))
    for i in range(count):
        a = start + length * i / count
        b = start + length * (i + 1) / count
        mid = (a + b) * 0.5
        zc = (z0 + z1) * 0.5
        if axis == "x":
            add_box(group, f"{key}_{i}", f"{name}_{i + 1}", (mid, fixed, zc), (b - a, thickness, z1 - z0), material)
        else:
            add_box(group, f"{key}_{i}", f"{name}_{i + 1}", (fixed, mid, zc), (thickness, b - a, z1 - z0), material)


def add_railing(group: Group, key: str, axis: str, fixed: float, start: float, end: float,
                base_z: float, height: float = 54.0, material: str = M_METAL_20, spacing: float = 100.0):
    length = end - start
    top_z = base_z + height - 3.0
    mid_z = base_z + height * 0.45
    if axis == "x":
        rail_size = (length, 8.0, 6.0)
        mid_size = (length, 6.0, 4.0)
        post_size = (8.0, 8.0, height)
        add_box(group, f"{key}_railtop", f"{key}_RailTop", ((start + end) / 2, fixed, top_z), rail_size, material)
        add_box(group, f"{key}_railmid", f"{key}_RailMid", ((start + end) / 2, fixed, mid_z), mid_size, material)
        count = max(2, int(math.ceil(length / spacing)) + 1)
        for i in range(count):
            x = start + 4.0 + (length - 8.0) * i / (count - 1)
            add_box(group, f"{key}_post{i}", f"{key}_Post{i + 1}", (x, fixed, base_z + height / 2), post_size, material)
    else:
        rail_size = (8.0, length, 6.0)
        mid_size = (6.0, length, 4.0)
        post_size = (8.0, 8.0, height)
        add_box(group, f"{key}_railtop", f"{key}_RailTop", (fixed, (start + end) / 2, top_z), rail_size, material)
        add_box(group, f"{key}_railmid", f"{key}_RailMid", (fixed, (start + end) / 2, mid_z), mid_size, material)
        count = max(2, int(math.ceil(length / spacing)) + 1)
        for i in range(count):
            y = start + 4.0 + (length - 8.0) * i / (count - 1)
            add_box(group, f"{key}_post{i}", f"{key}_Post{i + 1}", (fixed, y, base_z + height / 2), post_size, material)


def add_door(group: Group, key: str, name: str, x: float, y: float, axis: str, *, z: float = 0.0,
             wall_top: float = 180.0, slide: bool = False, open_angle: float = 95.0, slide_x: float = -82.0,
             wall_mat: str = M_WALL_112, wall_thickness: float = 16.0, leaf_mat: str = None):
    """Adds frame, lintel and a TestDoor pivot with a leaf child.

    axis 'x' -> wall runs along X at y=fixed, door centred at (x, y).
    axis 'y' -> wall runs along Y at x=fixed, door centred at (x, y).
    """
    width, height = 70.0, 102.0
    frame_mat = M_METAL_30
    if axis == "x":
        pivot_pos = (x - 35.0, y, z)
        rot = QUAT_ID
        posts = [((x - 40.0, y, z + 52.0), (8.0, 20.0, 104.0)),
                 ((x + 40.0, y, z + 52.0), (8.0, 20.0, 104.0))]
        bar = ((x, y, z + 108.0), (88.0, 20.0, 8.0))
        lintel = ((x, y, (z + 112.0 + wall_top) / 2), (88.0, wall_thickness, wall_top - (z + 112.0)))
    else:
        pivot_pos = (x, y - 35.0, z)
        rot = QUAT_YAW90
        posts = [((x, y - 40.0, z + 52.0), (20.0, 8.0, 104.0)),
                 ((x, y + 40.0, z + 52.0), (20.0, 8.0, 104.0))]
        bar = ((x, y, z + 108.0), (20.0, 88.0, 8.0))
        lintel = ((x, y, (z + 112.0 + wall_top) / 2), (wall_thickness, 88.0, wall_top - (z + 112.0)))

    for i, (c, s) in enumerate(posts):
        add_box(group, f"{key}_post{i}", f"{name}_FramePost{i + 1}", c, s, frame_mat)
    add_box(group, f"{key}_bar", f"{name}_FrameTop", bar[0], bar[1], frame_mat)
    if wall_mat and wall_top > z + 112.0:
        add_box(group, f"{key}_lintel", f"{name}_Lintel", lintel[0], lintel[1], wall_mat)

    leaf_mat = leaf_mat or (M_DOOR_SLIDE if slide else M_DOOR)
    leaf_guid = gid(f"map:{group.key}:{key}:leaf")
    leaf = make_object(
        leaf_guid,
        f"{name}_Leaf",
        pos=(width / 2.0, 0.0, height / 2.0),
        scale=(width / 50.0, 8.0 / 50.0, height / 50.0),
        components=[
            model_renderer(gid(f"map:{group.key}:{key}:leaf:mr"), BOX_MODEL, leaf_mat),
            box_collider(gid(f"map:{group.key}:{key}:leaf:bc"), static=False),
        ],
    )
    door_comp = {
        "__type": "Roleplay.TestDoor",
        "__guid": gid(f"map:{group.key}:{key}:comp"),
        "__enabled": True,
        "Flags": 0,
        "DetectRange": 30,
        "Height": height,
        "OpenAngle": open_angle,
        "Slide": slide,
        "SlideX": slide_x,
        "SlideY": 0,
        "Speed": 4,
        "StartOpen": False,
        "Width": width,
    }
    pivot = make_object(gid(f"map:{group.key}:{key}"), name, pos=pivot_pos, rot=rot, components=[door_comp], children=[leaf])
    group.add(pivot)


# ---------------------------------------------------------------------------
# Build the map prefab
# ---------------------------------------------------------------------------

def build_prefab():
    root_guid = gid("prefab:root:test_ground_map")
    root = make_object(root_guid, "Test Ground Map")

    groups = {}

    def group(name, key=None):
        g = Group(name, key)
        groups[g.key] = g
        root["Children"].append(g.obj)
        return g

    floor_g = group("Floor", "floor")
    perimeter_g = group("Perimeter", "perimeter")
    building_g = group("Roofed Building", "building")
    roofless_g = group("Roofless Rooms", "roofless")
    stairs_g = group("Stairs & Deck", "stairs")
    ladder_g = group("Ladder", "ladder")
    low_g = group("Low Clearance", "low")
    props_g = group("Props", "props")
    doors_g = group("Doors", "doors")
    lights_g = group("Lighting", "lighting")
    spawn_g = group("Spawn", "spawn")

    # -- Floor: 4096 x 3072, 512 x 512 x 16 tiles, top surface at z = 0 ----------
    for col in range(8):
        for row in range(6):
            cx = -2048 + 256 + col * 512
            cy = -1536 + 256 + row * 512
            if 5 <= col <= 7 and 0 <= row <= 1:
                mat = M_METAL_60            # south-east stairs zone
            elif col <= 2 and 1 <= row <= 3:
                mat = M_FLOOR_B             # roofed building zone
            elif 5 <= col <= 7 and 4 <= row <= 5:
                mat = M_NONMETAL_60         # roofless rooms zone
            else:
                mat = M_FLOOR_B if (col + row) % 2 else M_FLOOR_A
            add_box(floor_g, f"tile_c{col}_r{row}", f"Floor_{col}_{row}",
                    (cx, cy, -8.0), (512.0, 512.0, 16.0), mat)

    # Spawn pad over the tile seam at the origin (CharacterLab spawns at 0,0,0).
    add_box(spawn_g, "spawn_pad", "Spawn Pad", (0.0, 0.0, 2.0), (180.0, 180.0, 4.0), M_METAL_40)

    # -- Perimeter walls: 16 thick, 200 high ------------------------------------
    # South / north walls along X (centre y = +-1528), east / west along Y (centre x = +-2040).
    add_wall_run(perimeter_g, "perim_south", "Perimeter_South", "x", -1528.0, -2048.0, 2048.0, 16.0, 0.0, 200.0, M_WALL_128)
    add_wall_run(perimeter_g, "perim_north", "Perimeter_North", "x", 1528.0, -2048.0, 2048.0, 16.0, 0.0, 200.0, M_WALL_128)
    add_wall_run(perimeter_g, "perim_west", "Perimeter_West", "y", -2040.0, -1520.0, 1520.0, 16.0, 0.0, 200.0, M_WALL_128)
    add_wall_run(perimeter_g, "perim_east", "Perimeter_East", "y", 2040.0, -1520.0, 1520.0, 16.0, 0.0, 200.0, M_WALL_128)

    # -- Roofed building: x[-1900, -700], y[-1100, 500], wall height 180 ---------
    bz_top = 180.0
    bt = 16.0
    # West wall (x centre -1892)
    add_wall_run(building_g, "b_west", "Roofed_WestWall", "y", -1892.0, -1100.0, 500.0, bt, 0.0, bz_top, M_WALL_112)
    # East wall (x centre -708), two door openings at y = -760 and y = 60.
    add_wall_run(building_g, "b_east_a", "Roofed_EastWall_S", "y", -708.0, -1100.0, -804.0, bt, 0.0, bz_top, M_WALL_112)
    add_wall_run(building_g, "b_east_b", "Roofed_EastWall_M", "y", -708.0, -716.0, 16.0, bt, 0.0, bz_top, M_WALL_112)
    add_wall_run(building_g, "b_east_c", "Roofed_EastWall_N", "y", -708.0, 104.0, 500.0, bt, 0.0, bz_top, M_WALL_112)
    # South wall (y centre -1092) and north wall (y centre 492), between west/east walls.
    add_wall_run(building_g, "b_south", "Roofed_SouthWall", "x", -1092.0, -1884.0, -716.0, bt, 0.0, bz_top, M_WALL_112)
    add_wall_run(building_g, "b_north", "Roofed_NorthWall", "x", 492.0, -1884.0, -716.0, bt, 0.0, bz_top, M_WALL_112)
    # Interior partition at y = -300 with sliding door at x = -1300.
    add_wall_run(building_g, "b_part_a", "Roofed_Partition_W", "x", -300.0, -1884.0, -1344.0, bt, 0.0, bz_top, M_WALL_96)
    add_wall_run(building_g, "b_part_b", "Roofed_Partition_E", "x", -300.0, -1256.0, -716.0, bt, 0.0, bz_top, M_WALL_96)

    # Roof slab: z 180..196, slight overhang, split into panels.
    roof_xs = [-1908.0, -1504.0, -1100.0, -696.0]
    roof_ys = [-1108.0, -704.0, -300.0, 104.0, 508.0]
    for ix in range(len(roof_xs) - 1):
        for iy in range(len(roof_ys) - 1):
            x0, x1 = roof_xs[ix], roof_xs[ix + 1]
            y0, y1 = roof_ys[iy], roof_ys[iy + 1]
            add_box(building_g, f"roof_{ix}_{iy}", f"Roof_{ix}_{iy}",
                    ((x0 + x1) / 2, (y0 + y1) / 2, 188.0), (x1 - x0, y1 - y0, 16.0), M_METAL_60)

    # Doors in the building.
    add_door(doors_g, "door_east_s", "Door_SouthRoom", -708.0, -760.0, "y", wall_top=bz_top, wall_mat=M_WALL_112, open_angle=95.0)
    add_door(doors_g, "door_east_n", "Door_NorthRoom", -708.0, 60.0, "y", wall_top=bz_top, wall_mat=M_WALL_112, open_angle=95.0)
    add_door(doors_g, "door_partition", "Door_Partition_Slide", -1300.0, -300.0, "x", wall_top=bz_top, wall_mat=M_WALL_96, slide=True, slide_x=-82.0)

    # Interior point lights (roof blocks the sun).
    for i, (lx, ly) in enumerate([(-1300.0, -694.0), (-1300.0, 96.0)]):
        lights_g.add(make_object(gid(f"map:lighting:building_{i}"), f"Building Light {i + 1}", pos=(lx, ly, 158.0),
                                 tags="light", components=[point_light(gid(f"map:lighting:building_{i}:pl"))]))

    # -- Roofless rooms: x[400, 1800], y[400, 1400], wall height 130 -------------
    rz_top = 130.0
    add_wall_run(roofless_g, "r_west", "Roofless_WestWall", "y", 408.0, 416.0, 1384.0, bt, 0.0, rz_top, M_WALL_96)
    add_wall_run(roofless_g, "r_east", "Roofless_EastWall", "y", 1792.0, 416.0, 1384.0, bt, 0.0, rz_top, M_WALL_96)
    add_wall_run(roofless_g, "r_south_a", "Roofless_SouthWall_W", "x", 408.0, 416.0, 656.0, bt, 0.0, rz_top, M_WALL_96)
    add_wall_run(roofless_g, "r_south_b", "Roofless_SouthWall_E", "x", 408.0, 744.0, 1784.0, bt, 0.0, rz_top, M_WALL_96)
    add_wall_run(roofless_g, "r_north", "Roofless_NorthWall", "x", 1392.0, 416.0, 1784.0, bt, 0.0, rz_top, M_WALL_96)
    add_wall_run(roofless_g, "r_mid_a", "Roofless_MidWall_S", "y", 1080.0, 416.0, 856.0, bt, 0.0, rz_top, M_WALL_96)
    add_wall_run(roofless_g, "r_mid_b", "Roofless_MidWall_N", "y", 1080.0, 944.0, 1384.0, bt, 0.0, rz_top, M_WALL_96)

    add_door(doors_g, "door_roofless_a", "Door_RooflessA", 700.0, 408.0, "x", wall_top=rz_top, wall_mat=M_WALL_96, open_angle=95.0)
    add_door(doors_g, "door_roofless_b", "Door_RooflessB_Slide", 1080.0, 900.0, "y", wall_top=rz_top, wall_mat=M_WALL_96, slide=True, slide_x=-82.0)

    # -- Wide staircase (10 steps, 15 rise / 30 run, 160 wide) -> deck z=150 -----
    step_w = 160.0
    step_y = -600.0
    for i in range(10):
        top = 15.0 * (i + 1)
        x0 = 800.0 + 30.0 * i
        add_box(stairs_g, f"step_{i}", f"WideStair_Step_{i + 1:02d}",
                (x0 + 15.0, step_y, top / 2.0), (30.0, step_w, top), M_NONMETAL_50)

    # Deck: x[1100, 1900], y[-800, -400], top z=150, slab 14 thick, grating panels.
    for i in range(4):
        x0 = 1100.0 + 200.0 * i
        add_box(stairs_g, f"deck_{i}", f"Deck_Grating_{i + 1}",
                (x0 + 100.0, -600.0, 143.0), (200.0, 400.0, 14.0), M_GRATING)
    # Deck support pillars.
    for ix, px in enumerate([1110.0, 1500.0, 1890.0]):
        for iy, py in enumerate([-790.0, -600.0, -410.0]):
            add_box(stairs_g, f"pillar_{ix}_{iy}", f"Deck_Pillar_{ix}_{iy}",
                    (px, py, 68.0), (16.0, 16.0, 136.0), M_METAL_40)

    # Deck railings (54 high) with gaps for the ramp (x 1290..1410) and the stairs (west, y -680..-520).
    add_railing(stairs_g, "rail_north", "x", -404.0, 1100.0, 1900.0, 150.0, 54.0)
    add_railing(stairs_g, "rail_east", "y", 1896.0, -800.0, -400.0, 150.0, 54.0)
    add_railing(stairs_g, "rail_south_w", "x", -796.0, 1100.0, 1290.0, 150.0, 54.0)
    add_railing(stairs_g, "rail_south_e", "x", -796.0, 1410.0, 1900.0, 150.0, 54.0)
    add_railing(stairs_g, "rail_west_s", "y", 1104.0, -800.0, -680.0, 150.0, 54.0)
    add_railing(stairs_g, "rail_west_n", "y", 1104.0, -520.0, -400.0, 150.0, 54.0)

    # -- Ramp: x[1290,1410], y[-1250,-800], rise 150 (18.43 deg) -----------------
    rise, run = 150.0, 450.0
    slope_len = math.hypot(run, rise)
    theta = math.atan2(rise, run)
    ramp_rot = quat_pitch_x(theta)
    sin_t, cos_t = math.sin(theta), math.cos(theta)
    ramp_center = (1350.0, -1025.0 + sin_t * 7.0, 75.0 - cos_t * 7.0)
    add_box(stairs_g, "ramp_slab", "Ramp_Slab", ramp_center, (120.0, slope_len, 14.0), M_NONMETAL_70, rot=ramp_rot)
    for side, dx in (("w", -57.0), ("e", 57.0)):
        cc = (ramp_center[0] + dx, ramp_center[1] - 14.0 * sin_t, ramp_center[2] + 14.0 * cos_t)
        add_box(stairs_g, f"ramp_curb_{side}", f"Ramp_Side_{side.upper()}", cc, (6.0, slope_len, 14.0), M_METAL_20, rot=ramp_rot)

    # -- Narrow steep stairs (6 steps, 16 rise / 26 run, 70 wide) -> platform z=96
    for i in range(6):
        top = 16.0 * (i + 1)
        y0 = -1400.0 + 26.0 * i
        add_box(stairs_g, f"nstep_{i}", f"NarrowStair_Step_{i + 1}",
                (600.0, y0 + 13.0, top / 2.0), (70.0, 26.0, top), M_NONMETAL_60)
    # Platform x[480,720], y[-1244,-1080], top z=96, slab 12 thick.
    add_box(stairs_g, "nplat", "NarrowPlatform", (600.0, -1162.0, 90.0), (240.0, 164.0, 12.0), M_METAL_50)
    for ix, px in enumerate([492.0, 708.0]):
        for iy, py in enumerate([-1236.0, -1088.0]):
            add_box(stairs_g, f"nplat_post_{ix}_{iy}", f"NarrowPlatform_Leg_{ix}_{iy}",
                    (px, py, 42.0), (12.0, 12.0, 84.0), M_METAL_40)
    # Platform railings, 48 high, gap on the south edge for the stairs.
    add_railing(stairs_g, "nrail_north", "x", -1084.0, 480.0, 720.0, 96.0, 48.0, spacing=80.0)
    add_railing(stairs_g, "nrail_west", "y", 484.0, -1244.0, -1080.0, 96.0, 48.0, spacing=80.0)
    add_railing(stairs_g, "nrail_east", "y", 716.0, -1244.0, -1080.0, 96.0, 48.0, spacing=80.0)
    add_railing(stairs_g, "nrail_south_w", "x", -1240.0, 480.0, 565.0, 96.0, 48.0, spacing=80.0)
    add_railing(stairs_g, "nrail_south_e", "x", -1240.0, 635.0, 720.0, 96.0, 48.0, spacing=80.0)

    # -- Ladder panel on the deck's south face (tagged "ladder" for TouchingLadder)
    add_box(ladder_g, "ladder_panel", "Ladder Panel", (1690.0, -808.0, 75.0), (80.0, 16.0, 150.0), M_METAL_30, tags="ladder")
    for i, z in enumerate([12.0 + 15.0 * k for k in range(9)]):
        add_box(ladder_g, f"ladder_rung_{i}", f"Ladder Rung {i + 1}", (1690.0, -818.0, z), (68.0, 4.0, 5.0),
                M_METAL_10, collider=False)

    # -- Low clearance / crouch tunnel: slab underside z=54, x[-560,-420], y[-1100,-700]
    add_box(low_g, "slab", "LowClearance Slab", (-490.0, -900.0, 62.0), (140.0, 400.0, 16.0), M_METAL_40)
    for ix, px in enumerate([-553.0, -427.0]):
        for iy, py in enumerate([-1093.0, -707.0]):
            add_box(low_g, f"post_{ix}_{iy}", f"LowClearance Post {ix}_{iy}",
                    (px, py, 27.0), (14.0, 14.0, 54.0), M_METAL_20)

    # -- Props ---------------------------------------------------------------
    def crate(key, name, x, y, sx, sy, sz, mat=None, z0=0.0, yaw=0.0):
        rot = quat_yaw(yaw) if yaw else QUAT_ID
        add_box(props_g, key, name, (x, y, z0 + sz / 2.0), (sx, sy, sz), mat or M_NONMETAL_40, rot=rot)

    # Roofed building, south room (x -1884..-716, y -1084..-308).
    crate("s_crate_a", "South Room Crate A", -1760.0, -980.0, 64.0, 64.0, 64.0, M_NONMETAL_40)
    crate("s_crate_b", "South Room Crate B", -1758.0, -978.0, 52.0, 52.0, 52.0, M_NONMETAL_50, z0=64.0, yaw=18.0)
    crate("s_crate_c", "South Room Crate C", -1630.0, -980.0, 80.0, 56.0, 46.0, M_NONMETAL_60, yaw=-10.0)
    crate("s_crate_d", "South Room Metal Crate", -1760.0, -520.0, 70.0, 70.0, 70.0, M_METAL_50)
    crate("s_crate_e", "South Room Crate E", -1640.0, -560.0, 54.0, 54.0, 54.0, M_NONMETAL_50)
    # Table in the south room.
    crate("s_table_top", "South Room Table Top", -1020.0, -960.0, 150.0, 74.0, 8.0, M_METAL_50, z0=44.0)
    for ix, tx in enumerate([-1084.0, -956.0]):
        for iy, ty in enumerate([-988.0, -932.0]):
            crate(f"s_table_leg_{ix}_{iy}", f"South Room Table Leg {ix}_{iy}", tx, ty, 8.0, 8.0, 44.0, M_METAL_30)

    # Roofed building, north room (x -1884..-716, y -292..484).
    crate("n_crate_a", "North Room Crate A", -1700.0, 340.0, 72.0, 72.0, 72.0, M_NONMETAL_40)
    crate("n_crate_b", "North Room Crate B", -1696.0, 336.0, 50.0, 50.0, 50.0, M_NONMETAL_60, z0=72.0, yaw=24.0)
    crate("n_crate_c", "North Room Metal Crate", -1560.0, 360.0, 62.0, 62.0, 62.0, M_METAL_50)
    crate("n_crate_d", "North Room Crate D", -1700.0, -150.0, 78.0, 58.0, 52.0, M_NONMETAL_50, yaw=8.0)
    crate("n_table_top", "North Room Table Top", -980.0, 330.0, 140.0, 70.0, 8.0, M_METAL_50, z0=44.0)
    for ix, tx in enumerate([-1040.0, -920.0]):
        for iy, ty in enumerate([355.0, 305.0]):
            crate(f"n_table_leg_{ix}_{iy}", f"North Room Table Leg {ix}_{iy}", tx, ty, 8.0, 8.0, 44.0, M_METAL_30)

    # Roofless Room A (x 416..1072, y 416..1384).
    crate("ra_crate_a", "Roofless A Crate A", 560.0, 620.0, 64.0, 64.0, 64.0, M_NONMETAL_40)
    crate("ra_crate_b", "Roofless A Crate B", 562.0, 618.0, 46.0, 46.0, 46.0, M_NONMETAL_60, z0=64.0, yaw=-20.0)
    crate("ra_crate_c", "Roofless A Crate C", 900.0, 1270.0, 84.0, 68.0, 56.0, M_NONMETAL_50, yaw=6.0)
    crate("ra_crate_d", "Roofless A Metal Crate", 520.0, 1200.0, 62.0, 62.0, 62.0, M_METAL_50)
    crate("ra_crate_e", "Roofless A Crate E", 640.0, 1300.0, 56.0, 56.0, 56.0, M_NONMETAL_40)

    # Roofless Room B (x 1088..1784, y 416..1384).
    crate("rb_crate_a", "Roofless B Crate A", 1500.0, 560.0, 70.0, 70.0, 70.0, M_NONMETAL_40)
    crate("rb_crate_b", "Roofless B Crate B", 1502.0, 558.0, 48.0, 48.0, 48.0, M_NONMETAL_60, z0=70.0, yaw=28.0)
    crate("rb_crate_c", "Roofless B Crate C", 1640.0, 1180.0, 92.0, 70.0, 70.0, M_NONMETAL_50, yaw=-6.0)
    # Jump-height blocks in Room B: 24 / 40 / 56 high.
    crate("rb_jump_a", "Roofless B Jump Block 24", 1400.0, 1220.0, 60.0, 60.0, 24.0, M_METAL_50)
    crate("rb_jump_b", "Roofless B Jump Block 40", 1466.0, 1220.0, 60.0, 60.0, 40.0, M_METAL_50)
    crate("rb_jump_c", "Roofless B Jump Block 56", 1532.0, 1220.0, 60.0, 60.0, 56.0, M_METAL_50)

    # Plaza jump blocks (south of spawn, clear of the spawn radius).
    for i, h in enumerate([16.0, 24.0, 36.0, 54.0, 72.0]):
        crate(f"jump_{i}", f"Jump Block {int(h)}", 100.0 + 60.0 * i, -450.0, 50.0, 50.0, h,
              M_NONMETAL_50 if i % 2 == 0 else M_NONMETAL_70)
    # A few extra crates near the tunnel, west of the central walkway.
    crate("p_crate_a", "Plaza Crate A", -660.0, -1290.0, 64.0, 64.0, 64.0, M_NONMETAL_40)
    crate("p_crate_b", "Plaza Crate B", -662.0, -1288.0, 48.0, 48.0, 48.0, M_NONMETAL_60, z0=64.0, yaw=12.0)
    crate("p_crate_c", "Plaza Metal Crate", 360.0, -1320.0, 70.0, 70.0, 70.0, M_METAL_50)

    # Prefab root metadata expected by modern s&box prefab files.
    root["__properties"] = {
        "NetworkInterpolation": True,
        "TimeScale": 1,
        "WantsSystemScene": True,
        "Metadata": {},
        "NavMesh": {
            "Enabled": False,
            "IncludeStaticBodies": True,
            "IncludeKeyframedBodies": True,
            "EditorAutoUpdate": True,
            "AgentHeight": 64,
            "AgentRadius": 16,
            "AgentStepSize": 18,
            "AgentMaxSlope": 40,
            "ExcludedBodies": "",
            "IncludedBodies": "",
        },
    }
    root["__variables"] = []

    return root


# ---------------------------------------------------------------------------
# Scene objects (Sun, Skybox, Camera, Scene Information, Prefab instance)
# ---------------------------------------------------------------------------

def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def dot(a, b):
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]


def normalize(v):
    l = math.sqrt(dot(v, v))
    return (v[0] / l, v[1] / l, v[2] / l)


def quat_from_axes(x_axis, y_axis, z_axis):
    m00, m10, m20 = x_axis
    m01, m11, m21 = y_axis
    m02, m12, m22 = z_axis
    tr = m00 + m11 + m22
    if tr > 0:
        s = math.sqrt(tr + 1.0) * 2
        w = 0.25 * s
        x = (m21 - m12) / s
        y = (m02 - m20) / s
        z = (m10 - m01) / s
    elif m00 > m11 and m00 > m22:
        s = math.sqrt(1.0 + m00 - m11 - m22) * 2
        w = (m21 - m12) / s
        x = 0.25 * s
        y = (m01 + m10) / s
        z = (m02 + m20) / s
    elif m11 > m22:
        s = math.sqrt(1.0 + m11 - m00 - m22) * 2
        w = (m02 - m20) / s
        x = (m01 + m10) / s
        y = 0.25 * s
        z = (m12 + m21) / s
    else:
        s = math.sqrt(1.0 + m22 - m00 - m11) * 2
        w = (m10 - m01) / s
        x = (m02 + m20) / s
        y = (m12 + m21) / s
        z = 0.25 * s
    return (x, y, z, w)


def look_at_quat(eye, target):
    f = normalize((target[0] - eye[0], target[1] - eye[1], target[2] - eye[2]))
    y_axis = normalize(cross((0.0, 0.0, 1.0), f))
    z_axis = cross(f, y_axis)
    return quat_from_axes(f, y_axis, z_axis)


def build_scene(prefab_root):
    scene_guid = gid("scene:test_ground")
    scene_objects = []

    # -- Scene Information + CharacterLab (same setup as character_lab.scene) --
    info = make_object(
        gid("scene:info"), "Scene Information",
        components=[
            {
                "__type": "Sandbox.SceneInformation",
                "__guid": gid("scene:info:si"),
                "__enabled": True,
                "Flags": 0,
                "Author": None,
                "Changes": None,
                "Description": "",
                "Group": None,
                "OnComponentDestroy": None,
                "OnComponentDisabled": None,
                "OnComponentEnabled": None,
                "OnComponentFixedUpdate": None,
                "OnComponentStart": None,
                "OnComponentUpdate": None,
                "SceneTags": "",
                "Title": "Test Ground",
                "Version": None,
            },
            {
                "__type": "Roleplay.CharacterLab",
                "__guid": gid("scene:info:lab"),
                "__enabled": True,
                "Flags": 0,
                "OnComponentDestroy": None,
                "OnComponentDisabled": None,
                "OnComponentEnabled": None,
                "OnComponentFixedUpdate": None,
                "OnComponentStart": None,
                "OnComponentUpdate": None,
                "SampleStock": True,
            },
        ],
    )
    scene_objects.append(info)

    # -- Sun -----------------------------------------------------------------
    sun = make_object(
        gid("scene:sun"), "Sun",
        rot=(-0.0729314983, 0.482239604, 0.130543306, 0.863182724),
        tags="light_directional,light",
        components=[
            {
                "__type": "Sandbox.DirectionalLight",
                "__guid": gid("scene:sun:dl"),
                "__enabled": True,
                "Flags": 0,
                "__version": 1,
                "ContactShadows": True,
                "Contribution": "Diffuse, Specular, Transmissive",
                "FogMode": "Enabled",
                "FogStrength": 1,
                "IncludeStaticShadowCasters": False,
                "Intensity": 1,
                "LightColor": "0.94419,0.97767,1,1",
                "MixedShadows": False,
                "OnComponentDestroy": None,
                "OnComponentDisabled": None,
                "OnComponentEnabled": None,
                "OnComponentFixedUpdate": None,
                "OnComponentStart": None,
                "OnComponentUpdate": None,
                "ShadowBias": 0,
                "ShadowCascadeCount": 4,
                "ShadowCascadeSplitRatio": 0.91,
                "ShadowHardness": 0,
                "Shadows": True,
                "SkyColor": "0.2532,0.32006,0.35349,1",
                "Temperature": 6500,
                "Visualizer": {},
            }
        ],
    )
    scene_objects.append(sun)

    # -- 2D Skybox + EnvmapProbe --------------------------------------------
    skybox = make_object(
        gid("scene:skybox"), "2D Skybox", tags="skybox",
        components=[
            {
                "__type": "Sandbox.SkyBox2D",
                "__guid": gid("scene:skybox:sky"),
                "__enabled": True,
                "Flags": 0,
                "OnComponentDestroy": None,
                "OnComponentDisabled": None,
                "OnComponentEnabled": None,
                "OnComponentFixedUpdate": None,
                "OnComponentStart": None,
                "OnComponentUpdate": None,
                "SkyIndirectLighting": True,
                "SkyMaterial": {
                    "Id": "e05fd285-6edd-4c7b-9b31-8a41a0265c3e",
                    "Path": "materials/skybox/skybox_day_01.vmat",
                },
                "Tint": "1,1,1,1",
            },
            {
                "__type": "Sandbox.EnvmapProbe",
                "__guid": gid("scene:skybox:env"),
                "__enabled": True,
                "Flags": 0,
                "__version": 2,
                "BakedTexture": None,
                "Bounds": {"Mins": "-512,-512,-512", "Maxs": "512,512,512"},
                "ContactHardening": True,
                "DelayBetweenUpdates": 0.1,
                "Feathering": 0.02,
                "FrameInterval": 5,
                "MaxDistance": 512,
                "Mode": "CustomTexture",
                "MultiBounce": False,
                "OnComponentDestroy": None,
                "OnComponentDisabled": None,
                "OnComponentEnabled": None,
                "OnComponentFixedUpdate": None,
                "OnComponentStart": None,
                "OnComponentUpdate": None,
                "Priority": 0,
                "Projection": "Box",
                "RenderExcludeTags": "",
                "Resolution": "Small",
                "Texture": "textures/cubemaps/default2.vtex",
                "TintColor": "1,1,1,1",
                "UpdateStrategy": "OnEnabled",
                "ZFar": 4096,
                "ZNear": 16,
            },
        ],
    )
    scene_objects.append(skybox)

    # -- Overview camera -----------------------------------------------------
    cam_pos = (420.0, -1980.0, 980.0)
    cam_rot = look_at_quat(cam_pos, (0.0, 60.0, 40.0))
    camera = make_object(
        gid("scene:camera"), "Camera", pos=cam_pos, rot=cam_rot,
        components=[
            {
                "__type": "Sandbox.CameraComponent",
                "__guid": gid("scene:camera:cc"),
                "__enabled": True,
                "Flags": 0,
                "BackgroundColor": "0.33333,0.46275,0.52157,1",
                "ClearFlags": "All",
                "DisableAntiAliasing": False,
                "EnablePostProcessing": True,
                "FieldOfView": 60,
                "FovAxis": "Horizontal",
                "IsMainCamera": True,
                "OnComponentDestroy": None,
                "OnComponentDisabled": None,
                "OnComponentEnabled": None,
                "OnComponentFixedUpdate": None,
                "OnComponentStart": None,
                "OnComponentUpdate": None,
                "Orthographic": False,
                "OrthographicHeight": 1204,
                "PostProcessAnchor": None,
                "Priority": 1,
                "RenderExcludeTags": "",
                "RenderTags": "",
                "RenderTexture": None,
                "TargetEye": "None",
                "Viewport": "0,0,1,1",
                "ZFar": 10000,
                "ZNear": 10,
            },
            {
                "__type": "Sandbox.Bloom",
                "__guid": gid("scene:camera:bloom"),
                "__enabled": True,
                "Flags": 0,
                "__version": 1,
                "Mode": "Additive",
                "OnComponentDestroy": None,
                "OnComponentDisabled": None,
                "OnComponentEnabled": None,
                "OnComponentFixedUpdate": None,
                "OnComponentStart": None,
                "OnComponentUpdate": None,
                "Saturation": 1,
                "Scatter": 0.7,
                "SoftKnee": 0.5,
                "Strength": 0.5,
                "Threshold": 1.25,
                "Tint": "1,1,1,1",
            },
            {
                "__type": "Sandbox.Tonemapping",
                "__guid": gid("scene:camera:tone"),
                "__enabled": True,
                "Flags": 0,
                "__version": 3,
                "AutoExposureEnabled": True,
                "CurveMaterial": None,
                "ExposureCompensation": 0,
                "ExposureMethod": "RGB",
                "MaximumExposure": 2,
                "MinimumExposure": 1,
                "Mode": "HableFilmic",
                "OnComponentDestroy": None,
                "OnComponentDisabled": None,
                "OnComponentEnabled": None,
                "OnComponentFixedUpdate": None,
                "OnComponentStart": None,
                "OnComponentUpdate": None,
                "Rate": 1,
            },
            {
                "__type": "Sandbox.Sharpen",
                "__guid": gid("scene:camera:sharp"),
                "__enabled": True,
                "Flags": 0,
                "OnComponentDestroy": None,
                "OnComponentDisabled": None,
                "OnComponentEnabled": None,
                "OnComponentFixedUpdate": None,
                "OnComponentStart": None,
                "OnComponentUpdate": None,
                "Scale": 0.2,
                "TexelSize": 1,
            },
        ],
    )
    scene_objects.append(camera)

    # -- Prefab instance -----------------------------------------------------
    prefab_asset_guid = gid("prefab:asset:test_ground_map")
    instance_guid = gid("scene:instance:test_ground_map")
    mapping = {}

    def collect(obj):
        mapping[obj["__guid"]] = gid("scene:inst:" + obj["__guid"])
        for comp in obj.get("Components", []):
            mapping[comp["__guid"]] = gid("scene:inst:" + comp["__guid"])
        for child in obj.get("Children", []):
            collect(child)

    collect(prefab_root)
    mapping[prefab_root["__guid"]] = instance_guid

    instance = {
        "__guid": instance_guid,
        "__version": 2,
        "__Prefab": {
            "Id": prefab_asset_guid,
            "Path": "prefabs/test_ground_map.prefab",
        },
        "__PrefabInstancePatch": {
            "AddedObjects": [],
            "RemovedObjects": [],
            "PropertyOverrides": [],
            "MovedObjects": [],
        },
        "__PrefabIdToInstanceId": mapping,
    }
    scene_objects.append(instance)

    scene = {
        "__guid": scene_guid,
        "GameObjects": scene_objects,
        "SceneProperties": {
            "NetworkInterpolation": True,
            "PhysicsMode": "Physics3D",
            "TimeScale": 1,
            "WantsSystemScene": True,
            "Metadata": {
                "Title": "Test Ground",
                "Description": "Dev-material test ground map (prefab instance): roofed rooms, roofless rooms, doors, stairs, ramp, ladder, crouch tunnel and props.",
            },
            "NavMesh": {
                "Enabled": False,
                "IncludeStaticBodies": True,
                "IncludeKeyframedBodies": True,
                "EditorAutoUpdate": True,
                "AgentHeight": 64,
                "AgentRadius": 16,
                "AgentStepSize": 18,
                "AgentMaxSlope": 40,
                "GenerateLinks": False,
                "AgentMaxDrop": 192,
                "AgentMaxJumpDistance": 250,
                "AgentMaxJumpHeight": 80,
                "ExcludedBodies": "",
                "IncludedBodies": "",
                "DeferGeneration": False,
                "CustomBounds": False,
            },
        },
        "ResourceVersion": 3,
        "Title": "Test Ground",
        "Description": "Dev-material test ground map (prefab instance): roofed rooms, roofless rooms, doors, stairs, ramp, ladder, crouch tunnel and props.",
        "__references": [],
        "__version": 3,
    }
    return scene, prefab_asset_guid, scene_guid, mapping


def validate_prefab(root):
    seen = set()
    counts = {"objects": 0, "components": 0}

    def walk(obj):
        counts["objects"] += 1
        assert obj["__guid"] not in seen, f"duplicate prefab guid {obj['__guid']}"
        seen.add(obj["__guid"])
        for comp in obj.get("Components", []):
            counts["components"] += 1
            assert comp["__guid"] not in seen, f"duplicate component guid {comp['__guid']}"
            seen.add(comp["__guid"])
        for child in obj.get("Children", []):
            walk(child)

    walk(root)
    return counts


def main():
    prefab_root = build_prefab()
    counts = validate_prefab(prefab_root)
    scene, prefab_asset_guid, scene_guid, mapping = build_scene(prefab_root)

    assert len(set(mapping.values())) == len(mapping), "prefab instance mapping is not one-to-one"
    assert len(mapping) == counts["objects"] + counts["components"]

    os.makedirs(os.path.dirname(PREFAB_PATH), exist_ok=True)
    os.makedirs(os.path.dirname(SCENE_PATH), exist_ok=True)

    prefab_doc = {
        "RootObject": prefab_root,
        "ResourceVersion": 2,
        "ShowInMenu": False,
        "MenuPath": None,
        "MenuIcon": None,
        "DontBreakAsTemplate": False,
        "__references": [],
        "__version": 2,
    }
    with open(PREFAB_PATH, "w", encoding="utf-8", newline="\n") as f:
        json.dump(prefab_doc, f, ensure_ascii=False, indent=2)
    with open(PREFAB_META, "w", encoding="utf-8", newline="\n") as f:
        json.dump({"guid": prefab_asset_guid}, f, indent=2)
    with open(SCENE_PATH, "w", encoding="utf-8", newline="\n") as f:
        json.dump(scene, f, ensure_ascii=False, indent=2)
    with open(SCENE_META, "w", encoding="utf-8", newline="\n") as f:
        json.dump({"guid": scene_guid}, f, indent=2)

    print(f"Prefab: {PREFAB_PATH} ({counts['objects']} objects, {counts['components']} components)")
    print(f"Scene:  {SCENE_PATH} (prefab asset guid {prefab_asset_guid}, instance {len(mapping)} mapped ids)")


if __name__ == "__main__":
    main()
