"""Bake authored combat choreography and the layered Human graph. Python 3, numpy, scipy.
Run from any directory with FACEPUNCH_ENGINE pointing at s&box. Units are inches.
human_bind.json is a snapshot of human.skel Bones (name, parent, local XYZ, quaternion XYZW).
"""

import json
import os
import sys
import uuid
from math import pi, sin
from pathlib import Path

import numpy as np
from scipy.interpolate import PchipInterpolator
from scipy.spatial.transform import Rotation as R

from bf2_holdtypes import BF2_FIRE_TIMEOUTS, BF2_HOLDTYPES, BF2_RELOAD_TIMEOUTS, Bf2Retargeter, export_all_bf2
from bf2_locomotion import GAITS, POINTS, SIDE, export_locomotion

TOOLS = Path(__file__).resolve().parent
ASSETS = TOOLS.parent / "Assets"
OUT = ASSETS / "models/animations/clone_combat"
PAD = ASSETS / "models/items/datapad/animations"
ENGINE = Path(os.environ["FACEPUNCH_ENGINE"]) / "addons/citizen/Assets"
BONES = json.loads((TOOLS / "human_bind.json").read_text())
FPS = 30
TICKS = 46186158000 // FPS
V = np.array


def guid(key):
    return str(uuid.uuid5(uuid.NAMESPACE_URL, "roleplay/clone_combat/" + key))


def asset(path, data):
    meta = path.with_name(path.name + ".meta")
    for target, text in [(meta, json.dumps({"guid": guid(path.name)}, indent=2) + "\n"), (path, data)]:
        if not target.exists() or target.read_text(encoding="utf-8") != text:
            target.write_text(text, encoding="utf-8", newline="\n")


def fbx(frames):
    """FBX 7.4, Z-up. Bake continuous local Euler curves, no mesh or constraints."""
    last = TICKS * (len(frames) - 1)
    times = ",".join(str(i * TICKS) for i in range(len(frames)))
    links = ['C: "OO",2,1']
    lines = [
        f"""; FBX 7.4.0 project file
FBXHeaderExtension:  {{
 FBXHeaderVersion: 1003
 FBXVersion: 7400
}}
GlobalSettings:  {{
 Version: 1000
 Properties70:  {{
  P: "UpAxis", "int", "Integer", "",2
  P: "UpAxisSign", "int", "Integer", "",1
  P: "FrontAxis", "int", "Integer", "",1
  P: "FrontAxisSign", "int", "Integer", "",-1
  P: "CoordAxis", "int", "Integer", "",0
  P: "CoordAxisSign", "int", "Integer", "",1
  P: "UnitScaleFactor", "double", "Number", "",1
  P: "TimeMode", "enum", "", "",6
  P: "TimeSpanStart", "KTime", "Time", "",0
  P: "TimeSpanStop", "KTime", "Time", "",{last}
 }}
}}
Objects:  {{
 AnimationStack: 1, "AnimStack::Combat", "" {{
  Properties70: {{
   P: "LocalStart", "KTime", "Time", "",0
   P: "LocalStop", "KTime", "Time", "",{last}
   P: "ReferenceStop", "KTime", "Time", "",{last}
  }}
 }}
 AnimationLayer: 2, "AnimLayer::Base", "" {{ }}
"""
    ]
    for i, (name, parent, t, q) in enumerate(BONES):
        bone = 100 + i
        orientations = R.from_quat([f.get(name, q) for f in frames])
        # Native importer expects centimetres and maps FBX -Y to engine +X.
        t = V(t) * 2.54
        if parent < 0:
            basis = rot(0, -90)
            t = basis.apply(t)
            orientations = basis * orientations
        angles = orientations.as_euler("xyz")
        angles = np.rad2deg(np.unwrap(angles, axis=0))
        fmt = lambda vs: ",".join(f"{v:.8g}" for v in vs)
        lines.append(f""" Model: {bone}, "Model::{name}", "LimbNode" {{
  Version: 232
  Properties70: {{
   P: "Lcl Translation", "Lcl Translation", "", "A",{fmt(t)}
   P: "Lcl Rotation", "Lcl Rotation", "", "A",{fmt(angles[0])}
   P: "Lcl Scaling", "Lcl Scaling", "", "A",1,1,1
  }}
 }}
 NodeAttribute: {bone + 100}, "NodeAttribute::{name}", "LimbNode" {{
  TypeFlags: "Skeleton"
 }}""")
        links.extend([f'C: "OO",{bone},{100 + parent if parent >= 0 else 0}', f'C: "OO",{bone + 100},{bone}'])
        if name not in frames[0]:
            continue
        node = 1000 + 4 * i
        position_key = "hip_position" if name == "pelvis" else name + "_position"
        if position_key in frames[0]:
            positions = V([f[position_key] for f in frames]) * 2.54
            if parent < 0:
                positions = basis.apply(positions)
            translation_node = 2000 + 4 * i
            lines.append(f' AnimationCurveNode: {translation_node}, "AnimCurveNode::T", "" {{\n  Properties70: {{')
            for axis, value in zip("XYZ", positions[0]):
                lines.append(f'   P: "d|{axis}", "Number", "", "A",{value}')
            lines.append("  }\n }")
            links.extend([f'C: "OO",{translation_node},2', f'C: "OP",{translation_node},{bone},"Lcl Translation"'])
            for j, axis in enumerate("XYZ"):
                curve = translation_node + j + 1
                lines.append(f""" AnimationCurve: {curve}, "AnimCurve::", "" {{
  Default: {positions[0,j]}
  KeyVer: 4008
  KeyTime: *{len(frames)} {{ a: {times} }}
  KeyValueFloat: *{len(frames)} {{ a: {fmt(positions[:,j])} }}
  KeyAttrFlags: *1 {{ a: 4 }}
  KeyAttrDataFloat: *4 {{ a: 0,0,0,0 }}
  KeyAttrRefCount: *1 {{ a: {len(frames)} }}
 }}""")
                links.append(f'C: "OP",{curve},{translation_node},"d|{axis}"')
        lines.append(f' AnimationCurveNode: {node}, "AnimCurveNode::R", "" {{\n  Properties70: {{')
        for axis, value in zip("XYZ", angles[0]):
            lines.append(f'   P: "d|{axis}", "Number", "", "A",{value}')
        lines.append("  }\n }")
        links.extend([f'C: "OO",{node},2', f'C: "OP",{node},{bone},"Lcl Rotation"'])
        for j, axis in enumerate("XYZ"):
            curve = node + j + 1
            lines.append(f""" AnimationCurve: {curve}, "AnimCurve::", "" {{
  Default: {angles[0, j]}
  KeyVer: 4008
  KeyTime: *{len(frames)} {{ a: {times} }}
  KeyValueFloat: *{len(frames)} {{ a: {fmt(angles[:, j])} }}
  KeyAttrFlags: *1 {{ a: 4 }}
  KeyAttrDataFloat: *4 {{ a: 0,0,0,0 }}
  KeyAttrRefCount: *1 {{ a: {len(frames)} }}
 }}""")
            links.append(f'C: "OP",{curve},{node},"d|{axis}"')
    return "\n".join(lines + ["}", "Connections: {", *links, "}", ""])


def export(name, frames):
    asset(OUT / (name + ".fbx"), fbx(frames))
    template = (PAD / "datapad_idle.anim").read_text()
    asset(
        OUT / (name + ".anim"),
        template.replace(
            "models/items/datapad/animations/datapad_idle", (OUT / name).relative_to(ASSETS).as_posix()
        ),
    )


def rot(pitch=0, yaw=0, roll=0):
    return R.from_euler("xyz", [roll, pitch, yaw], degrees=True)


def unit(x):
    return x / np.linalg.norm(x)


def frame(x, y):
    x = unit(x)
    z = unit(np.cross(x, y))
    return R.from_matrix(np.column_stack([x, np.cross(z, x), z]))


# Wrist landmarks in the Human model frame, followed by pitch, yaw and roll.
# ADS has its own bracing and head posture. The port hand cradles the barrel.
STANCES = {
    "pistol": ((16, -3, 51, 10, 7, 88), (20, -3.55, 58.2, 5, 7, 87)),
    "dual_pistol": ((16, -10, 52, 10, 2, 81), (20, -4.55, 58.2, 5, 10, 87)),
    "rifle": ((10.5, -11, 50.5, 14, 28, 85), (12.6, -7.65, 55.65, 4.6, 7, 87)),
    "heavy_hip": ((4, -11, 39, 6, 6, 87), (5, -10, 41, -2, 6, 86)),
    "launcher": ((9, -11, 56, -3, 8, 90), (9, -10.5, 57, 0, 8, 90)),
    "throw": ((10, -12, 56, -23, -10, 80), (10, -12, 56, -23, -10, 80)),
    "tool": ((14, -5, 49, 12, 15, 80), (14, -5, 49, 12, 15, 80)),
}
SUPPORT = {
    "rifle": (10.46, 0, 3.17),
    "heavy_hip": (11.464, 0, 7.209),
    "launcher": (6.299, 0, 3.695),
    "bandage": (4.2, .60, .4),
}
GRIP = V([3.65, 0, -1.47])


