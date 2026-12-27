"""Bake authored combat choreography and the layered Human graph. Python 3, numpy, scipy.
Run from any directory with FACEPUNCH_ENGINE pointing at s&box. Units are inches.
human_bind.json is a snapshot of human.skel Bones (name, parent, local XYZ, quaternion XYZW).
"""

import json
import os
import uuid
from math import pi, sin
from pathlib import Path

import numpy as np
from scipy.interpolate import PchipInterpolator
from scipy.spatial.transform import Rotation as R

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
    "pistol": ((16, -3, 51, 10, 7, 88), (21, -2.2, 58, 4, 7, 89)),
    "dual_pistol": ((16, -10, 52, 10, 2, 81), (21, -8, 59, -1, 1, 84)),
    "rifle": ((7.8, -11.2, 49, 13, 25, 85), (7.7, -10.65, 53.8, 4.6, 13, 88)),
    "heavy_hip": ((4, -11, 39, 6, 6, 87), (5, -10, 41, -2, 6, 86)),
    "launcher": ((9, -11, 56, -3, 8, 90), (9, -10.5, 57, 0, 8, 90)),
    "throw": ((10, -12, 56, -23, -10, 80), (10, -12, 56, -23, -10, 80)),
    "tool": ((14, -5, 49, 12, 15, 80), (14, -5, 49, 12, 15, 80)),
}
SUPPORT = {"rifle": (14.5, 0, 1.8), "heavy_hip": (11.024, 0, 6.929), "launcher": (6.299, 0, 2.755)}
GRIP = V([3.75, 0, -1.38])


def key(t, *keys):
    return PchipInterpolator([k[0] for k in keys], [k[1:] for k in keys])(t).squeeze()


def pose(kind, action, t):
    ads = action.startswith("aim")
    right = V(STANCES[kind][ads], dtype=float)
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
    }[kind]
    reload = action == "reload"
    kick = swap = release = 0
    if action.endswith("fire"):
        kick = key(t, (0, 0), (0.18, 1), (0.42, 0.54), (0.78, -0.07), (1, 0))
        power = {"pistol": 10, "dual_pistol": 12, "rifle": 5, "heavy_hip": 3, "launcher": 8}[kind]
        right += kick * V([-1.35, 0, 0.42, -power, -1.3, -1.6])
        lean -= 1.8 * kick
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
    for j, weight in enumerate([0.22, 0.58, 1.0]):
        solve("spine_" + str(j), rot(lean * weight, yaw * weight, -1.5 * weight) * rot(-90, 0, -90))
    cant = 4 if ads and kind == "rifle" else 1
    solve("neck_0", rot(lean + 3, yaw * 0.25, cant) * rot(-67, 0, -90))
    solve("head", rot(3 + 14 * swap - 2 * kick, yaw * 0.08 - 7 * swap, cant) * rot(-90, 0, -90))

    # Match the wrist-to-socket calibration in CloneWeaponCatalog. A pistol grip
    # rakes back relative to the bore. The rotary control sits below the forearm.
    pitch, bearing = {
        "rifle": (-21, 21),
        "launcher": (-22, 19),
        "heavy_hip": (16, 13),
        "pistol": (-15, 22),
        "dual_pistol": (-15, 18),
        "throw": (-7, 20),
        "tool": (-10, 18),
    }[kind]
    weapon = rot(*right[3:]) * rot(0, 7, 87).inv()
    trigger_hand = weapon * rot(pitch, bearing, 87)
    offset = {"rifle": [2.2, 2.1, 0], "launcher": [1.5, 0, 0]}.get(kind, [0, 0, 0])
    grip = right[:3] + trigger_hand.apply(GRIP + offset)
    if kind in SUPPORT:
        heavy = kind == "heavy_hip"
        left_rot = weapon * rot(12 if heavy else -9, -53 if heavy else -46, 174 if heavy else 8)
        left = grip + weapon.apply(SUPPORT[kind]) - left_rot.apply([3.4, 0, 1.55])
    elif kind == "dual_pistol":
        left = right[:3] * [1, -1, 1] + [-1.4, 0, -2.5]
        left_rot = (
            rot(right[3] + 3, -right[4], 180 - right[5]) * rot(0, -7, 93).inv() * rot(pitch, -bearing, 93)
        )
    elif kind == "pistol":
        left = right[:3] + [0.7, 4.8, -0.52]
        left_rot = rot(8, -30, 86)
    else:
        left = V([11, 6, 46]) if kind == "tool" else V([13, 7, 50])
        left_rot = rot(-9, -36, 53)
    if reload:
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
        if sign < 0 or kind in ("pistol", "dual_pistol"):
            protract += sign * reach * 14
        lift = (target[2] - 49) * 0.31 + (10 if kind == "launcher" and sign < 0 else 0)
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
        if sign > 0 and (kind not in SUPPORT or reload):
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
        for digit in ("index", "middle", "ring", "pinky", "thumb"):
            base = "finger_" + digit + "_"
            if digit != "thumb":
                solve(bone(base + "meta"))
            trigger = (
                digit == "index" and (sign < 0 or kind == "dual_pistol") and kind not in ("throw", "tool")
            )
            curl = [22 + kick * 9, 38, 19] if trigger else [61, 76, 41]
            if sign > 0 and kind == "pistol":
                curl = [44, 61, 37]
            if digit == "thumb":
                curl = [26, 25, 26]
            for j, value in enumerate(curl):
                name = bone(base + str(j))
                x, _y, z = R.from_quat(BONES[idx[name]][3]).as_euler("xyz", degrees=True)
                relaxed = release if sign < 0 else (0.65 if kind in ("tool", "throw") else 0)
                solve(
                    name,
                    local=rot(-sign * value * (1 - 0.82 * relaxed), z if digit == "thumb" else z * 0.45, x),
                )
    return out


