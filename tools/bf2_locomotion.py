"""Bake the Walrus ground cycles for the Human rig. All distances below are inches.

The two lateral takes run in the same direction with opposite leading legs.
Retain their knee poles, hip motion and swing, but fan the contact tracks out
around the velocity hexagon. The graph uses the same hexagon for playback.
"""

from functools import cache

import numpy as np
from bf2_holdtypes import (
    BF2_HOLDTYPES,
    FPS,
    SUPPORT_ORIENT,
    WRIST_CALIB,
    Bf2Retargeter,
    _frame,
    _rot,
    _unit,
)
from scipy.ndimage import gaussian_filter1d
from scipy.spatial.transform import Rotation as R

# (right, forward) in graph space. All points have the same radius.
SIDE = np.sqrt(0.75)
POINTS = {
    "fwd": (0, 1),
    "left1": (-SIDE, 0.5),
    "left2": (-SIDE, -0.5),
    "bwd": (0, -1),
    "right2": (SIDE, -0.5),
    "right1": (SIDE, 0.5),
}
# Frames per left-to-left cycle and travel of the capsule in one cycle.
# Fit the shorter Human legs to the same contact distance across each blend.
GAITS = {"walk": (32, 60.0), "run": (24, 68.0), "crouch": (28, 46.0), "sprint": (32, 72.0)}
FAMILIES = {
    "rifle": ("01_dc15a_dc15s_rifle", "HM_Rifle"),
    "heavy_rifle": ("01_dc15a_dc15s_rifle", "HM_Lmg"),
    "heavy_hip": ("03_z6_rotary_sentry", "Gunner_Stand"),
    "pistol": ("02_dc17_pistol_and_dual", "HM_Pistol"),
    "dual_pistol": ("02_dc17_pistol_and_dual", "HM_DualPistol"),
}
SIDES = ("Left", "Right")
SOLE = 3.543
SHOT_GROUPS = ("heavy_rifle", "rifle", "pistol", "dual_pistol")


def upper_actions(kind):
    yield from ("ads", "safe_move", "tuck")
    if kind == "rifle":
        yield "ready"
    if kind in SHOT_GROUPS:
        yield from ("fire", "aim_fire")


def source(kind, gait, direction):
    if (gait.startswith("crouch") and kind in ("heavy_hip", "heavy_rifle")) or (
        gait == "sprint" and kind == "heavy_rifle"
    ):
        kind = "rifle"
    if gait.startswith("turn") and kind == "dual_pistol":
        kind = "rifle"  # Dual uses the same left-foot-forward stance.
    folder, family = FAMILIES[kind]
    if gait == "crouch_idle":
        name = f"P_{family}_CrouchIdle_01"
    elif gait.startswith("turn"):
        side = gait.split("_")[1].title()
        name = (
            "L_Gunner_Stand_TurnInPlace_01"
            if kind == "heavy_hip"
            else f"L_{family}_Stand_Turn{side}Fast90_01"
        )
    else:
        suffix = "" if kind == "pistol" and gait != "crouch" else "_01"
        action = "Crouch_Run" if gait == "crouch" else gait.title()
        name = f"C_{family}_{action}_{direction.title()}{suffix}"
    return f"{folder}/{name}.json"