def z6_vertices():
    path = ASSETS / "models/weapons/republic/z6_rotary_blaster/z6_rotary_blaster.obj"
    with path.open() as src:
        points = V([line.split()[1:4] for line in src if line.startswith("v ")], dtype=float)
    return points[:, [0, 2, 1]] * [39.37, -39.37, 39.37] - [-20.125, 0, -1.067]


Z6_POINTS = z6_vertices()
Z6_FLOOR = .018 - np.min(Z6_POINTS @ rot(54, 9).as_matrix()[2])


def key(t, *keys):
    return PchipInterpolator([k[0] for k in keys], [k[1:] for k in keys])(t).squeeze()


def pose(kind, action, t):
    injector = kind == "injector"
    if injector:
        kind = "tool"
    ads = action.startswith("aim")
    wide_stock = action.startswith("aim_wide")
    carbine = action.startswith("aim_carbine")
    braced = kind == "rifle" and ads and not wide_stock
    tool = kind in ("bandage", "spray")
    right = V(STANCES["tool" if tool else kind][ads], dtype=float)
    if braced:
        # Keep the original fixed stocks. Bring the shorter carbine about five inches
        # closer, tuck the chin, elevate the firing shoulder and cant the sights.
        right = V([6.87 if carbine else 12.45, -9.77 if carbine else -9.87,
                   53.62 if carbine else 53.2, 7.76, 6.21, 64.94])
    if wide_stock:
        right = V([13, -9.1, 54.5, 4.6, 8, 87], dtype=float)
    if kind == "bandage":
        right = V([11, -2.35, 49, 0, 94, 87], dtype=float)
    if kind == "spray":
        right = V([13, 1, 49, 3, 29, 87], dtype=float)
    a = 2 * pi * t
    breath = sin(a) + 0.13 * sin(2 * a)
    right[:3] += V([0.07 * sin(a + 0.7), 0.13 * sin(a), 0.19 * breath])
    right[3:5] += V([0.34 * sin(a + 0.8), 0.24 * sin(a)])
    lean = (10 if kind == "heavy_hip" else 7 if ads else 5) + 0.55 * breath
    yaw = {
        "rifle": -27,
        "launcher": -21,
        "heavy_hip": -22,
        "throw": -19,
        "tool": -12,
        "pistol": -8,
        "dual_pistol": -3,
        "bandage": -12,
        "spray": -12,
    }[kind]
    # The wardrobe speeds (95 / 220 in/s) cycle from right heel strike to the
    # next in 18 / 22 samples. Arm lag and two vertical impulses per stride.
    gait = {"walk": 1, "run": 1.75}.get(action, 0)
    roll = -1.5
    if braced:
        yaw, roll, lean = -24, -10, 10 + .28 * breath
    if gait:
        beat = sin(2 * a - .7)
        yaw += gait * 5.2 * sin(a + .45)
        roll += gait * 2.8 * sin(a - .45)
        lean += gait * (2.1 + 1.25 * beat)
        right += gait * V([.81 * sin(a), .92 * sin(a - .25), .58 * beat,
                          2.4 * sin(2 * a - 1.4), 3.4 * sin(a - .9), 2.8 * sin(a + .25)])
        if kind == "heavy_hip":
            right[:3] += [-1.2, 1.4, 1.8]
        if action == "run":
            right += V([1.7, -.5, -1.3, 8, 5, -6])
            if kind == "heavy_hip":
                right += [-2, 0, 1.7, -6, 0, 0]
    plant = kind == "heavy_hip" and action == "reload"
    load = 0
    seconds = t * 4.6
    reload = action == "reload"
    kick = swap = release = 0
    if action.endswith("fire"):
        kick = key(t, (0, 0), (0.18, 1), (0.42, 0.54), (0.78, -0.07), (1, 0))
        power = {"pistol": 10, "dual_pistol": 12, "rifle": 5, "heavy_hip": 3, "launcher": 8}[kind]
        right += kick * V([-1.35, 0, 0.42, -power, -1.3, -1.6])
        lean -= 1.8 * kick
    elif plant:
        load = key(seconds, (0, 0), (.36, .12), (1.10, .93), (1.35, 1), (3.4, 1), (3.64, .95), (4.32, .04), (4.6, 0))
        yaw = -22 + 15 * load
        lean = 10 + 16 * load
        roll = -1.5 + 6 * load
    elif reload:
        swap = key(t, (0, 0), (0.24, 1), (0.59, 0.87), (0.69, 1), (0.76, 0.8), (1, 0))
        right += swap * V(
            [
                -2 if kind.endswith("pistol") else 1,
                1,
                3 if kind == "heavy_hip" else -2,
                -19 if kind != "launcher" else -6,
                12 if kind != "launcher" else 1,
                25 if kind != "launcher" else 7,
            ]
        )
        yaw += 6 * swap
    elif action == "toss":
        right = key(
            t,
            (0, *right),
            (0.32, -6, -14, 65, -60, -20, 80),
            (0.47, 0, -13, 71, -37, 0, 86),
            (0.62, 18, -6, 64, 5, 11, 101),
            (0.78, 18, -3, 49, 42, 18, 110),
            (1, *right),
        )
        yaw += key(t, (0, 0), (0.3, -23), (0.7, 46), (1, 0))
        release = key(t, (0, 0), (0.48, 0), (0.58, 1), (0.83, 1), (1, 0))
    elif action == "use":
        work = key(t, (0, 0), (0.19, 0.38), (0.42, 1), (0.66, 0.93), (0.8, 0.42), (1, 0))
        right += work * V([6, 1, 4, -14, -7, 7])
        lean += 6 * work

    out, world = {}, {}
    idx = {b[0]: i for i, b in enumerate(BONES)}

    def solve(name, orientation=None, local=None):
        i = idx[name]
        _, j, offset, q = BONES[i]
        p, r = world.get(j, (np.zeros(3), R.identity()))
        orientation = orientation or r * (local or R.from_quat(q))
        world[i] = p + r.apply(offset), orientation
        out[name] = (r.inv() * orientation).as_quat()
        return world[i][0]

    solve("pelvis")
    if plant:
        # Keep both boots planted while the hips drop and the knees travel forward.
        hips = V([-.34 - 2.1 * load, 0, 34.84 - 6.2 * load])
        out["hip_position"] = hips
        world[idx["pelvis"]] = hips, world[idx["pelvis"]][1]
        for side, sign in [("R", -1), ("L", 1)]:
            thigh, shin, ankle = [k + "_" + side for k in ("leg_upper", "leg_lower", "ankle")]
            hip = solve(thigh)
            foot = V([-3.55 if sign < 0 else -.38, -6.25 if sign < 0 else 4.91, 3.39])
            u, v = [np.linalg.norm(BONES[idx[k]][2]) for k in (shin, ankle)]
            axis = unit(foot - hip)
            d = np.linalg.norm(foot - hip)
            along = (u*u - v*v + d*d) / (2*d)
            pole = V([1, sign * .43, 0])
            knee = hip + axis * along + unit(pole - axis * (axis @ pole)) * np.sqrt(u*u - along*along)
            solve(thigh, frame(knee - hip, pole))
            solve(shin, frame(foot - knee, pole))
            solve(ankle, R.from_quat([.7012,.09108,-.36887,.60329] if sign < 0 else [.6496,.27926,-.18993,.68114]))
    for j, weight in enumerate([0.22, 0.58, 1.0]):
        solve("spine_" + str(j), rot(lean * weight, yaw * weight, roll * weight) * rot(-90, 0, -90))
    cant = 10 if wide_stock else 24 if braced else 1
    solve("neck_0", rot(lean + 3, yaw * 0.25, 39 if braced else cant * 1.8) * rot(-67, 0, -90))
    solve("head", rot((20 if braced else 8 if wide_stock else 3) + 19 * load + 14 * swap - 2 * kick, yaw * 0.08 - 7 * swap, cant) * rot(-90, 0, -90))

    # Match the wrist-to-socket calibration in CloneWeaponCatalog. A pistol grip
    # rakes back relative to the bore. The rotary control sits below the forearm.
    pitch, bearing = {
        "rifle": (3, 10),
        "launcher": (-22, 19),
        "heavy_hip": (16, 13),
        "pistol": (0, 9),
        "dual_pistol": (0, 9),
        "throw": (-7, 20),
        "tool": (-10, 18),
        "bandage": (0, -90),
        "spray": (0, -89),
    }[kind]
    weapon = rot(*right[3:]) * rot(0, 7, 87).inv()
    wrist_roll = {"rifle": 90, "pistol": 90, "dual_pistol": 90, "bandage": 180, "spray": 90}.get(kind, 87)
    palm = {"heavy_hip": [3.65, -.43, -1.54], "launcher": [5.25, 0, -1.38],
            "spray": [4.87, 0, -1.61], "bandage": [4.25, 0, -1.45]}.get(kind, GRIP)
    basis = rot(pitch, bearing, wrist_roll)
    trigger_hand = weapon * basis
    grip = right[:3] + trigger_hand.apply(palm)
    if plant:
        # Project every vertex onto the ground normal. The muzzle ring, not
        # the AABB corner, is the lowest point of the tilted cannon.
        angles = key(seconds, (0, 6,-1,0), (.43,16,15,-8), (1.35,54,9,0),
                     (3.4,54,9,0), (4.1,20,16,-7), (4.6,6,-1,0))
        weapon = rot(*angles)
        trigger_hand = weapon * basis
        ground = -np.min(Z6_POINTS @ weapon.as_matrix()[2])
        grip = key(seconds, (0, *grip), (.43, 10,-9,41), (1.35,11,-7,Z6_FLOOR),
                   (3.4,11,-7,Z6_FLOOR), (4.1,10,-9,41), (4.6,*grip))
        grip[2] = max(grip[2], ground)
        right[:3] = grip - trigger_hand.apply(palm)
    if kind in SUPPORT:
        orientation = {"heavy_hip": (4,-15,178), "bandage": (0,-90,0)}.get(kind, (-6,-72,4))
        left_rot = weapon * rot(*orientation)
        left = grip + weapon.apply(SUPPORT[kind]) - left_rot.apply([3.65, 0, 1.85])
    elif kind == "dual_pistol":
        left = right[:3] * [1, -1, 1] + [-1.4, 0, -2.5]
        left_rot = (
            rot(right[3] + 3, -right[4], 180 - right[5]) * rot(0, -7, 93).inv() * rot(pitch, -bearing, 90)
        )
    elif kind == "pistol":
        left = right[:3] + weapon.apply([1.32, 5.7, -1.3])
        left_rot = weapon * rot(-2.4, -23.1, 83.5)
    else:
        left = V([11, 6, 46]) if kind == "tool" else V([13, 7, 50])
        if kind == "spray":
            left = V([9, 10, 41])
        left_rot = rot(-9, -36, 53)
    if plant:
        # Unlatch the spent cell, stow it, draw a fresh one and seat it with a tap.
        port = grip + weapon.apply([6.7, 4.2, 1.3]) + [-3, 1.7, 0]
        belt = V([4, 9, 29])
        left = key(seconds, (0,*left), (1.36,*left), (1.62,*port),
                   (1.81,*(port+[0,3,1])), (2.15,*belt), (2.39,*(belt+[0,1.4,-2])),
                   (2.73,*(port+[0,4,0])), (2.94,*port), (3.04,*(port+[0,1,0])),
                   (3.13,*port), (3.4,*left), (4.6,*left))
        swap = key(seconds, (0,0), (1.36,0), (1.65,1), (3.13,1), (3.4,0), (4.6,0))
        delta = left_rot.inv() * rot(4,-32,83)
        left_rot *= R.from_rotvec(delta.as_rotvec() * swap)
    elif reload:
        if kind == "dual_pistol":
            left += swap * V([-7, 1, -10])
            left_rot = rot(37 * swap, -16, 101)
        else:
            # Release, drop to the belt, bring up a cell, seat and regrip.
            socket = grip + weapon.apply([2, 1, -2])
            left = key(
                t,
                (0, *left),
                (0.15, 14, 4, 44),
                (0.35, 6, 9, 36),
                (0.48, 10, 7, 39),
                (0.635, *(socket + [0, 2, -4])),
                (0.71, *socket),
                (0.81, *(socket + [2, 2, -3])),
                (1, *left),
            )
            delta = left_rot.inv() * rot(-22, -45, 63)
            left_rot = left_rot * R.from_rotvec(delta.as_rotvec() * swap)

    for side, sign, target, hand in [("R", -1, right[:3], trigger_hand), ("L", 1, left, left_rot)]:

        def bone(base, side=side):
            return base + "_" + side

        clav = bone("clavicle")
        # Scapular motion follows reach, with a higher shoulder for the launcher.
        reach = np.clip((target[0] - 7) / 15, 0, 1)
        protract = yaw - sign * (11 + 22 * reach)
        if sign > 0 and kind == "heavy_hip":
            protract -= 9 * max(load, min(1, gait))
        if sign < 0 or kind in ("pistol", "dual_pistol"):
            protract += sign * reach * 14
        lift = (target[2] - 49) * 0.31 + (10 if kind == "launcher" and sign < 0 else 0)
        if braced and sign < 0:
            lift += 10
            protract += 11
        solve(clav, rot(0, protract, sign * lift) * rot(0, 90 * sign, 180 if sign > 0 else 0))
        upper, lower = bone("arm_upper"), bone("arm_lower")
        shoulder = solve(upper)
        u, v = [np.linalg.norm(BONES[idx[k]][2]) for k in (lower, bone("hand"))]
        d = np.clip(np.linalg.norm(target - shoulder), 6.6, u + v - 0.14)
        axis = unit(target - shoulder)
        pole = V([-0.37, sign * (0.65 if ads else 0.94), -1.25])
        if action == "toss" and sign < 0:
            pole = V([-0.7, -1.5, -0.4])
        along = (u * u - v * v + d * d) / (2 * d)
        elbow = (
            shoulder + axis * along + unit(pole - axis * np.dot(axis, pole)) * np.sqrt(u * u - along * along)
        )
        arm = frame(elbow - shoulder, axis)
        fore = frame(shoulder + axis * d - elbow, shoulder - elbow)
        solve(upper, arm)
        solve(lower, fore)
        if sign > 0 and ((kind not in SUPPORT and kind not in ("pistol", "dual_pistol")) or (reload and not plant)):
            # Free wrist follows the forearm when the hand sweeps past the belt.
            fwd = hand.as_matrix()[:, 0]
            line = fore.as_matrix()[:, 0]
            bend = np.arccos(np.clip(fwd @ line, -1, 1))
            if bend > np.deg2rad(32):
                hand = R.from_rotvec(unit(np.cross(fwd, line)) * (bend - np.deg2rad(32))) * hand
        solve(bone("hand"), hand)
        # Swing-twist decomposition around the actual longitudinal bone axis.
        for segment, relative, factors in [
            (upper, world[idx[clav]][1].inv() * arm, (-0.36, -0.16)),
            (lower, fore.inv() * hand, (0, 0.54)),
        ]:
            x, _, _, w = relative.as_quat()
            twist = (np.rad2deg(2 * np.arctan2(x, w)) + 180) % 360 - 180
            for j, amount in enumerate(factors):
                solve(segment + "_twist" + str(j), local=rot(0, 0, twist * amount))
        # Human phalanges extend along +X and flex about local Y. The thumb
        # also needs CMC opposition (roll), mirrored with the palm normal.
        grasp = sign < 0 or kind == "dual_pistol"
        for digit, bends, spread, twist in [
            ("index", (55, 62, 37), -6, 3),
            ("middle", (58, 65, 39), 1, -3),
            ("ring", (58, 67, 38), 10, -14),
            ("pinky", (31, 66, 34), 16, -16),
            ("thumb", (38, 21, 17), 19, -112),
        ]:
            base = "finger_" + digit + "_"
            if digit != "thumb":
                meta = bone(base + "meta")
                if injector and grasp and digit == "pinky":
                    solve(meta, local=rot(-1, -22, 6))
                elif injector and grasp and digit == "ring":
                    solve(meta, local=rot(0, -16, 10))
                elif digit == "pinky" and kind in ("bandage", "spray"):
                    solve(meta, local=rot(0, -22, -sign * 6))
                else:
                    solve(meta)
            if digit == "index" and grasp and kind not in ("throw", "tool", "spray", "bandage"):
                bends = (-9 + 3 * kick, 14, 17)
                spread = -3
            if not grasp and kind == "pistol":
                # Wrap the outside of the trigger fist. The thumb lies along the frame.
                bends, spread, twist = {
                    "index": ((37, 35, 25), -10, -1),
                    "middle": ((46, 42, 29), -1, -7),
                    "ring": ((42, 47, 28), 4, -25),
                    "pinky": ((24, 52, 28), 13, -21),
                    "thumb": ((-4, 18, 19), 38, -115),
                }[digit]
            if not grasp and kind in ("rifle", "launcher"):
                bends = {"index": (38, 51, 35), "middle": (43, 54, 35),
                         "ring": (40, 52, 33), "pinky": (21, 48, 29),
                         "thumb": (45, 16, 11)}[digit]
            if kind == "heavy_hip" and grasp and digit == "index":
                bends = (49, 53, 32)
            if kind == "heavy_hip" and not grasp and digit == "index":
                bends = (64, 71, 38)
            if injector and grasp:
                # The narrow shaft passes diagonally across the palm. Calibrated
                # with the skinned cadet and undersuit fingers in injector space.
                bends, spread, twist = {
                    "index": ((32, 53, 41), -7, 3),
                    "middle": ((37, 69, 43), 1, -3),
                    "ring": ((29, 61, 42), 10, -14),
                    "pinky": ((21, 60, 37), 16, -16),
                    "thumb": ((34, 19, 18), 21, -114),
                }[digit]
            if kind == "spray" and grasp:
                bends = {"index": (3, 32, 44), "middle": (4, 49, 52), "ring": (0, 34, 41),
                         "pinky": (-3, 21, 24), "thumb": (-7, 8, 11)}[digit]
                if digit == "thumb":
                    spread, twist = 41, -80
            if kind == "bandage":
                bends = {"index": (7, 45, 40), "middle": (8, 54, 43), "ring": (4, 39, 43),
                         "pinky": (-6, 14, 24), "thumb": (38, 21, 21)}[digit]
                if digit == "thumb":
                    spread, twist = 7, -119
                elif digit == "pinky":
                    spread, twist = 24, -8
            relaxed = release if sign < 0 else (.55 if kind in ("tool", "throw", "spray") else 0)
            for j, value in enumerate(bends):
                solve(bone(base + str(j)), local=rot(
                    -sign * value * (1 - .82 * relaxed),
                    spread if j == 0 else 0,
                    -sign * twist if j == 0 else 0,
                ))
    return out