def clips():
    OUT.mkdir(parents=True, exist_ok=True)
    for kind in STANCES:
        actions = {"idle": 90, "aim": 90, "fire": 8, "aim_fire": 8, "reload": 45}
        if kind == "throw":
            actions = {"idle": 90, "toss": 24}
        if kind == "tool":
            actions = {"idle": 90, "use": 30}
        for action, count in actions.items():
            name = kind + "_" + action
            export(name, [pose(kind, action, i / count) for i in range(count + 1)])
            print(name, flush=True)


def build_graph():
    # Keep TiMaN's state machine intact as the final layer, including all timed events.
    from copy import deepcopy

    graph = json.loads((PAD / "human_datapad.ag").read_text())
    base, pad, pad_layer, blend, result = graph["nodes"]
    params = {p["Name"]: p for p in graph["parameters"]}
    names = ["none", *STANCES]
    params["holdtype"].update(ExpectedValues=names, ResolvedOptions=names)
    for name, template in [
        ("airborne_vel_z", "move_z"),
        ("land_type", "holdtype"),
        ("combat_look", "aim_body_weight"),
        ("b_landing", "datapad_open"),
        ("b_fire", "datapad_open"),
        ("b_aim", "datapad_open"),
    ]:
        p = deepcopy(params[template])
        p.update(Name=name, Identifier=guid(name), Group="Clone Combat")
        if name == "combat_look":
            p.update(DefaultFloat=0, RuntimeDefaultFloat=0)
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
        if op == "=":
            return add("IDComparison", Id=sub(args[0]), Comparison="Matches", Ids=[args[1]])
        if op == "<":
            return add(
                "FloatComparison",
                Value=sub(args[0]),
                Comparand=null,
                Comparison="LessThan",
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

    def layer(label, rows, masked, y):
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
                    {"Id": label + "_" + name, "IsEntry": True, "IsFullyInState": True, "IsExit": False}
                ]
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
                    Loop=not timeout and name not in ("jump", "rise") and not name.startswith("land"),
                )
                output.update(Identifier=guid(key + "result"), Pose=link(anim))
                if clip.startswith("human/"):
                    path = "models/citizen_human/animations/clips/" + clip[6:] + ".anim"
                    resource = json.loads((ENGINE / (path + ".meta")).read_text())["guid"]
                else:
                    path = (OUT / (clip + ".anim")).relative_to(ASSETS).as_posix()
                    resource = guid(clip + ".anim")
                anim["DefaultVariationData"]["AnimationName"] = {"Id": resource, "Path": path}
            if not masked:
                state["LayerGraph"] = deepcopy(pad["States"][0]["LayerGraph"])
            masks = state["LayerGraph"]["nodes"]
            masks[-1].update(Identifier=guid(key + "data"))
            if len(masks) == 2:
                masks[0].update(Identifier=guid(key + "mask"))
                masks[-1]["BoneMask"] = link(masks[0], "Mask")
            sm["States"].append(state)
            nodes = []
            tr = deepcopy(pad["GlobalGraph"]["nodes"][0])
            tr.update(
                Identifier=guid(key + "global"),
                StateName=name,
                Duration=duration,
                BlendWeightEasing="InOutCubic",
                Position=f"2650,{i * 220}",
                Condition=condition(expr, nodes, key, i),
            )
            gl.extend([*nodes, tr])
            if timeout:
                conduit = deepcopy(pad["Conduits"][0])
                conduit.update(From=name, To="Off")
                tr = conduit["Graph"]["nodes"][-1]
                nodes = []
                kind = next(k for k in STANCES if clip.startswith(k + "_"))
                expire = ("!", ("&", ("=", "holdtype", kind), ("!", ("timer", timeout))))
                tr.update(
                    Identifier=guid(key + "end"),
                    TransitionName=name + " to Off",
                    Position="1560,0",
                    Duration=0.09,
                    Condition=condition(expire, nodes, key + "end", 0),
                )
                conduit["Graph"]["nodes"] = [*nodes, tr]
                sm["Conduits"].append(conduit)
        overlay = deepcopy(pad_layer)
        overlay.update(Identifier=guid(label + "layer"), Position=f"390,{y}", StateMachine=link(sm))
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
    holds = [("Off", None, none, 0.16, 0)]
    actions = [("Off", None, none, 0.07, 0)]
    for kind in STANCES:
        selected = ("=", "holdtype", kind)
        special = {"throw": "toss", "tool": "use"}.get(kind)
        for aimed in [False] if special else [False, True]:
            choice = selected if special else ("&", selected, "b_aim" if aimed else ("!", "b_aim"))
            name = kind + ("_aim" if aimed else "_idle")
            holds.append((name, name, choice, 0.16, 0))
            name = kind + "_" + (special or ("aim_fire" if aimed else "fire"))
            trigger = "b_fire" if not special else ("!", ("&", ("!", "b_fire"), ("!", "b_reload")))
            actions.append(
                (name, name, ("&", choice, trigger), 0.024, {"throw": 0.71, "tool": 0.91}.get(kind, 0.18))
            )
        if not special:
            name = kind + "_reload"
            actions.append((name, name, ("&", selected, "b_reload"), 0.095, 1.39))
    layer("hold", holds, True, 520)
    layer("action", actions, True, 790)
    pad["Position"], pad_layer["Position"] = "0,1060", "390,1060"
    # Aim the assembled weapon and shoulders as a unit. The pad is composited last.
    aim = []
    pitch, yaw, weight = [
        condition(key, aim, "look", i + 2)
        for i, key in enumerate(["aim_body_pitch", "aim_body_yaw", "combat_look"])
    ]
    for i, control in enumerate(aim):
        control["Position"] = f"780,{400 + i * 160}"
    look = node(
        "LookAtNode",
        "sightline",
        "1180,0",
        Input=link(blend),
        Pitch=pitch,
        Yaw=yaw,
        Weight=weight,
        ReferenceBone="root_IK",
        ReferenceAngles="0,0,0",
        YawLimit=45,
        PitchLimit=50,
        Bones=[
            {"Bone": "spine_2", "Weight": 0.5},
            {"Bone": "spine_1", "Weight": 0.32},
            {"Bone": "spine_0", "Weight": 0.18},
        ],
    )
    final = node(
        "LayerBlendNode",
        "tablet",
        "1590,0",
        Base=link(look),
        Layers=[link(pad_layer, "Layer")],
        OnlySampleBaseRootMotion=True,
    )
    result.update(Position="1960,0", Pose=link(final))
    graph["nodes"].extend([blend, *aim, look, pad, pad_layer, final, result])
    asset(OUT / "human_clone_combat.ag", json.dumps(graph, indent=2) + "\n")


if __name__ == "__main__":
    clips()
    build_graph()