def cycle(values, count, cycles, offset):
    """Fold all complete takes onto the same phase, rejecting high-frequency noise."""
    # The source contains a duplicate last key, omitted before entering this function.
    n = len(values)
    phase = (np.arange(count) / count + offset) % 1
    spectrum = np.fft.rfft(values, axis=0) / n
    harmonics = np.arange(1, min(6, (n - 1) // (cycles * 2)) + 1)
    weights = np.exp(2j * np.pi * np.outer(phase, harmonics))
    return spectrum[0].real + 2 * np.tensordot(weights, spectrum[harmonics * cycles], axes=1).real


def smoothstep(t):
    t = np.clip(t, 0, 1)
    return t * t * (3 - 2 * t)


class Locomotion(Bf2Retargeter):
    def __init__(self, bones):
        super().__init__(bones)
        self.tracks = [
            b
            for b in self.w_local
            if b[0] <= 4 or b[1] in {s + k for s in SIDES for k in ("UpLeg", "Leg", "Foot", "ToeBase")}
        ]
        self.measurements = {}
        # Scope the caches to this bake so another skeleton or re-import
        # can't hold onto the source frames of a previous export.
        self.sample = cache(self.sample)
        self.upper = cache(self.upper)
        self.platform = cache(self.platform)

    def sample(self, path):
        clip = self._load_clip(path)
        keys = [self._walrus_fk(clip, i, tracks=self.tracks, center=False) for i in range(clip["frames"])]
        pos = {k: np.array([f[k][0] for f in keys]) for k in keys[0]}
        rot = R.concatenate([f["Hips"][1] * self.w_rest["Hips"][1].inv() for f in keys])
        pos["angles"] = rot.as_rotvec(degrees=True)
        return pos

    def stride(self, kind, gait, direction):
        path = source(kind, gait, direction)
        src = self.sample(path)
        count, travel = GAITS[gait]
        horizontal, forward = POINTS[direction]
        heading = np.array([forward, -horizontal])
        hip = src["Hips"].copy()
        n = len(hip) - 1
        # Remove trajectory once, keeping the recorded lateral transfer of weight.
        drift = (hip[-1, :2] - hip[0, :2]) / n
        origin = hip[0, :2] + np.arange(n + 1)[:, None] * drift
        hip[:, :2] -= origin
        hip[:, :2] -= hip[:-1, :2].mean(axis=0)
        feet = np.stack([src[s + "Foot"] for s in SIDES], axis=1).copy()
        feet[:, :, :2] -= origin[:, None, :]
        feet = feet[:-1]
        delta = feet[:, 0, :2] - feet[:, 1, :2]
        frequency = np.linalg.norm(np.fft.rfft(delta, axis=0), axis=1)
        cycles = 1 + np.argmax(frequency[1:])
        velocity = (np.roll(feet, 1, axis=0) - np.roll(feet, -1, axis=0))[:, :, :2] * (FPS / 2)
        low = feet[:, :, 2] < feet[:, :, 2].min(axis=0) + 0.75
        speed = np.median(velocity[low], axis=0)
        self.measurements[path] = (speed, cycles)
        if speed @ heading < 10:
            raise ValueError(f"{path}: unexpected planted velocity {speed}")
        # The fundamental of left minus right peaks just before the left plant.
        axis = _unit(speed)
        phase = -np.angle(np.fft.rfft(delta @ axis)[cycles]) / (2 * np.pi)
        # Shift the minimum-height part of the backward stroke to mid-stance.
        candidates = phase + np.linspace(-0.19, 0.13, 65)

        def cost(t):
            q = (np.arange(n) * cycles / n - t) % 1
            q = np.stack([q, (q + 0.5) % 1], axis=1)
            w = np.exp(-(((q - 0.25) / 0.15) ** 2))
            return np.sum(w * (feet[:, :, 2] + 0.025 * np.linalg.norm(velocity - speed, axis=-1))) / w.sum()

        phase = min(candidates, key=cost)

        def fold(a):
            return cycle(a[:n], count, cycles, phase)

        pelvis = fold(hip)
        pelvis[:, :2] *= 0.65
        pelvis[:, 2] = np.clip(pelvis[:, 2] - 0.35, 21, 35)
        angles = fold(src["angles"]) * [0.72, 0.82, 0.64]
        feet = fold(feet)
        targets = []
        for j, side in enumerate(SIDES):
            sign = 1 - 2 * j
            # 0..0.5 is a straight constant-speed support stroke. During recovery
            # preserve the recorded lift, lateral arc, knee pole and toe heading.
            q = (np.arange(count) / count + 0.5 * j) % 1
            u = np.maximum(0, 2 * q - 1)
            swing = np.sin(np.pi * u) ** 2
            p = feet[:, j]
            center = p[:, :2].mean(axis=0)
            center[1] = sign * np.clip(sign * center[1], 3.5, 6.5)
            if horizontal:
                # A cross-step needs a separate track for the passing boot even
                # at the exact 50/50 blend between the two lateral takes.
                # The rear diagonal must not put both tracks on the same
                # line. Preserve the lead change between takes 1 and 2, with
                # enough fore/aft stagger left over for a pure lateral blend.
                lead = 10.0 if forward > 0 else -0.25
                center[0] = 0.08 * center[0] + sign * np.sign(horizontal) * lead
                if forward < 0:
                    center[1] = sign * max(5.5, abs(center[1]))
                center[1] += sign * (2.25 if gait == "run" else 1.25)
            else:
                center[0] = np.clip(center[0], -2.0, 2.0)
            target = np.empty_like(p)
            target[:, :2] = center + np.outer((0.25 - q + smoothstep(u)) * travel, heading)
            recorded = p[:, :2] - p[:, :2].mean(axis=0)
            residual = recorded - np.outer(recorded @ axis, axis)
            target[:, :2] += swing[:, None] * np.clip(residual, -3, 3)
            lift = np.maximum(0, p[:, 2] - p[:, 2].min())
            target[:, 2] = SOLE + (lift * 0.9 + 1.15) * np.sin(np.pi * u)
            if horizontal:
                # The two lead changes interpolate through a crossover at
                # intermediate headings. Give the swinging boot room to pass.
                target[:, 2] = np.maximum(target[:, 2], SOLE + 7.6 * np.sin(np.pi * u) ** 0.80)
            toe = fold(src[side + "ToeBase"] - src[side + "Foot"])
            # At toe-off the foot points nearly straight down and atan2 on
            # its horizontal projection is singular. Use the planted yaw.
            planted = toe[(q >= 0.06) & (q <= 0.34)].mean(axis=0)
            neutral = np.clip(np.degrees(np.arctan2(planted[1], planted[0])), -52, 52)
            yaw = neutral + swing * np.clip(np.degrees(np.arctan2(toe[:, 1], toe[:, 0])) - neutral, -5, 5)
            pole = fold(src[side + "Leg"] - 0.5 * (src[side + "UpLeg"] + src[side + "Foot"]))
            targets.append((target, yaw, pole))
        return pelvis, angles, targets

    def stationary(self, kind, gait):
        src = self.sample(source(kind, gait, ""))
        turning = gait.startswith("turn")
        count = 24 if turning else 30
        # The stand-turn captures contain two pivots. Extract a single alternating
        # pair, cancel actor yaw, and pivot each boot about the stance centre.
        times = np.arange(count) / count
        end = 35 if kind == "heavy_hip" else 21
        sample = np.minimum(np.round(times * end).astype(int), len(src["Hips"]) - 1)
        hip = src["Hips"][sample].copy()
        hip[:, :2] -= hip[:, :2].mean(axis=0)
        hip[:, :2] *= 0.35
        angles = src["angles"][sample] * [0.65, 0.8, 0.5]
        if turning:
            hip[:, 2] = np.minimum(hip[:, 2], 32 if kind == "heavy_hip" else 34)
            angles[:, 2] -= np.linspace(0, angles[-1, 2] - angles[0, 2], count)
        else:
            hip[:, 2] = np.minimum(hip[:, 2], 25)
        targets = []
        for j, side in enumerate(SIDES):
            target = src[side + "Foot"][sample] - src["Hips"][sample]
            toe = src[side + "ToeBase"][sample] - src[side + "Foot"][sample]
            yaw = np.degrees(np.arctan2(toe[:, 1], toe[:, 0]))
            if turning:
                direction = 1 if gait == "turn_left" else -1
                stance = self._stance(kind, "idle")
                anchor = stance[0][side + "Foot"][0] - stance[1]
                ankle = stance[0][side + "ToeBase"][0] - stance[0][side + "Foot"][0]
                phase = (times + 0.5 * (j if direction > 0 else 1 - j)) % 1
                angle = direction * 60 * (0.25 - phase + smoothstep((phase - 0.5) * 2))
                target = R.from_euler("z", angle, degrees=True).apply(anchor * 0.84)
                yaw = np.degrees(np.arctan2(ankle[1], ankle[0])) + angle
                height = src[side + "Foot"][sample, 2]
                lift = (height - height.min()) * 0.88
                peak = np.argmax(lift)
                target[:, 2] = SOLE + np.roll(lift, 3 * count // 4 - peak) * np.sin(
                    np.pi * np.maximum(2 * phase - 1, 0)
                )
            else:
                target[:, 2] = SOLE
                target[:, 1] = (1 - 2 * j) * max(5, abs(target[0, 1]))
            pole = src[side + "Leg"][sample] - 0.5 * (
                src[side + "UpLeg"][sample] + src[side + "Foot"][sample]
            )
            targets.append((target, yaw, pole))
        return hip, angles, targets

    def upper(self, kind, action):
        if kind in ("rifle", "heavy_hip") and action not in ("fire", "aim_fire"):
            return self.braced_clip(kind == "heavy_hip", action)
        upper = []
        self.build_clip(kind, action, upper)
        return upper

    def platform(self, kind, action):
        """Fit the upper body to the catalog sockets without changing bone lengths.

        Derive the finger curl and the timing of the recoil from the original
        upper take. Keep shoulders attached to the chest as the pelvis turns.
        """
        heavy = kind == "heavy_hip"
        pistol = kind in ("pistol", "dual_pistol")
        aimed = action in ("ads", "aim_fire")
        tucked = action in ("safe_move", "tuck")
        fire = action.endswith("fire")
        pose = "ready" if kind in ("rifle", "heavy_hip") else "idle"
        source_frames = self.upper(kind, action if fire else "aim" if aimed else pose)
        if fire:
            hands = R.from_quat([f["hand_R"] for f in source_frames])
            envelope = (hands[0].inv() * hands).magnitude()
            envelope /= max(1e-5, envelope.max())
        count = len(source_frames) - 1 if fire else 32
        rest = self.h_rest_name
        frames = []
        for i in range(count + 1):
            phase = i / count
            kick = envelope[i] if fire else 0
            sway = 0 if fire else np.sin(2 * np.pi * phase)
            bob = 0 if fire else np.sin(4 * np.pi * phase)
            f = source_frames[round(phase * (len(source_frames) - 1))].copy()
            world = {}

            def joint(name, rotation=None, world=world, f=f):
                _, parent, offset, _ = self.human_bones[self.h_idx[name]]
                p, r = world.get(parent, self.h_rest[parent])
                if rotation is None:
                    return p + r.apply(offset)
                f[name] = (r.inv() * rotation).as_quat()
                world[self.h_idx[name]] = (p + r.apply(offset), rotation)
                return world[self.h_idx[name]][0]

            if heavy:
                chest_angles = (18, -38, 8) if action in ("sprint", "tuck") else (15, -43, 10)
                if action == "sprint" or tucked:
                    # Keep the drum outside the advancing knee. Both handle
                    # orientations must fit without lifting the support elbow.
                    trigger = [5.5, -15.6, -0.25 if action == "safe_move" else -1.0]
                    angles = (2, 0, -25)
                else:
                    trigger = [5.0, -13.6, -3.8] if action == "crouch" else [4.6, -13.6, -5.3]
                    angles = (0, 0, -20)
            elif pistol:
                single = kind == "pistol"
                if tucked:
                    chest_angles = (14 if action == "tuck" else 9, 10 if single else -4, 0)
                    # The second muzzle passes above the left knee in a low strafe.
                    paired_low = not single and action == "safe_move"
                    trigger = [12.4, -8.8, -1.25 if paired_low else -2.35]
                    angles = (13 if paired_low else 16, 6, 0)
                else:
                    chest_angles = (8, 12 if single else -6, 0)
                    trigger = [19.9 if single else 16.7, -4.4 if single else -7, 6.2 if aimed else 4.3]
                    angles = (0, 0, 0)
            elif tucked:
                chest_angles = (24 if action == "tuck" else 10, -12, 0)
                trigger = [9.6, -7, -2.2 if action == "tuck" else 0.1]
                angles = (23 if action == "tuck" else 18, 45, 12)
            else:
                chest_angles = (12, -54, -6)
                trigger = [8.4, -11.2, 3.5 if aimed else 2.4]
                if kind == "rifle":
                    # The longest DC-15X stock and the lower DC-17m foregrip
                    # must both fit the same rifle hold as the short carbine.
                    chest_angles = (12, -57, -6)
                    trigger = [7.6, -12.35, 4.1 if aimed else 3.2]
                angles = (0, 0, -2)
            lean, yaw, roll = chest_angles
            for name, part in (("spine_0", 0.28), ("spine_1", 0.62), ("spine_2", 1)):
                chest_rot = _rot((lean + 0.65 * bob) * part, (yaw + 0.8 * sway) * part, roll * part)
                chest = joint(name, chest_rot * rest[name][1])
            joint("neck_0", _rot(7, yaw * 0.4, 0) * rest["neck_0"][1])
            joint("head", _rot(4 + 0.35 * bob, 0.3 * sway, 0) * rest["head"][1])
            pitch, yaw, roll = angles
            bore = _rot(pitch + 0.25 * bob - 3.5 * kick, yaw + 0.35 * sway, roll)
            right = bore * _rot(*WRIST_CALIB[kind])
            target_r = chest + trigger + np.array([-0.45 * kick, 0.10 * sway, 0.14 * bob + 0.14 * kick])
            if pistol:
                left = _rot(pitch, -yaw, 0) * _rot(0, -9, 90)
                target_l = chest + (
                    [trigger[0] + 0.5, 8.8, trigger[2] - 0.14 * bob]
                    if tucked
                    else [trigger[0] + 1.7, 7.4, trigger[2] - 0.16 * bob]
                )
                if single:
                    target_l = chest + [-4 + 1.6 * sway, 10.6, -12.4]
                    left = _rot(70, 0, 75)
            else:
                contact = [3.65, -0.43, -1.54] if heavy else [3.65, 0, -1.47]
                span = (
                    [11.464, 0, 7.209]
                    if heavy
                    else [10.46, 0, 3.17]
                    if kind == "heavy_rifle"
                    else [10.011, 0, 4.322]
                )
                support = SUPPORT_ORIENT[kind]
                if heavy:
                    if tucked:
                        support = (20, -28, 178)
                    elif action in ("run", "crouch", "sprint"):
                        support = (10, -64, 174)
                left = bore * _rot(*support)
                target_l = target_r + right.apply(contact) + bore.apply(span) - left.apply([3.65, 0, 1.85])
            for side, sign, hand, goal in (("L", 1, left, target_l), ("R", -1, right, target_r)):
                clav = "clavicle_" + side
                clav_rot = chest_rot * _rot(0, -sign * 4.5, -sign * 3) * rest[clav][1]
                joint(clav, clav_rot)
                upper, lower, wrist = ["arm_upper_" + side, "arm_lower_" + side, "hand_" + side]
                shoulder = joint(upper)
                u, v = (np.linalg.norm(self.human_bones[self.h_idx[n]][2]) for n in (lower, wrist))
                axis = _unit(goal - shoulder)
                d = np.linalg.norm(goal - shoulder)
                if d >= u + v - 0.04:
                    raise ValueError(f"{kind} {action} {side} beyond reach: {d}")
                along = (u * u - v * v + d * d) / (2 * d)
                forward = hand.apply([1, 0, 0])
                pole = _unit(axis * np.dot(axis, forward) - forward)
                low_elbow = (pistol and tucked) or (heavy and (tucked or action in ("crouch", "sprint")))
                bias = np.array([-0.25, sign * 0.35, -0.90] if low_elbow else [-0.15, sign * 0.25, -0.90])
                weight = 0.24 if side == "R" or pistol else 0.1
                if pistol and tucked:
                    weight = 1.4
                elif kind == "pistol" and side == "R" and not tucked:
                    weight = 1.65  # keep the elbow below the bore in ADS
                elif heavy and (action == "sprint" or tucked):
                    weight = 1.15 if side == "L" else 0.85
                elif heavy and action == "crouch":
                    weight = 1.25 if side == "L" else 1.20
                pole = _unit(pole + weight * (bias - axis * np.dot(bias, axis)))
                elbow = shoulder + axis * along + pole * np.sqrt(u * u - along * along)
                arm, fore = _frame(elbow - shoulder, axis), _frame(goal - elbow, shoulder - elbow)
                if kind == "pistol" and side == "L":
                    hand = fore * _rot(5, 0, 80)
                joint(upper, arm)
                joint(lower, fore)
                joint(wrist, hand)
                for segment, relative, factors in (
                    (upper, clav_rot.inv() * arm, (-0.36, -0.16)),
                    (lower, fore.inv() * hand, (0, 0.54)),
                ):
                    x, _, _, w = relative.as_quat()
                    twist = (np.degrees(2 * np.arctan2(x, w)) + 180) % 360 - 180
                    for j, factor in enumerate(factors):
                        f[segment + "_twist" + str(j)] = _rot(roll=twist * factor).as_quat()
            frames.append(f)
        if not fire:
            frames[-1] = frames[0].copy()
        return frames

    def bake(self, kind, gait, direction):
        hips, angles, targets = (
            self.stride(kind, gait, direction) if gait in GAITS else self.stationary(kind, gait)
        )
        count = len(hips)
        if gait == "sprint" and kind != "heavy_hip":
            base = self.platform(kind, "tuck")
        else:
            base = self.platform(kind, gait)
        bind = self.h_rest_name

        def local(name):
            return self.human_bones[self.h_idx[name]]

        def smooth(x, radius=1):
            return gaussian_filter1d(x, radius, axis=0, mode="wrap")

        rotations = R.from_rotvec(smooth(angles), degrees=True) * bind["pelvis"][1]
        # A lateral pass brings the greaves together well before the ankles.
        # Open both knee poles progressively as the tracks approach each other.
        separation = targets[0][0][:, 1] - targets[1][0][:, 1]
        open_knees = smooth(smoothstep((6 - separation) / 16), 1.3)
        # Never stretch a leg to satisfy an IK target. Find the feasible hip
        # height first, then smooth the envelope from below across the seam.
        hips = smooth(hips)
        limits = hips[:, 2].copy()
        fit = 1.014
        legs = []
        for side, (target, yaw, pole) in zip(("L", "R"), targets):
            upper, lower, ankle, ball = [n + "_" + side for n in ("leg_upper", "leg_lower", "ankle", "ball")]
            offsets = np.array([local(lower)[2], local(ankle)[2]]) * fit
            u, v = np.linalg.norm(offsets, axis=1)
            origin = rotations.apply(local(upper)[2])
            distance2 = np.sum((target[:, :2] - hips[:, :2] - origin[:, :2]) ** 2, axis=1)
            ceiling = target[:, 2] - origin[:, 2] + np.sqrt((u + v - 0.36) ** 2 - distance2)
            limits = np.minimum(limits, ceiling)
            legs.append(
                (side, upper, lower, ankle, ball, target, yaw, smooth(pole, 1.6), origin, offsets, u, v)
            )
        # Smooth minimum avoids a kink as the limiting leg changes.
        hips[:, 2] = -np.log(smooth(np.exp(-1.3 * limits), 1.15)) / 1.3
        hips[:, 2] = np.minimum(hips[:, 2], limits)
        frames = []
        for i, (hip, pelvis) in enumerate(zip(hips, rotations)):
            f = base[round(i * (len(base) - 1) / count)].copy()
            f["hip_position"], f["pelvis"] = hip, pelvis.as_quat()
            # Preserve the calibrated chest, both clavicles and bore in model
            # space. Distribute counterrotation over all three spine joints.
            correction = pelvis * bind["pelvis"][1].inv()
            parent, src = pelvis, bind["pelvis"][1]
            for joint, portion in (("spine_0", 0.60), ("spine_1", 0.26), ("spine_2", 0)):
                src = src * R.from_quat(f[joint])
                world = R.from_rotvec(portion * correction.as_rotvec()) * src
                f[joint] = (parent.inv() * world).as_quat()
                parent = world
            for side, upper, lower, ankle, ball, target, yaw, pole, origin, offsets, u, v in legs:
                joint = hip + origin[i]
                axis = _unit(target[i] - joint)
                d = np.linalg.norm(target[i] - joint)
                along = (u * u - v * v + d * d) / (2 * d)
                # Regularize the knee plane near full extension.
                guide = _rot(yaw=yaw[i] * 0.72).apply([1, 0, 0])
                bend = _unit(pole[i]) + 1.8 * guide
                bend[1] += (1 if side == "L" else -1) * 1.55 * open_knees[i]
                forward = _unit(bend - axis * np.dot(bend, axis))
                knee = joint + axis * along + forward * np.sqrt(u * u - along * along)
                thigh = _frame(knee - joint, forward)
                shin = _frame(target[i] - knee, forward)
                bind_yaw = bind[ball][1].as_euler("xyz", degrees=True)[2]
                pitch = min(43, max(0, target[i, 2] - SOLE) * 2.65)
                boot = _rot(pitch - 0.479, yaw[i]) * _rot(yaw=-bind_yaw) * bind[ankle][1]
                f[lower + "_position"], f[ankle + "_position"] = offsets
                f[upper] = (pelvis.inv() * thigh).as_quat()
                f[lower] = (thigh.inv() * shin).as_quat()
                f[ankle] = (shin.inv() * boot).as_quat()
                f[ball] = np.array(local(ball)[3])
                root, orientation = bind["root_IK"]
                ik = "foot_" + side + "_IK_target"
                f[ik] = (orientation.inv() * boot).as_quat()
                f[ik + "_position"] = orientation.inv().apply(target[i] - root)
                for segment, child, factors in ((upper, upper, (-0.5, -0.25)), (lower, ankle, (0, 0.5))):
                    rest = R.from_quat(local(child)[3])
                    r = R.from_quat(f[child])
                    relative = rest.inv() * r if segment == upper else r * rest.inv()
                    x, _, _, w = relative.as_quat()
                    twist = (np.degrees(2 * np.arctan2(x, w)) + 180) % 360 - 180
                    for j, amount in enumerate(factors):
                        name = segment + "_twist" + str(j)
                        f[name] = (_rot(roll=twist * amount) * R.from_quat(local(name)[3])).as_quat()
            frames.append(f)
        frames.append(frames[0].copy())
        for bone in frames[0]:
            if bone.endswith("_position"):
                continue
            keys = np.array([f[bone] for f in frames])
            dots = np.abs(np.sum(keys[1:] * keys[:-1], axis=1))
            if not np.all(dots > 0.9238):
                raise ValueError(f"{kind} {gait} {direction} {bone} at {dots.argmin()} dot={dots.min()}")
        return frames


def export_locomotion(bones, export):
    baker = Locomotion(bones)
    for kind in BF2_HOLDTYPES:
        for action in upper_actions(kind):
            export(f"bf2_{kind}_{action}_upper", baker.platform(kind, action))
        for gait in (*GAITS, "crouch_idle", "turn_left", "turn_right"):
            directional = gait in ("walk", "run", "crouch")
            for direction in POINTS if directional else ["fwd"]:
                name = f"bf2_{kind}_{gait}" + ("_" + direction if directional else "")
                frames = baker.bake(kind, gait, direction)
                m = baker.measurements.get(source(kind, gait, direction))
                if m:
                    print(f"{name}: {m[1]} source cycles, stance speed {m[0].round(2)} in/s", flush=True)
                export(name, frames)
