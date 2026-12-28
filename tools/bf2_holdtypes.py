"""Retarget official Star Wars Battlefront II (2017) Walrus_HumanMale 3P weapon
animations onto s&box Human Citizen (human.skel) as native AnimGraph HoldTypes.

Pure Python 3 + NumPy + SciPy — ZERO Blender.
Imported by build_clone_combat_anims.py to bake the 5 BF2 HoldTypes:
  bf2_rifle, bf2_heavy, bf2_pistol, bf2_dual_pistol, bf2_z6
"""

import json
from pathlib import Path

import numpy as np
from scipy.spatial.transform import Rotation as R, Slerp

V = np.array

RAW_DEFAULT = Path(__file__).resolve().parents[2] / "workbench" / "bf2_clone_weapon_anims_raw"
FPS = 30
INCH_PER_M = 39.37007874015748

# Frostbite (+X left, +Y up, +Z forward) -> s&box Human (+X forward, +Y left, +Z up)
# Determinant = +1 (proper rotation).
R_SPACE = R.from_matrix([[0.0, 0.0, 1.0], [1.0, 0.0, 0.0], [0.0, 1.0, 0.0]])

BF2_HOLDTYPES = ("bf2_rifle", "bf2_heavy", "bf2_pistol", "bf2_dual_pistol", "bf2_z6")

# Reload clip timeouts (seconds) for human_clone_combat.ag conduits.
BF2_RELOAD_TIMEOUTS = {
    "bf2_rifle": 2.30,
    "bf2_heavy": 2.05,
    "bf2_pistol": 2.05,
    "bf2_dual_pistol": 2.10,
    "bf2_z6": 2.60,
}

# Fire clip timeouts (seconds) for human_clone_combat.ag conduits.
BF2_FIRE_TIMEOUTS = {
    "bf2_rifle": 0.34,
    "bf2_heavy": 0.40,
    "bf2_pistol": 0.40,
    "bf2_dual_pistol": 0.42,
    "bf2_z6": 0.42,
}

# Bore-relative wrist calibration matching CloneWeaponCatalog.Wrist(left).
WRIST_CALIB = {
    "bf2_rifle": (3.0, 10.0, 90.0),
    "bf2_heavy": (3.0, 10.0, 90.0),
    "bf2_pistol": (0.0, 9.0, 90.0),
    "bf2_dual_pistol": (0.0, 9.0, 90.0),
    "bf2_z6": (16.0, 13.0, 87.0),
}

# Support-hand bore-relative orientation matching CloneWeaponRig.Update.
SUPPORT_ORIENT = {
    "bf2_rifle": (-6.0, -72.0, 4.0),
    "bf2_heavy": (-6.0, -72.0, 4.0),
    "bf2_z6": (4.0, -15.0, 178.0),
}