def unarmed_idle_pose(t):
    """Relaxed military Clone Trooper standing upper body with shoulders seated in armor sockets."""
    idx = {b[0]: i for i, b in enumerate(BONES)}
    rest = {}
    for i, (name, parent, off, q) in enumerate(BONES):
        p0, r0 = rest[parent] if parent >= 0 else (np.zeros(3), R.identity())
        rest[i] = (p0 + r0.apply(off), r0 * R.from_quat(q))
    rest_name = {BONES[i][0]: rest[i] for i in range(len(BONES))}

    out, world = {}, {}
    def solve(name, orientation=None, local=None):
        i = idx[name]
        _, parent, offset, q_bind = BONES[i]
        p, r = world.get(parent, (np.zeros(3), R.identity()))
        if orientation is None:
            orientation = r * (local if local is not None else R.from_quat(q_bind))
        world[i] = (p + r.apply(offset), orientation)
        out[name] = (r.inv() * orientation).as_quat()
        return world[i][0]

    breath = sin(2 * pi * t)
    sway = sin(2 * pi * t - 0.7)
    solve("pelvis")
    for name, pitch, yaw, roll in [
        ("spine_0", 0.5 + 0.15 * breath, 0.2 * sway, 0.15 * sway),
        ("spine_1", 0.5 + 0.25 * breath, 0.2 * sway, 0.15 * sway),
        ("spine_2", 0.4 + 0.40 * breath, 0.2 * sway, 0.10 * sway),
        ("neck_0", -0.6 - 0.30 * breath, -0.3 * sway, -0.15 * sway),
        ("head", -0.6 - 0.35 * breath, -0.3 * sway, -0.15 * sway),
    ]:
        solve(name, rot(pitch, yaw, roll) * rest_name[name][1])

    sp2_p, sp2_r = world[idx["spine_2"]]
    r_sp2_delta = sp2_r * rest_name["spine_2"][1].inv()
    for side, sign in [("R", -1), ("L", 1)]:
        def bone(base, side=side):
            return base + "_" + side
        clav = bone("clavicle")
        # Keep shoulder bells centered in the Clone chest armor cutouts (zero rear/front gap).
        solve(clav, r_sp2_delta * rot(0.0, -sign * 4.5, -sign * (2.5 + 0.35 * breath)) * rest_name[clav][1])
        upper, lower = bone("arm_upper"), bone("arm_lower")
        sh = solve(upper)
        u, v = [np.linalg.norm(BONES[idx[k]][2]) for k in (lower, bone("hand"))]
        target = sp2_p + r_sp2_delta.apply(V([1.2, sign * (9.2 + 0.12 * breath), -14.8 + 0.15 * breath]))
        d = float(np.clip(np.linalg.norm(target - sh), 6.2, u + v - 0.18))
        axis = unit(target - sh)
        pole = unit(V([-0.90, sign * 0.28, -0.35]) - axis * np.dot(V([-0.90, sign * 0.28, -0.35]), axis))
        along = (u * u - v * v + d * d) / (2 * d)
        el = sh + axis * along + pole * np.sqrt(max(1e-6, u * u - along * along))
        arm = frame(el - sh, axis)
        fore = frame(sh + axis * d - el, sh - el)
        solve(upper, arm)
        solve(lower, fore)
        # Straight natural wrist with palm facing gently inward/slightly back toward the thigh.
        hand_rot = fore * rot(0.0, 0.0, sign * 12.0)
        solve(bone("hand"), hand_rot)
        for segment, relative, factors in [
            (upper, world[idx[clav]][1].inv() * arm, (-0.36, -0.16)),
            (lower, fore.inv() * hand_rot, (0.0, 0.54)),
        ]:
            x, _, _, qw = relative.as_quat()
            twist = (np.rad2deg(2 * np.arctan2(x, qw)) + 180) % 360 - 180
            for j, amount in enumerate(factors):
                solve(segment + "_twist" + str(j), local=rot(0, 0, twist * amount))
        for digit, bends, spread, twist in [
            ("index", (16, 20, 12), -3, 2),
            ("middle", (19, 24, 15), 1, -2),
            ("ring", (22, 27, 17), 5, -6),
            ("pinky", (16, 28, 18), 9, -9),
            ("thumb", (16, 10, 8), 16, -86),
        ]:
            base = "finger_" + digit + "_"
            if digit != "thumb":
                solve(bone(base + "meta"))
            for j, value in enumerate(bends):
                solve(bone(base + str(j)), local=rot(-sign * value, spread if j == 0 else 0, -sign * twist if j == 0 else 0))
    return out