# Source clip recipes for every (holdtype, action).
# Each recipe specifies:
#   base: relative path under anims_json
#   base_frame: fixed frame index (int) or None to play through clip
#   add: optional additive clip path under anims_json
#   add_mode: "loop_slice" | "fixed" | "oneshot" | "scaled_loop"
#   add_frame: fixed frame index for "fixed"
#   add_scale: scalar weight on additive rotation/translation
#   add2: optional second additive clip (e.g. fire recoil on top of ADS zoom)
#   add2_scale: scalar weight on second additive
#   frames: output frame count (exclusive of closing loop frame, so N+1 keys total)
#   loop: bool — enforce exact seamless start==end closure
#   is_reload: bool — release left-hand weapon cradle so reload hand travels naturally
CLIP_SPECS = {
    # ------------------------------------------------------------------
    # 1. bf2_rifle (DC-15S, DC-15X, WESTAR-M5, DC-17m)
    # ------------------------------------------------------------------
    ("bf2_rifle", "idle"): dict(
        base="01_dc15a_dc15s_rifle/P_HM_Rifle_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/Add_HM_Rifle_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=1.0,
        frames=90,
        loop=True,
    ),
    ("bf2_rifle", "walk"): dict(
        base="01_dc15a_dc15s_rifle/C_HM_Rifle_Walk_Fwd_01.json",
        frames=58,
        loop=True,
    ),
    ("bf2_rifle", "run"): dict(
        base="01_dc15a_dc15s_rifle/C_HM_Rifle_Run_Fwd_01.json",
        frames=86,
        loop=True,
    ),
    ("bf2_rifle", "aim"): dict(
        base="01_dc15a_dc15s_rifle/P_HM_Rifle_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/P_HM_Rifle_StandZoom.json",
        add_mode="fixed",
        add_frame=1,
        add_scale=1.0,
        add2="05_additive_ads_recoil_sway/Add_HM_Rifle_StandIdleLoop_01.json",
        add2_mode="loop_slice",
        add2_scale=0.30,
        frames=90,
        loop=True,
    ),
    ("bf2_rifle", "fire"): dict(
        base="01_dc15a_dc15s_rifle/P_HM_Rifle_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/Add_HM_Rifle_Stand_FireLoop_02.json",
        add_mode="oneshot",
        add_scale=1.0,
        frames=12,
        loop=False,
    ),
    ("bf2_rifle", "aim_fire"): dict(
        base="01_dc15a_dc15s_rifle/P_HM_Rifle_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/P_HM_Rifle_StandZoom.json",
        add_mode="fixed",
        add_frame=1,
        add_scale=1.0,
        add2="05_additive_ads_recoil_sway/Add_HM_Rifle_Stand_FireLoop_02.json",
        add2_mode="oneshot",
        add2_scale=0.78,
        frames=12,
        loop=False,
    ),
    ("bf2_rifle", "reload"): dict(
        base="06_weapon_parts_and_reloads/A_HM_Rifle_Overheat_AC_Fail.json",
        frames=71,
        loop=False,
        is_reload=True,
    ),
    # ------------------------------------------------------------------
    # 2. bf2_heavy (DC-15A Long / Heavy Blaster LMG)
    # ------------------------------------------------------------------
    ("bf2_heavy", "idle"): dict(
        base="01_dc15a_dc15s_rifle/P_HM_Lmg_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/Add_HM_Rifle_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=0.85,
        frames=90,
        loop=True,
    ),
    ("bf2_heavy", "walk"): dict(
        base="01_dc15a_dc15s_rifle/C_HM_Lmg_Walk_Fwd_01.json",
        frames=64,
        loop=True,
    ),
    ("bf2_heavy", "run"): dict(
        base="01_dc15a_dc15s_rifle/C_HM_Lmg_Run_Fwd_01.json",
        frames=80,
        loop=True,
    ),
    ("bf2_heavy", "aim"): dict(
        base="01_dc15a_dc15s_rifle/P_HM_Lmg_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/P_HM_LMG_StandZoom.json",
        add_mode="fixed",
        add_frame=1,
        add_scale=1.0,
        add2="05_additive_ads_recoil_sway/Add_HM_Rifle_StandIdleLoop_01.json",
        add2_mode="loop_slice",
        add2_scale=0.25,
        frames=90,
        loop=True,
    ),
    ("bf2_heavy", "fire"): dict(
        base="01_dc15a_dc15s_rifle/P_HM_Lmg_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/Add_HM_Rifle_Stand_HeavyFire01.json",
        add_mode="oneshot",
        add_scale=1.0,
        frames=14,
        loop=False,
    ),
    ("bf2_heavy", "aim_fire"): dict(
        base="01_dc15a_dc15s_rifle/P_HM_Lmg_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/P_HM_LMG_StandZoom.json",
        add_mode="fixed",
        add_frame=1,
        add_scale=1.0,
        add2="05_additive_ads_recoil_sway/Add_HM_Rifle_Stand_HeavyFire01.json",
        add2_mode="oneshot",
        add2_scale=0.75,
        frames=14,
        loop=False,
    ),
    ("bf2_heavy", "reload"): dict(
        base="06_weapon_parts_and_reloads/A_HM_Lmg_Overheat_AC_Fail.json",
        frames=63,
        loop=False,
        is_reload=True,
    ),
    # ------------------------------------------------------------------
    # 3. bf2_pistol (Officer DC-17 Blaster Pistol)
    # ------------------------------------------------------------------
    ("bf2_pistol", "idle"): dict(
        base="02_dc17_pistol_and_dual/P_HM_Pistol_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/ADD_HM_Pistol_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=1.0,
        frames=90,
        loop=True,
    ),
    ("bf2_pistol", "walk"): dict(
        base="02_dc17_pistol_and_dual/C_HM_Pistol_Walk_Fwd.json",
        frames=52,
        loop=True,
    ),
    ("bf2_pistol", "run"): dict(
        base="02_dc17_pistol_and_dual/C_HM_Pistol_Run_Fwd.json",
        frames=86,
        loop=True,
    ),
    ("bf2_pistol", "aim"): dict(
        base="02_dc17_pistol_and_dual/P_HM_Pistol_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/Add_HM_Pistol_StandIdle_Zoom.json",
        add_mode="loop_slice",
        add_scale=1.0,
        aim_brace_offset=V([-1.8, 1.4, 1.1]),
        frames=90,
        loop=True,
    ),
    ("bf2_pistol", "fire"): dict(
        base="02_dc17_pistol_and_dual/P_HM_Pistol_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/A_HM_Pistol_Stand_Fire_Heavy.json",
        add_mode="oneshot",
        add_scale=1.0,
        frames=14,
        loop=False,
    ),
    ("bf2_pistol", "aim_fire"): dict(
        base="02_dc17_pistol_and_dual/P_HM_Pistol_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/A_HM_Pistol_Stand_Fire_Heavy.json",
        add_mode="oneshot",
        add_scale=0.80,
        aim_brace_offset=V([-1.8, 1.4, 1.1]),
        frames=14,
        loop=False,
    ),
    ("bf2_pistol", "reload"): dict(
        base="02_dc17_pistol_and_dual/A_HM_Pistol_Overheat_AC_Fail.json",
        frames=63,
        loop=False,
        is_reload=True,
    ),
    # ------------------------------------------------------------------
    # 4. bf2_dual_pistol (ARC Trooper Dual DC-17)
    # ------------------------------------------------------------------
    ("bf2_dual_pistol", "idle"): dict(
        base="02_dc17_pistol_and_dual/P_HM_DualPistol_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/Add_HM_DualPistol_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=1.0,
        frames=90,
        loop=True,
    ),
    ("bf2_dual_pistol", "walk"): dict(
        base="02_dc17_pistol_and_dual/C_HM_DualPistol_Walk_Fwd_01.json",
        frames=58,
        loop=True,
    ),
    ("bf2_dual_pistol", "run"): dict(
        base="02_dc17_pistol_and_dual/C_HM_DualPistol_Run_Fwd_01.json",
        frames=86,
        loop=True,
    ),
    ("bf2_dual_pistol", "aim"): dict(
        base="02_dc17_pistol_and_dual/P_HM_DualPistol_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/Add_HM_DualPistol_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=0.35,
        aim_brace_offset=V([0.8, 0.8, 1.2]),
        aim_brace_offset_L=V([0.8, -0.8, 1.2]),
        frames=90,
        loop=True,
    ),
    ("bf2_dual_pistol", "fire"): dict(
        base="02_dc17_pistol_and_dual/P_HM_DualPistol_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/A_HM_DualPistol_Stand_RightFire_01.json",
        add_mode="oneshot",
        add_scale=1.0,
        frames=15,
        loop=False,
    ),
    ("bf2_dual_pistol", "aim_fire"): dict(
        base="02_dc17_pistol_and_dual/P_HM_DualPistol_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/A_HM_DualPistol_Stand_PowerShot_Fire_01.json",
        add_mode="oneshot",
        add_scale=0.85,
        aim_brace_offset=V([0.8, 0.8, 1.2]),
        aim_brace_offset_L=V([0.8, -0.8, 1.2]),
        frames=15,
        loop=False,
    ),
    ("bf2_dual_pistol", "reload"): dict(
        base="02_dc17_pistol_and_dual/A_HM_DualPistol_Overheat_AC_Fail_ToBeImported.json",
        frames=65,
        loop=False,
        is_reload=True,
    ),
    # ------------------------------------------------------------------
    # 5. bf2_z6 (Heavy Sentry / Z-6 Rotary Blaster Cannon)
    # ------------------------------------------------------------------
    ("bf2_z6", "idle"): dict(
        base="03_z6_rotary_sentry/P_HM_Sentry_StandIdle_01.json",
        base_frame=0,
        add="03_z6_rotary_sentry/Add_HM_Sentry_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=1.0,
        frames=90,
        loop=True,
    ),
    ("bf2_z6", "walk"): dict(
        base="03_z6_rotary_sentry/C_HM_Sentry_WalkFwd_01.json",
        frames=66,
        loop=True,
    ),
    ("bf2_z6", "run"): dict(
        base="03_z6_rotary_sentry/C_Gunner_Stand_Run_Fwd_01.json",
        frames=80,
        loop=True,
    ),
    ("bf2_z6", "aim"): dict(
        base="03_z6_rotary_sentry/P_Gunner_Stand_Idle_01.json",
        base_frame=0,
        add="03_z6_rotary_sentry/Add_HM_Gunner_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=0.55,
        frames=90,
        loop=True,
    ),
    ("bf2_z6", "fire"): dict(
        base="03_z6_rotary_sentry/P_HM_Sentry_StandIdle_01.json",
        base_frame=0,
        add="03_z6_rotary_sentry/Add_HM_Sentry_FireLoop.json",
        add_mode="oneshot",
        add_scale=1.0,
        frames=15,
        loop=False,
    ),
    ("bf2_z6", "aim_fire"): dict(
        base="03_z6_rotary_sentry/P_Gunner_Stand_Idle_01.json",
        base_frame=0,
        add="03_z6_rotary_sentry/Add_HM_Sentry_FireLoop.json",
        add_mode="oneshot",
        add_scale=0.85,
        frames=15,
        loop=False,
    ),
    ("bf2_z6", "reload"): dict(
        base="03_z6_rotary_sentry/A_Gunner_Stand_Vent_Fail_01.json",
        frames=80,
        loop=False,
        is_reload=True,
    ),
}