PROCEDURAL_HOLDS = ("launcher", "throw", "tool")
ALL_HOLDTYPES = (*BF2_HOLDTYPES, *PROCEDURAL_HOLDS)


def clips(bf2_only=False):
    OUT.mkdir(parents=True, exist_ok=True)
    export("none_idle", [unarmed_idle_pose(i / 90) for i in range(91)])
    print("none_idle", flush=True)
    if not bf2_only:
        for kind in (*PROCEDURAL_HOLDS, "bandage", "spray", "injector"):
            actions = {"idle": 90, "aim": 90, "fire": 8, "aim_fire": 8, "reload": 45}
            if kind == "throw":
                actions = {"idle": 90, "toss": 24}
            if kind in ("tool", "bandage", "spray", "injector"):
                actions = {"idle": 90, "use": 30}
            actions.update(walk=18, run=22)
            for action, count in actions.items():
                name = kind + "_" + action
                export(name, [pose(kind, action, i / count) for i in range(count + 1)])
                print(name, flush=True)
    export_all_bf2(BONES, export)


def braced_clips():
    retargeter = Bf2Retargeter(BONES)
    for gun in ("dc15s", "z6"):
        actions = ["ready", "walk", "run", "aim", "kick", "crouch"]
        if gun == "dc15s":
            actions.extend(["run_left", "run_right", "sprint", "sprint_upper"])
        if gun == "z6":
            actions.append("crouch_ads")
        for action in actions:
            name = gun + "_" + action
            export(name, retargeter.braced_clip(gun == "z6", action))
            if action == "kick":
                recoil = (OUT / (name + ".anim")).read_text().replace(
                    'm_additiveType = "None"', 'm_additiveType = "RelativeToFrame"\n\tm_nAdditiveBaseFrameIdx = 0'
                )
                asset(OUT / ("heavy_hip_recoil.anim" if gun == "z6" else "dc15s_recoil.anim"), recoil)