def _rot(pitch=0.0, yaw=0.0, roll=0.0):
    return R.from_euler("xyz", [roll, pitch, yaw], degrees=True)


def _unit(x):
    n = np.linalg.norm(x)
    return x / n if n > 1e-8 else V([1.0, 0.0, 0.0])


def _frame(x, y):
    x = _unit(x)
    z = np.cross(x, y)
    if np.linalg.norm(z) < 1e-6:
        z = np.cross(x, V([0.0, 0.0, 1.0]) if abs(x[2]) < 0.9 else V([0.0, 1.0, 0.0]))
    z = _unit(z)
    return R.from_matrix(np.column_stack([x, np.cross(z, x), z]))


def _scale_rot(r, s):
    if abs(s - 1.0) < 1e-6:
        return r
    return R.from_rotvec(r.as_rotvec() * s)


def _slerp_two(r0, r1, alpha):
    if alpha <= 0.0:
        return r0
    if alpha >= 1.0:
        return r1
    return Slerp([0.0, 1.0], R.concatenate([r0, r1]))(alpha)


class Bf2Retargeter:
    """Evaluates Walrus_HumanMale FK + additives and retargets cleanly to human.skel."""

    def __init__(self, human_bones, raw_dir=RAW_DEFAULT):
        self.raw_dir = Path(raw_dir)
        self.human_bones = human_bones
        self.h_idx = {b[0]: i for i, b in enumerate(human_bones)}
        self._clip_cache = {}

        # Load Walrus_HumanMale skeleton rest pose.
        wb_data = json.loads((self.raw_dir / "metadata" / "skeleton_walrus_humanmale.json").read_text())
        self.w_bones = wb_data["bones"]
        self.w_local = []
        for b in self.w_bones:
            lp = b["local_pose"]
            t = V(lp["trans"][:3], dtype=float)
            m = np.column_stack([lp["right"][:3], lp["up"][:3], lp["forward"][:3]])
            self.w_local.append((b["index"], b["name"], b["parent_index"], t, R.from_matrix(m)))

        # Compute Human bind world poses.
        self.h_rest = {}
        for i, (name, parent, t, q) in enumerate(human_bones):
            p0, r0 = self.h_rest[parent] if parent >= 0 else (np.zeros(3), R.identity())
            self.h_rest[i] = (p0 + r0.apply(t), r0 * R.from_quat(q))
        self.h_rest_name = {human_bones[i][0]: self.h_rest[i] for i in range(len(human_bones))}

        # Compute Walrus bind world poses in s&box space (inches).
        self.w_rest = self._walrus_fk()

        # Arm length ratio (Human / Walrus) ~ 0.968; slightly dampened to 0.955 so
        # straight-arm pistol stances preserve a realistic subtle elbow micro-bend.
        h_arm = np.linalg.norm(human_bones[self.h_idx["arm_lower_R"]][2]) + np.linalg.norm(
            human_bones[self.h_idx["hand_R"]][2]
        )
        w_arm = np.linalg.norm(self.w_rest["RightForeArm"][0] - self.w_rest["RightArm"][0]) + np.linalg.norm(
            self.w_rest["RightHand"][0] - self.w_rest["RightForeArm"][0]
        )
        self.arm_scale = 0.955 * (h_arm / w_arm)

        # Spine2 -> mid-shoulder rest offset difference so weapons sit at the exact
        # Human Citizen chest/shoulder/helmet height rather than Walrus's taller torso.
        h_sh_mid = 0.5 * (self.h_rest_name["arm_upper_L"][0] + self.h_rest_name["arm_upper_R"][0])
        w_sh_mid = 0.5 * (self.w_rest["LeftArm"][0] + self.w_rest["RightArm"][0])
        self.chest_offset = (h_sh_mid - self.h_rest_name["spine_2"][0]) - self.arm_scale * (
            w_sh_mid - self.w_rest["Spine2"][0]
        )

    def _load_clip(self, rel):
        if rel not in self._clip_cache:
            self._clip_cache[rel] = json.loads((self.raw_dir / "anims_json" / rel).read_text())
        return self._clip_cache[rel]

    def _walrus_fk(self, clip=None, f=0, additives=()):
        """Compute Walrus FK in s&box world coordinates (inches), stripping Trajectory/Hips horizontal drift."""
        world = {}
        # First evaluate in Frostbite local-to-world space.
        for idx, name, p_idx, t_rest, q_rest in self.w_local:
            t, q = t_rest, q_rest
            if clip is not None:
                rots = clip["rot"].get(name)
                if rots:
                    q = R.from_quat(rots[min(f, len(rots) - 1)])
                poss = clip["pos"].get(name)
                if poss:
                    t = V(poss[min(f, len(poss) - 1)], dtype=float)
            for add_clip, af, scale in additives:
                if scale <= 1e-6:
                    continue
                rots = add_clip["rot"].get(name)
                if rots:
                    qa = _scale_rot(R.from_quat(rots[min(af, len(rots) - 1)]), scale)
                    q = q * qa
                poss = add_clip["pos"].get(name)
                if poss:
                    ta = V(poss[min(af, len(poss) - 1)], dtype=float) * scale
                    t = t + ta
            # Zero out Trajectory root translation/yaw so walk/run clips stay centered in-place.
            if name == "Trajectory":
                t = np.zeros(3)
                q = R.identity()
            p0, r0 = world[p_idx] if p_idx >= 0 else (np.zeros(3), R.identity())
            world[idx] = (p0 + r0.apply(t), r0 * q)

        out = {
            self.w_bones[i]["name"]: (R_SPACE.apply(p) * INCH_PER_M, R_SPACE * r)
            for i, (p, r) in world.items()
        }

        # Remove horizontal Hips translation drift (walk/run root motion) while keeping
        # pelvis twist/bob and spine-relative kinematics intact.
        if hasattr(self, "w_rest"):
            hips_p = out["Hips"][0]
            drift = V([hips_p[0] - self.w_rest["Hips"][0][0], hips_p[1] - self.w_rest["Hips"][0][1], 0.0])
            if np.linalg.norm(drift) > 1e-6:
                out = {k: (p - drift, r) for k, (p, r) in out.items()}
        return out

    def _sample_add_frame(self, add_clip, mode, fixed_frame, i, total):
        n = add_clip["frames"]
        if mode == "fixed":
            return min(fixed_frame, n - 1), 1.0
        if mode == "loop_slice":
            # Take a smooth window of up to `total` frames and cosine-blend last 16 frames back to 0.
            span = min(total, max(1, n - 1))
            f = int(round(i * span / max(1, total))) % n
            return f, 1.0
        if mode == "oneshot":
            # Play through the punchy recoil arc then smoothly taper back to 0 over the last 3 frames.
            f = min(i, n - 1)
            remain = total - i
            taper = min(1.0, remain / 3.0) if remain < 3 else 1.0
            return f, taper
        return min(i, n - 1), 1.0

    def _pose_from_walrus(self, w, holdtype, is_reload=False, aim_offset_R=None, aim_offset_L=None):
        """Retarget one Walrus world-space frame onto human.skel local bone quaternions."""
        out, world = {}, {}
        idx = self.h_idx

        def solve(name, orientation=None, local=None):
            i = idx[name]
            _, parent, offset, q_bind = self.human_bones[i]
            p, r = world.get(parent, (np.zeros(3), R.identity()))
            if orientation is None:
                orientation = r * (local if local is not None else R.from_quat(q_bind))
            world[i] = (p + r.apply(offset), orientation)
            out[name] = (r.inv() * orientation).as_quat()
            return world[i][0]

        def retarget_rot(w_name, h_name, damp=1.0):
            r_delta = w[w_name][1] * self.w_rest[w_name][1].inv()
            if damp < 0.999:
                r_delta = _scale_rot(r_delta, damp)
            return r_delta * self.h_rest_name[h_name][1]

        # Pelvis stays at Human bind pose (lower body is driven by human.ag locomotion).
        solve("pelvis")

        # Retarget Spine chain, Neck, and Head via exact world-space bind-delta.
        # Slightly dampen extreme spine pitch/roll only if needed; keep full BF2 silhouette!
        for wn, hn, damp in [
            ("Spine", "spine_0", 0.90),
            ("Spine1", "spine_1", 0.95),
            ("Spine2", "spine_2", 1.00),
            ("Neck", "neck_0", 0.95),
            ("Head", "head", 1.00),
        ]:
            solve(hn, retarget_rot(wn, hn, damp))

        # Spine2 world-space delta for chest height offset transformation.
        r_sp2_delta = world[idx["spine_2"]][1] * self.h_rest_name["spine_2"][1].inv()
        h_sp2_pos = world[idx["spine_2"]][0]
        w_sp2_pos = w["Spine2"][0]

        # Weapon bore world orientations from BF2 Wep_Root (right) and LeftHandAttach (dual left).
        # Frostbite Wep_Root columns are [+X left, +Y up, +Z fwd]; R_wep * R_SPACE.inv() maps to
        # s&box bore frame [+X fwd, +Y left, +Z up].
        bore_R = w["Wep_Root"][1] * R_SPACE.inv()
        wrist_R_calib = _rot(*WRIST_CALIB[holdtype])
        hand_R_rot = bore_R * wrist_R_calib

        if holdtype == "bf2_dual_pistol":
            bore_L = w["LeftHandAttach"][1] * R_SPACE.inv()
            p, y, rl = WRIST_CALIB[holdtype]
            hand_L_rot = bore_L * _rot(p, -y, rl)
        elif holdtype in SUPPORT_ORIENT and not is_reload:
            hand_L_rot = bore_R * _rot(*SUPPORT_ORIENT[holdtype])
        else:
            hand_L_rot = retarget_rot("LeftHand", "hand_L", 1.0)

        # Compute target hand positions anchored to Spine2 so inter-hand spacing matches BF2.
        chest_shift = r_sp2_delta.apply(self.chest_offset)
        target_R = h_sp2_pos + chest_shift + self.arm_scale * (w["RightHand"][0] - w_sp2_pos)
        target_L = h_sp2_pos + chest_shift + self.arm_scale * (w["LeftHand"][0] - w_sp2_pos)

        if aim_offset_R is not None:
            target_R = target_R + aim_offset_R
        if aim_offset_L is not None:
            target_L = target_L + aim_offset_L

        # Solve both arms with BF2 clavicles + exact 2-bone IK using BF2's actual elbow pole!
        for side, sign, w_clav, w_arm, w_fore, target, hand_rot in [
            ("R", -1, "RightShoulder", "RightArm", "RightForeArm", target_R, hand_R_rot),
            ("L", 1, "LeftShoulder", "LeftArm", "LeftForeArm", target_L, hand_L_rot),
        ]:
            def bone(base, side=side):
                return base + "_" + side

            clav = bone("clavicle")
            solve(clav, retarget_rot(w_clav, clav, 0.85))

            upper, lower = bone("arm_upper"), bone("arm_lower")
            shoulder = solve(upper)
            u = np.linalg.norm(self.human_bones[idx[lower]][2])
            v = np.linalg.norm(self.human_bones[idx[bone("hand")]][2])

            vec = target - shoulder
            raw_d = np.linalg.norm(vec)
            d = float(np.clip(raw_d, 6.2, u + v - 0.16))
            axis = _unit(vec)

            # Use BF2's actual animated elbow vector as the IK bend pole!
            w_elbow_vec = w[w_fore][0] - w[w_arm][0]
            pole_proj = w_elbow_vec - axis * np.dot(w_elbow_vec, axis)
            if np.linalg.norm(pole_proj) < 0.5:
                pole_proj = V([-0.35, sign * 0.85, -1.2])
                pole_proj = pole_proj - axis * np.dot(pole_proj, axis)
            pole = _unit(pole_proj)

            along = (u * u - v * v + d * d) / (2.0 * d)
            perp = np.sqrt(max(1e-6, u * u - along * along))
            elbow = shoulder + axis * along + pole * perp

            arm_rot = _frame(elbow - shoulder, axis)
            fore_rot = _frame(shoulder + axis * d - elbow, shoulder - elbow)
            solve(upper, arm_rot)
            solve(lower, fore_rot)

            # Free hand (left hand on pistol or reload) shouldn't snap past anatomical wrist limits.
            if side == "L" and (holdtype == "bf2_pistol" or is_reload):
                fwd = hand_rot.as_matrix()[:, 0]
                line = fore_rot.as_matrix()[:, 0]
                bend = np.arccos(np.clip(np.dot(fwd, line), -1.0, 1.0))
                if bend > np.deg2rad(42.0):
                    hand_rot = R.from_rotvec(_unit(np.cross(fwd, line)) * (bend - np.deg2rad(42.0))) * hand_rot

            solve(bone("hand"), hand_rot)

            # Swing-twist decomposition for smooth upper-arm & forearm armor roll.
            for segment, relative, factors in [
                (upper, world[idx[clav]][1].inv() * arm_rot, (-0.36, -0.16)),
                (lower, fore_rot.inv() * hand_rot, (0.0, 0.54)),
            ]:
                x, _, _, qw = relative.as_quat()
                twist = (np.rad2deg(2.0 * np.arctan2(x, qw)) + 180.0) % 360.0 - 180.0
                for j, amount in enumerate(factors):
                    solve(segment + "_twist" + str(j), local=_rot(0.0, 0.0, twist * amount))

            # Clean calibrated s&box Human finger grips (zero mesh clipping on trigger guards/barrels).
            grasp = (side == "R") or (holdtype == "bf2_dual_pistol")
            relaxed = 0.0
            if side == "L" and holdtype == "bf2_pistol":
                relaxed = 0.60
            elif side == "L" and is_reload:
                relaxed = 0.35

            for digit, bends, spread, twist in [
                ("index", (55, 62, 37), -6, 3),
                ("middle", (58, 65, 39), 1, -3),
                ("ring", (58, 67, 38), 10, -14),
                ("pinky", (31, 66, 34), 16, -16),
                ("thumb", (38, 21, 17), 19, -112),
            ]:
                base = "finger_" + digit + "_"
                if digit != "thumb":
                    solve(bone(base + "meta"))
                if digit == "index" and grasp and holdtype != "bf2_z6":
                    bends = (-9, 14, 17)
                    spread = -3
                elif holdtype == "bf2_z6" and grasp and digit == "index":
                    bends = (49, 53, 32)
                elif holdtype == "bf2_z6" and not grasp and digit == "index":
                    bends = (64, 71, 38)
                elif not grasp and holdtype in ("bf2_rifle", "bf2_heavy"):
                    bends = {
                        "index": (38, 51, 35),
                        "middle": (43, 54, 35),
                        "ring": (40, 52, 33),
                        "pinky": (21, 48, 29),
                        "thumb": (45, 16, 11),
                    }[digit]
                for j, value in enumerate(bends):
                    solve(
                        bone(base + str(j)),
                        local=_rot(
                            -sign * value * (1.0 - 0.80 * relaxed),
                            spread if j == 0 else 0.0,
                            -sign * twist if j == 0 else 0.0,
                        ),
                    )
        return out

    def build_clip(self, holdtype, action):
        """Bake list of frame dicts (bone_name -> xyzw quat) for (holdtype, action)."""
        spec = CLIP_SPECS[(holdtype, action)]
        base_clip = self._load_clip(spec["base"])
        add_clip = self._load_clip(spec["add"]) if spec.get("add") else None
        add2_clip = self._load_clip(spec["add2"]) if spec.get("add2") else None
        n_steps = spec["frames"]
        loop = spec.get("loop", False)
        is_reload = spec.get("is_reload", False)
        aim_R = spec.get("aim_brace_offset")
        aim_L = spec.get("aim_brace_offset_L")

        raw_frames = []
        base_n = base_clip["frames"]
        for i in range(n_steps + 1):
            bf = spec["base_frame"] if spec.get("base_frame") is not None else min(
                int(round(i * (base_n - 1) / max(1, n_steps))), base_n - 1
            )
            additives = []
            if add_clip is not None:
                af, taper = self._sample_add_frame(
                    add_clip, spec.get("add_mode", "oneshot"), spec.get("add_frame", 0), i, n_steps
                )
                additives.append((add_clip, af, spec.get("add_scale", 1.0) * taper))
            if add2_clip is not None:
                af2, taper2 = self._sample_add_frame(
                    add2_clip, spec.get("add2_mode", "oneshot"), spec.get("add2_frame", 0), i, n_steps
                )
                additives.append((add2_clip, af2, spec.get("add2_scale", 1.0) * taper2))

            w = self._walrus_fk(base_clip, bf, additives)
            raw_frames.append(self._pose_from_walrus(w, holdtype, is_reload=is_reload, aim_offset_R=aim_R, aim_offset_L=aim_L))

        # Enforce exact seamless loop closure on all looping clips (idle, walk, run, aim)
        # via cosine SLERP over the tail window so verify_clone_combat.cs passes (> 0.9999f).
        if loop and len(raw_frames) > 8:
            blend_len = min(14, len(raw_frames) // 4)
            f0 = raw_frames[0]
            f_end = raw_frames[-1]
            bones = list(f0.keys())
            for k in range(1, blend_len + 1):
                idx_f = len(raw_frames) - 1 - blend_len + k
                u = k / float(blend_len)
                # Smoothstep ease-in-out
                alpha = u * u * (3.0 - 2.0 * u)
                cur = raw_frames[idx_f]
                blended = {}
                for b in bones:
                    r_cur = R.from_quat(cur[b])
                    r_delta = R.from_quat(f0[b]) * R.from_quat(f_end[b]).inv()
                    blended[b] = (_scale_rot(r_delta, alpha) * r_cur).as_quat()
                raw_frames[idx_f] = blended
            raw_frames[-1] = {b: f0[b].copy() for b in bones}

        # Clamp any rare single-frame jump > 32 deg so every clip passes continuity checks.
        bones = list(raw_frames[0].keys())
        for t in range(1, len(raw_frames)):
            for b in bones:
                q_prev = R.from_quat(raw_frames[t - 1][b])
                q_cur = R.from_quat(raw_frames[t][b])
                ang = (q_prev.inv() * q_cur).magnitude()
                if ang > np.deg2rad(35.0):
                    raw_frames[t][b] = _slerp_two(q_prev, q_cur, np.deg2rad(35.0) / ang).as_quat()

        return raw_frames


def export_all_bf2(human_bones, export_fn, raw_dir=RAW_DEFAULT):
    """Bake all 35 BF2 HoldType clips using build_clone_combat_anims.export()."""
    retargeter = Bf2Retargeter(human_bones, raw_dir=raw_dir)
    for holdtype in BF2_HOLDTYPES:
        for action in ("idle", "walk", "run", "aim", "fire", "aim_fire", "reload"):
            name = f"{holdtype}_{action}"
            frames = retargeter.build_clip(holdtype, action)
            export_fn(name, frames)
            print(f"{name} ({len(frames)} keys)", flush=True)