def build_graph():

    # Keep TiMaN's state machine intact as the final layer, including all timed events.
    from copy import deepcopy

    graph = json.loads((PAD / "human_datapad.ag").read_text())
    base, pad, pad_layer, blend, result = graph["nodes"]
    params = {p["Name"]: p for p in graph["parameters"]}
    names = ["none", *ALL_HOLDTYPES]
    params["holdtype"].update(ExpectedValues=names, ResolvedOptions=names)
    for name, template in [
        ("airborne_vel_z", "move_z"),
        ("land_type", "holdtype"),
        ("combat_look", "aim_body_weight"),
        ("strafe_aim_yaw", "aim_body_yaw"),
        ("strafe_aim_weight", "aim_body_weight"),
        ("run_arm_yaw", "aim_body_yaw"),
        ("b_landing", "datapad_open"),
        ("burst_age", "move_z"),
        ("shot_impulse", "aim_body_weight"),
        ("b_carbine", "datapad_open"),
        ("b_fire", "datapad_open"),
        ("b_aim", "datapad_open"),
        ("b_safe", "datapad_open"),
        ("b_sprint", "datapad_open"),
        ("b_sprint_controlled", "datapad_open"),
        ("b_bandage", "datapad_open"),
        ("b_spray", "datapad_open"),
        ("b_injector", "datapad_open"),
        ("move_groundspeed", "wish_groundspeed"),
        ("combat_intent_speed", "wish_groundspeed"),
    ]:
        p = deepcopy(params[template])
        p.update(Name=name, Identifier=guid(name), Group="Clone Combat")
        if name in ("combat_look", "strafe_aim_yaw", "strafe_aim_weight", "run_arm_yaw", "combat_intent_speed", "shot_impulse"):
            p.update(DefaultFloat=0, RuntimeDefaultFloat=0)
        if name == "burst_age":
            p.update(DefaultFloat=1, RuntimeDefaultFloat=1)
        if name == "land_type":
            options = ["standing", "n", "s", "e", "w"]
            p.update(
                ExpectedValues=options,
                ResolvedOptions=options,
                DefaultID="standing",
                RuntimeDefaultID="standing",
            )
        params[name] = p
        graph["parameters"].append(p)

    null = {"Identifier": None, "Output": None}

    def link(n, output="Result"):
        return {"Identifier": n["Identifier"], "Output": output}

    def node(cls, key, pos, **fields):
        return dict(_class=cls, Identifier=guid(key), Position=pos, HandleOffsets={}, **fields)

    def condition(expr, nodes, key, row):
        def add(cls, output="Result", **fields):
            obj = node(cls + "Node", key + str(len(nodes)), f"{len(nodes) * 280},{row * 220}", **fields)
            nodes.append(obj)
            return link(obj, output)

        def sub(e):
            return condition(e, nodes, key, row)

        if isinstance(expr, str):
            p = params[expr]
            return add(
                p["Type"] + "Parameter", "Value", ParameterIdentifier=p["Identifier"], ParameterName=expr
            )
        op, *args = expr
        if op == "!":
            return add("Not", Value=sub(args[0]))
        if op == "&":
            return add("And", Conditions=[{"Input": sub(a)} for a in args])
        if op == "|":
            if len(args) == 2:
                return add("Or", A=sub(args[0]), B=sub(args[1]))
            return sub(("!", ("&", *(("!", a) for a in args))))
        if op == "=":
            return add("IDComparison", Id=sub(args[0]), Comparison="Matches", Ids=args[1:])
        if op in ("<", ">"):
            return add(
                "FloatComparison",
                Value=sub(args[0]),
                Comparand=null,
                Comparison="LessThan" if op == "<" else "GreaterThan",
                ComparisonValue=args[1],
                Epsilon=0,
            )
        if op == "timer":
            return add(
                "TimeCondition",
                Type="TimeInState",
                Operator="GreaterThanEqual",
                Value=args[0],
                ValueInput=null,
            )
        raise ValueError(expr)

    graph["nodes"] = [base]
    blend["Layers"] = []
    carries = {"rifle_safe", "rifle_safe_walk", "heavy_hip_safe", "heavy_hip_safe_walk"}
    hold_time = .32
    aim_time = .22  # See HumanAnimation.StrafeAim.
    slow = ("&", ("<", "move_groundspeed", 12), ("<", "combat_intent_speed", 12))
    planted = ("&", "b_grounded", ("!", "b_landing"), ("<", "duck", .25), slow)
    standing = {f"{kind}_{action}" for kind in BF2_HOLDTYPES for action in ("idle", "aim", "safe")}
    bf2_actions = {f"{kind}_{action}" for kind in BF2_HOLDTYPES for action in ("fire", "aim_fire", "reload")}

    def action_blend(key, clip, anim, output):
        # Both inputs have identical timing. Switch spine space without restarting a shot
        # or reload when the player starts walking or jumps partway through it.
        nodes = []
        test = condition(planted, nodes, key + "/stance", 0)
        weight = node("FloatSwitchNode", key + "/weight", "2300,0", Condition=test,
                      TrueValue=1, FalseValue=0, EaseTime=aim_time if "_aim_" in clip else hold_time,
                      Easing="InOutCubic" if "_aim_" in clip else "InOutSine")
        points = []
        variants = [clip + "_upper", clip]
        if clip.endswith("_fire"):
            # Model-space shots on a moving pelvis must use the same weapon
            # platform as the stride. Preserve original air and planted takes.
            variants.append("bf2_" + clip + "_upper")
            ground = condition(("&", ground_pose, ("!", planted)), nodes, key + "/moving", 1)
            using_stride = node("FloatSwitchNode", key + "/shot", "2300,300", Condition=ground,
                                TrueValue=2, FalseValue=0, EaseTime=0, Easing="InOutSine")
            nodes.extend([using_stride, weight])
            weight = node("FloatMathNode", key + "/select", "2510,0", A=link(weight), B=link(using_stride),
                          Operator="Add", ValueB=0, AbsoluteResult=False, NegateResult=False)
        for value, variant in enumerate(variants):
            sample = deepcopy(anim)
            sample["Identifier"] = guid(key + "/" + variant)
            sample["DefaultVariationData"]["AnimationName"] = {
                "Id": guid(variant + ".anim"), "Path": (OUT / (variant + ".anim")).relative_to(ASSETS).as_posix()
            }
            result = node("PoseResultNode", key + "/" + variant + "/result", "400,0", Pose=link(sample))
            points.append(dict(Name=variant, Value=value, Graph=dict(Version=1, nodes=[sample, result])))
        mix = node("Blend1DNode", key + "/mix", "2620,0", Parameter=link(weight), Points=points, Loop=False)
        output.update(Position="3040,0", Pose=link(mix))
        return [*nodes, weight, mix, output]

    def gait_graph(key, gait, clip, anim, output):
        """Project velocity onto the hexagon, scaling time by the same radius.

        For a blended contact stroke to cancel actual displacement, a point
        midway along an edge needs faster playback than either end point.
        """
        nodes = []
        def add(cls, **fields):
            i = len(nodes)
            n = node(cls + "Node", f"{key}/gait/{i}", f"{(i//3)*320},{(i%3)*200}", **fields)
            nodes.append(n)
            return link(n)

        def math(op, a, b, absolute=False):
            constant = not isinstance(b, dict)
            return add("FloatMath", Operator=op, A=a, B=null if constant else b,
                       ValueB=float(b) if constant else 0, AbsoluteResult=absolute, NegateResult=False)

        speed = condition("move_groundspeed", nodes, key + "/speed", 0)
        if gait == "sprint":
            anim["Position"] = "900,0"
            nodes.append(anim)
            pose = link(anim)
        else:
            right = condition("move_y", nodes, key + "/side", 1)
            forward = condition("move_x", nodes, key + "/forward", 2)
            divisor = add("FloatClamp", Value=speed, Min=1, Max=10000)
            x = math("Divide", right, divisor)
            y = math("Divide", forward, divisor)
            half = math("Multiply", x, .5/SIDE, True)
            front = math("Multiply", y, 1, True)
            # max(2*half, front+half) = 2*half + max(0, front-half)
            tip = add("FloatClamp", Value=math("Subtract", front, half), Min=0, Max=1)
            radius = math("Add", math("Multiply", half, 2), tip)
            radius = add("FloatClamp", Value=radius, Min=.001, Max=2)
            speed = math("Multiply", speed, radius)
            points = []
            for direction, (px, py) in POINTS.items():
                variant = clip + "_" + direction
                sample = deepcopy(anim)
                sample["Identifier"] = guid(key + "/" + variant)
                sample["DefaultVariationData"]["AnimationName"] = {
                    "Id": guid(variant + ".anim"),
                    "Path": (OUT / (variant + ".anim")).relative_to(ASSETS).as_posix()
                }
                result = node("PoseResultNode", key + "/" + variant + "/result", "400,0", Pose=link(sample))
                points.append(dict(Name=direction, Position=f"{px:.8g},{py:.8g}",
                                   Graph=dict(Version=1, nodes=[sample, result]), Input=null))
            pose = add("Blend2D", X=math("Divide", x, radius), Y=math("Divide", y, radius),
                       Points=points, Loop=True)
        frames, distance = GAITS[gait]
        rate = math("Multiply", speed, frames/(FPS*distance))
        scaled = add("SpeedScale", Source=pose, Speed=rate, DefaultSpeed=1)
        output.update(Position=f"{(len(nodes)//3+1)*320},0", Pose=scaled)
        return [*nodes, output]

    def layer(label, rows, masked, y, tag_prefix=None, mode="Overlay"):
        if len(rows) >= 64:
            raise ValueError(f"{label} would exceed the native state budget")
        prefix = tag_prefix or label
        sm = deepcopy(pad)
        sm.update(Identifier=guid(label), Position=f"0,{y}", States=[], Conduits=[])
        gl = sm["GlobalGraph"]["nodes"] = []
        entry = sm["EntryGraph"]["nodes"][0]
        entry.update(Identifier=guid(label + "entry"), States=[], Conditions=[])
        for i, (name, clip, expr, duration, timeout) in enumerate(rows):
            key = label + "/" + name
            state = deepcopy(pad["States"][int(bool(clip))])
            state.update(Name=name, Position=f"{(i % 4) * 420},{(i // 4) * 240}", TimedEvents=[], Events=[])
            entry["States"].append(name)
            entry["Conditions"].append(null)
            state["Graph"]["nodes"][-1].update(Identifier=guid(key + "result"))
            if clip:
                state["Events"] = [
                    {"Id": prefix + "_" + name, "IsEntry": True, "IsFullyInState": True, "IsExit": False}
                ]
                if label == "bf2_loco" and name in ("heavy_hip_walk", "heavy_hip_run"):
                    state["Events"].append(dict(state["Events"][0], Id="carry_z6_" + name.rsplit("_", 1)[1]))
                if label == "hold" and name in standing and name.endswith("_aim"):
                    state["Events"].append(dict(state["Events"][0], Id="aim_planted", IsEntry=False))
                    state["Events"].append(dict(state["Events"][0], Id="aim_planting", IsFullyInState=False))
                if label == "action" and name.endswith("_reload"):
                    state["Events"].append(dict(state["Events"][0], Id="weapon_reloading"))
                if clip == "throw_toss":
                    state["TimedEvents"] = [
                        {
                            "Id": "throw_release",
                            "Type": "TimeElapsed",
                            "Operator": "GreaterThanEqual",
                            "Time": 0.47,
                        }
                    ]
                anim, output = state["Graph"]["nodes"]
                anim.update(
                    Identifier=guid(key + "clip"),
                    Loop=clip == "heavy_hip_recoil" or (not timeout and name not in ("jump", "rise") and not name.startswith("land")),
                )
                output.update(Identifier=guid(key + "result"), Pose=link(anim))
                if clip.startswith("human/"):
                    path = "models/citizen_human/animations/clips/" + clip[6:] + ".anim"
                    resource = json.loads((ENGINE / (path + ".meta")).read_text())["guid"]
                else:
                    path = (OUT / (clip + ".anim")).relative_to(ASSETS).as_posix()
                    resource = guid(clip + ".anim")
                anim["DefaultVariationData"]["AnimationName"] = {"Id": resource, "Path": path}
                gait = name.rsplit("_", 1)[-1]
                if label == "bf2_loco" and gait in GAITS:
                    state["Graph"]["nodes"] = gait_graph(key, gait, clip, anim, output)
                elif label == "bf2_loco" and "_turn_" in name:
                    # The pivot travels 60 degrees in 24 frames at 30 Hz.
                    nodes = []
                    yaw_rate = condition("move_rotationspeed", nodes, key + "/rate", 1)
                    speed = node("FloatMathNode", key + "/speed", "320,220", A=yaw_rate, B=null,
                                 Operator="Divide", ValueB=75, AbsoluteResult=True, NegateResult=False)
                    pivot = node("SpeedScaleNode", key + "/pivot", "640,0",
                                 Source=link(anim), Speed=link(speed), DefaultSpeed=1)
                    output.update(Position="960,0", Pose=link(pivot))
                    state["Graph"]["nodes"] = [anim, *nodes, speed, pivot, output]
                elif label in ("action", "shot") and clip in bf2_actions:
                    state["Graph"]["nodes"] = action_blend(key, clip, anim, output)
                elif label == "sprint" and clip == "dc15s_run":
                    # 3-way Blend1D pivoting HEAD + ARMS -14..+16 deg across the chest while keeping
                    # shoulder pauldrons 100% seated and spine twist gentle on diagonal runs!
                    pnodes = []
                    param_link = condition("run_arm_yaw", pnodes, key + "/yaw", 0)
                    enable = condition(ground_pose, pnodes, key + "/lock", 1)
                    locked = node("FloatSwitchNode", key + "/locked", "800,0", Condition=enable,
                                  TrueValue=0, FalseValue=1, EaseTime=.14, Easing="InOutSine")
                    weight = node("FloatMathNode", key + "/arms", "1020,0", Operator="Multiply",
                                  A=param_link, B=link(locked), ValueB=0, AbsoluteResult=False, NegateResult=False)
                    pnodes.extend([locked, weight])
                    param_link = link(weight)
                    pts = []
                    for val, variant in [(-14.0, "dc15s_run_left"), (0.0, "dc15s_run"), (16.0, "dc15s_run_right")]:
                        sample = deepcopy(anim)
                        sample["Identifier"] = guid(key + "/" + variant)
                        sample["DefaultVariationData"]["AnimationName"] = {
                            "Id": guid(variant + ".anim"),
                            "Path": (OUT / (variant + ".anim")).relative_to(ASSETS).as_posix(),
                        }
                        res_node = node("PoseResultNode", key + "/" + variant + "/result", "400,0", Pose=link(sample))
                        pts.append(dict(Name=variant, Value=val, Graph=dict(Version=1, nodes=[sample, res_node])))
                    mix = node("Blend1DNode", key + "/mix", "1200,0", Parameter=param_link, Points=pts, Loop=False)
                    output.update(Position="1600,0", Pose=link(mix))
                    state["Graph"]["nodes"] = [*pnodes, mix, output]
            if not masked or (label != "carry" and name in standing):
                state["LayerGraph"] = deepcopy(pad["States"][0]["LayerGraph"])
            masks = state["LayerGraph"]["nodes"]
            masks[-1].update(Identifier=guid(key + "data"))
            if len(masks) == 2:
                masks[0].update(Identifier=guid(key + "mask"))
                if label not in ("carry", "sprint", "recoil") and name not in carries and name.endswith(("_walk", "_run")):
                    masks[0]["BoneName"] = "weapon_move"
                masks[-1]["BoneMask"] = link(masks[0], "Mask")
                if clip == "dc15s_recoil":
                    strength = []
                    masks[-1]["LayerWeight"] = condition("shot_impulse", strength, key + "strength", 1)
                    masks[1:1] = strength
            sm["States"].append(state)
            nodes = []
            tr = deepcopy(pad["GlobalGraph"]["nodes"][0])
            tr.update(
                Identifier=guid(key + "global"),
                StateName=name,
                Duration=duration,
                # Sine reduces peak speed at mid-stride while retaining zero end velocities.
                BlendWeightEasing="InOutSine" if label in ("bf2_loco", "sprint") or duration >= hold_time else "InOutCubic",
                Position=f"2650,{i * 220}",
                Condition=condition(expr, nodes, key, i),
            )
            if label == "bf2_loco" and name.endswith(("_walk", "_run", "_crouch", "_sprint")):
                tr["TimeMatch"] = "MatchSourceSyncEventIndexAndPercentage"
                if name.endswith(("_walk", "_run")):
                    fast = condition(("|", "b_fire", ("<", "burst_age", .14)), nodes, key + "/cancel", i)
                    timing = node("FloatSwitchNode", key + "/duration", f"2210,{i*220}", Condition=fast,
                                  TrueValue=.14, FalseValue=duration, EaseTime=0, Easing="InOutSine")
                    nodes.append(timing)
                    tr["DurationOverride"] = link(timing)
            gl.extend([*nodes, tr])
            if timeout:
                conduit = deepcopy(pad["Conduits"][0])
                conduit.update(From=name, To="Off")
                tr = conduit["Graph"]["nodes"][-1]
                nodes = []
                kind = next(
                    k for k in [*ALL_HOLDTYPES, "bandage", "spray", "injector"] if name.startswith(k + "_")
                )
                if kind in ("bandage", "spray", "injector"):
                    kind = "tool"
                expire = ("!", ("&", ("=", "holdtype", kind), ("!", ("timer", timeout))))
                if label == "recoil":
                    # Raw graph previews may drive only b_fire. In gameplay the
                    # age parameter extends this window from the latest pulse.
                    elapsed = ("&", ("timer", timeout), ("!", "b_fire"), ("!", ("<", "burst_age", timeout)))
                    expire = ("!", ("&", ("=", "holdtype", kind), ("!", "b_safe"), ("!", "b_reload"),
                                    ("!", "datapad_open"), ("!", elapsed)))
                tr.update(
                    Identifier=guid(key + "end"),
                    TransitionName=name + " to Off",
                    Position="1560,0",
                    Duration=.14 if name.endswith("_reload") else .15 if name.endswith("_fire") else .09,
                    Condition=condition(expire, nodes, key + "end", 0),
                )
                conduit["Graph"]["nodes"] = [*nodes, tr]
                sm["Conduits"].append(conduit)
        overlay = deepcopy(pad_layer)
        overlay.update(Identifier=guid(label + "layer"), Position=f"390,{y}", StateMachine=link(sm), BlendMode=mode)
        graph["nodes"].extend([sm, overlay])
        blend["Layers"].append(link(overlay, "Layer"))

    grounded, landing, jump = "b_grounded", "b_landing", "b_jump"
    air = ("!", grounded)
    descending = ("<", "airborne_vel_z", -90)
    apex = ("<", "airborne_vel_z", 95)
    motion = [
        ("Off", None, ("&", grounded, ("!", landing)), 0.14, 0),
        ("jump", "human/jump_standing", ("&", air, jump), 0.06, 0),
        ("rise", "human/airborne_up", ("&", air, ("!", jump), ("!", apex)), 0.09, 0),
        ("apex", "human/airborne_c", ("&", air, ("!", jump), apex, ("!", descending)), 0.12, 0),
        ("fall", "human/airborne_down_c", ("&", air, ("!", jump), descending), 0.13, 0),
    ]
    for direction in options:
        suffix = "" if direction == "standing" else "_movement_" + direction
        motion.append(
            (
                "land_" + direction,
                "human/land_standing" + suffix,
                ("&", grounded, landing, ("=", "land_type", direction)),
                0.065,
                0,
            )
        )
    layer("air", motion, False, 250)
    none = ("=", "holdtype", "none")
    safe_active = ("&", ("=", "holdtype", *BF2_HOLDTYPES), "b_safe", ("!", "b_aim"))
    none_idle_active = ("&", none, planted)
    # Keep each state machine well below s&box's 64-state limit by separating safety-on & unarmed idle holds.
    holds = [("Off", None, ("!", ("&", ("!", none), ("!", safe_active))), hold_time, 0)]
    safes = [
        ("Off", None, ("&", ("!", safe_active), ("!", none_idle_active)), hold_time, 0),
        ("none_idle", "none_idle", none_idle_active, hold_time, 0),
    ]
    actions = [("Off", None, none, .14, 0)]
    recoil = [("Off", None, none, .15, 0)]
    for kind in [*ALL_HOLDTYPES, "bandage", "spray", "injector"]:
        selected = ("=", "holdtype", kind)
        special = {"throw": "toss", "tool": "use", "spray": "use", "bandage": "use", "injector": "use"}.get(kind)
        if kind == "tool":
            selected = ("&", selected, ("!", "b_spray"), ("!", "b_bandage"), ("!", "b_injector"))
        elif kind in ("spray", "bandage", "injector"):
            selected = ("&", ("=", "holdtype", "tool"), "b_" + kind)
        for aimed in [False] if special else [False, True]:
            choice = selected if special else ("&", selected, "b_aim" if aimed else ("!", "b_aim"))
            name = kind + ("_aim" if aimed else "_idle")
            if kind in BF2_HOLDTYPES:
                if aimed:
                    holds.append((name, name, ("&", choice, planted), aim_time, 0))
                    upper = name + "_upper"
                    holds.append((upper, upper, ("&", choice, ("!", planted)), aim_time, 0))
                else:
                    combat = ("&", choice, ("!", "b_safe"))
                    safe = ("&", choice, "b_safe")
                    holds.append((name, name, ("&", combat, planted), hold_time, 0))
                    holds.append((name + "_upper", name + "_upper", ("&", combat, slow, ("!", planted)), hold_time, 0))
                    safes.append((kind + "_safe", kind + "_safe", ("&", safe, planted), hold_time, 0))
                    safes.append((kind + "_safe_upper", kind + "_safe_upper", ("&", safe, slow, ("!", planted)), hold_time, 0))
            elif aimed:
                holds.append((name, name, choice, aim_time, 0))
            else:
                holds.append((name, name, ("&", choice, slow), hold_time, 0))
            if not aimed:
                run_speed = 105 if kind in BF2_HOLDTYPES else 155
                jog = ("&", ("<", "move_groundspeed", run_speed), ("<", "combat_intent_speed", run_speed))
                not_duck = ("<", "duck", .25)
                move_choice = ("&", choice, ("!", "b_safe")) if kind in BF2_HOLDTYPES else choice
                for suffix, speed in [("walk", ("&", ("!", slow), jog)), ("run", ("!", jog))]:
                    state = kind + "_" + suffix
                    cond = ("&", move_choice, speed, not_duck) if kind == "heavy_hip" else ("&", move_choice, speed)
                    # Crisp 0.16s leg release into walk eliminates A/D foot sliding on start!
                    move_dur = 0.16 if suffix == "walk" else hold_time
                    holds.append((state, state, cond, move_dur, 0))
                    if kind in BF2_HOLDTYPES:
                        safe_state = kind + "_safe_" + suffix
                        safe_cond = ("&", choice, "b_safe", speed, not_duck) if kind == "heavy_hip" else ("&", choice, "b_safe", speed)
                        safes.append((safe_state, safe_state, safe_cond, move_dur, 0))
                if kind == "heavy_hip":
                    crouch_move = ("&", ("!", slow), ("!", not_duck))
                    holds.append((kind + "_crouch_walk", kind + "_crouch_walk", ("&", move_choice, crouch_move), hold_time, 0))
                    safes.append((kind + "_safe_crouch_walk", kind + "_safe_crouch_walk", ("&", choice, "b_safe", crouch_move), hold_time, 0))
            name = kind + "_" + (special or ("aim_fire" if aimed else "fire"))
            trigger = "b_fire" if not special else ("!", ("&", ("!", "b_fire"), ("!", "b_reload")))
            fire_timeout = BF2_FIRE_TIMEOUTS.get(kind, {"toss": .71, "use": .91}.get(special, .18))
            if kind == "heavy_hip":
                recoil.append((name, "heavy_hip_recoil", ("&", choice, trigger), .055, fire_timeout))
            elif kind == "rifle":
                recoil.append((name, "dc15s_recoil", ("&", choice, "b_carbine", trigger), .033, fire_timeout))
                actions.append((name, name, ("&", choice, ("!", "b_carbine"), trigger), .055, fire_timeout))
            else:
                actions.append((name, name, ("&", choice, trigger), .024 if special else .055, fire_timeout))
        if not special:
            name = kind + "_reload"
            reload_timeout = BF2_RELOAD_TIMEOUTS.get(kind, 1.39)
            actions.append((name, name, ("&", selected, "b_reload"), .14, reload_timeout))
    # Keep the original hold events (including the distinction between an
    # upper and planted hold) independently of the full-body ground cycle.
    primary = ("=", "holdtype", *BF2_HOLDTYPES)
    ground_pose = ("&", primary, grounded, ("!", landing))
    upright = ("<", "duck", .25)
    moving = ("!", slow)
    left = (">", "move_rotationspeed", 15)
    right = ("<", "move_rotationspeed", -15)
    turning = ("&", slow, upright, ("|", left, right))
    walking = ("&", ("<", "move_groundspeed", 105), ("<", "combat_intent_speed", 105))
    fallback = ("&", ("!", "b_sprint_controlled"), ("!", ("<", "move_groundspeed", 150)),
                ("!", ("<", "move_x", 110)))
    sprint = ("&", upright, moving, (">", "move_x", 0), ("!", "b_aim"), ("!", "b_fire"), ("!", "b_reload"),
              ("!", "datapad_open"), ("!", ("<", "burst_age", .85)), ("|", "b_sprint", fallback))
    loco = [("Off", None, ("!", ground_pose), .14, 0)]
    carry = []
    for kind in BF2_HOLDTYPES:
        selected = ("=", "holdtype", kind)
        active = ("&", ground_pose, selected)
        still = ("&", slow, upright, ("!", turning))
        for action, expr in (("idle", ("&", ("!", "b_aim"), ("!", "b_safe"))),
                             ("aim", "b_aim"), ("safe", safe_active)):
            clip = kind + "_" + action
            loco.append((clip, clip, ("&", active, still, expr), aim_time if action == "aim" else .28, 0))
        for gait, expr, duration in (
            ("walk", ("&", moving, upright, walking, ("!", sprint)), .16),
            ("run", ("&", moving, upright, ("!", walking), ("!", sprint)), .26),
            ("crouch_idle", ("&", slow, ("!", upright)), .20),
            ("crouch", ("&", moving, ("!", upright)), .20),
            ("sprint", sprint, .28),
            ("turn_left", ("&", turning, left), .16),
            ("turn_right", ("&", turning, right), .16),
        ):
            name = kind + "_" + gait
            loco.append((name, "bf2_" + name, ("&", active, expr), duration, 0))
        # Model-space layers rotate around the calibrated shoulder frame.
        # Let the cycle own its entire upper body during ordinary movement.
        if kind != "heavy_hip":
            aiming = ("&", selected, "b_aim", ("|", ("!", planted), turning))
            if kind == "rifle":
                aiming = ("&", aiming, ("!", "b_carbine"))
            carry.append((kind + "_ads", "bf2_" + kind + "_ads_upper", aiming, aim_time, 0))
        safe = ("&", selected, safe_active)
        carry.extend([
            (kind + "_safe", "bf2_" + kind + "_safe_move_upper", ("&", safe, slow), .28, 0),
            (kind + "_safe_walk", "bf2_" + kind + "_safe_move_upper", ("&", safe, moving, walking), .16, 0),
            (kind + "_safe_run", "bf2_" + kind + "_tuck_upper", ("&", safe, moving, ("!", walking)), .26, 0),
        ])
    carbine = ("&", ("=", "holdtype", "rifle"), "b_carbine")
    z6 = ("=", "holdtype", "heavy_hip")
    for gun, selected in (("dc15s", carbine), ("z6", z6)):
        ready = ("&", selected, ("!", "b_safe"), ("!", "b_aim"))
        aim = ("&", selected, "b_aim")
        if gun == "z6":
            carry.append(("z6_crouch_ads", "z6_crouch_ads", ("&", aim, ("!", upright)), .20, 0))
            carry.append(("z6_kneel", "z6_crouch_ads", ("&", ready, slow, ("!", upright)), .20, 0))
            aim = ("&", aim, upright)
        for action, expr in (("aim", aim), ("ready", ("&", ready, slow, upright)),
                             ("crouch", ("&", ready, ("!", upright), moving if gun == "z6" else ("!", "b_aim"))),
                             ("walk", ("&", ready, moving, walking, upright, ("!", sprint)))):
            name = gun + "_" + action
            if gun == "z6" and action == "walk":
                continue
            clip = "bf2_heavy_hip_ads_upper" if gun == "z6" and action == "aim" else name
            if gun == "dc15s" and action != "ready":
                clip = "bf2_rifle_ads_upper" if action == "aim" else "bf2_rifle_ready_upper"
            if gun == "dc15s" and action == "ready":
                expr = ("&", expr, ("!", turning))
            carry.append((name, clip, expr, .16 if action == "walk" else .20, 0))
    diagonal = ("|", ("<", "move_y", -50), (">", "move_y", 50))
    sprint_rows = []
    for safe in (False, True):
        for diag in (False, True):
            name = "dc15s_" + ("safe_" if safe else "") + "sprint" + ("_diag" if diag else "")
            expr = ("&", ground_pose, carbine, sprint, "b_safe" if safe else ("!", "b_safe"),
                    diagonal if diag else ("!", diagonal))
            sprint_rows.append((name, "bf2_rifle_tuck_upper", expr, .28, 0))
    running = ("&", carbine, ("!", "b_safe"), ("!", "b_aim"), upright, moving, ("!", walking),
               ("!", ("&", ground_pose, sprint)))
    sprint_rows.append(("dc15s_run", "dc15s_run", running, .14, 0))
    for rows, duration in ((carry, .20), (sprint_rows, .14)):
        rows.insert(0, ("Off", None, ("!", ("|", *(row[2] for row in rows))), duration, 0))
    layer("hold", holds, True, 520)
    layer("safe", safes, True, 790, tag_prefix="hold")
    layer("bf2_loco", loco, False, 925)
    layer("carry", carry, True, 1060, mode="ModelSpace")
    layer("sprint", sprint_rows, True, 1200, tag_prefix="carry", mode="ModelSpace")
    layer("recoil", recoil, True, 1380, tag_prefix="action", mode="Additive")
    shots = [r for r in actions if r[1] in bf2_actions and r[0].endswith("_fire")]
    layer("shot", [actions[0], *shots], True, 1500, tag_prefix="action", mode="ModelSpace")
    layer("action", [r for r in actions if r not in shots], True, 1620)
    pad["Position"], pad_layer["Position"] = "0,1870", "390,1870"
    # Slerping the Gunner and Sentry knees alone dips the rear heel during ADS.
    # Follow the linearly blended sole targets after the pose layers have composed.
    locks = []
    enabled = condition(ground_pose, locks, "boot", 6)
    pose = blend
    for i, side in enumerate(("L", "R")):
        target = node("ConstBoneTargetNode", "target_" + side, f"{1000 + 380*i},260",
                      Bone=f"foot_{side}_IK_target")
        pose = node("TwoBoneIKNode", "boot_" + side, f"{1000 + 380*i},0",
                    Input=link(pose), EffectorTarget=link(target, "Target"), Enable=enabled, Weight=null,
                    BlendMode="Effector", IsTargetInWorldSpace=False, ReferencePoseTwistWeight=0,
                    DefaultVariationData=dict(EffectorBone="ankle_" + side, BlendTime=.08), Overrides=[])
        locks.extend([target, pose])
    # Aim the assembled weapon and shoulders as a unit. The pad is composited last.
    aim = []
    pitch, yaw, weight = [
        condition(key, aim, "look", i + 2)
        for i, key in enumerate(["aim_body_pitch", "aim_body_yaw", "combat_look"])
    ]
    for i, control in enumerate(aim):
        control["Position"] = f"780,{400 + i * 160}"
    # Cancel locomotion yaw before applying the player's independent sightline.
    level = node("ConstFloatNode", "strafe_level", "1460,500", Value=0)
    # The BF2 ground poses already compensate for pelvis yaw. The legacy
    # correction remains necessary when airborne over the Citizen base.
    stabilizer = node("FloatSwitchNode", "legacy_weight", "1220,930",
                      Condition=condition(ground_pose, aim, "legacy", 7), TrueValue=0, FalseValue=1,
                      EaseTime=.14, Easing="InOutSine")
    strength = node("FloatMathNode", "legacy_strength", "1450,930", A=link(stabilizer),
                    B=condition("strafe_aim_weight", aim, "strafe", 5), Operator="Multiply",
                    ValueB=0, AbsoluteResult=False, NegateResult=False)
    aim.extend([stabilizer, strength])
    stabilize = node(
        "LookAtNode",
        "strafe_stabilize",
        "1780,0",
        Input=link(pose),
        Pitch=link(level),
        Yaw=condition("strafe_aim_yaw", aim, "strafe", 4),
        Weight=link(strength),
        ReferenceBone="root_IK",
        ReferenceAngles="0,0,0",
        YawLimit=60,
        PitchLimit=0,
        # LookAt weights are absolute in reference space. Distribute 20/35/45%
        # along the chain so the shoulders receive the whole correction.
        Bones=[
            {"Bone": "spine_2", "Weight": 1.0},
            {"Bone": "spine_1", "Weight": 0.55},
            {"Bone": "spine_0", "Weight": 0.20},
        ],
    )
    look = node(
        "LookAtNode",
        "sightline",
        "2190,0",
        Input=link(stabilize),
        Pitch=pitch,
        Yaw=yaw,
        Weight=weight,
        ReferenceBone="root_IK",
        ReferenceAngles="0,0,0",
        YawLimit=45,
        PitchLimit=70,
        Bones=[
            {"Bone": "spine_2", "Weight": 0.90},
            {"Bone": "spine_1", "Weight": 0.52},
            {"Bone": "spine_0", "Weight": 0.22},
        ],
    )
    final = node(
        "LayerBlendNode",
        "tablet",
        "2600,0",
        Base=link(look),
        Layers=[link(pad_layer, "Layer")],
        OnlySampleBaseRootMotion=True,
    )
    result.update(Position="2970,0", Pose=link(final))
    graph["nodes"].extend([blend, *locks, *aim, level, stabilize, look, pad, pad_layer, final, result])
    asset(OUT / "human_clone_combat.ag", json.dumps(graph, indent=2) + "\n")


if __name__ == "__main__":
    if "--graph-only" not in sys.argv:
        if "--loco-only" not in sys.argv:
            if "--braced-only" not in sys.argv:
                clips(bf2_only="--bf2-only" in sys.argv)
            braced_clips()
        if "--braced-only" not in sys.argv:
            export_locomotion(BONES, export)
    if "--clips-only" not in sys.argv:
        build_graph()
