"""Retarget official Star Wars Battlefront II (2017) Walrus_HumanMale 3P weapon
animations onto s&box Human Citizen (human.skel) as native AnimGraph HoldTypes.

Pure Python 3 + NumPy + SciPy — ZERO Blender.
Imported by build_clone_combat_anims.py to bake the 5 primary blaster HoldTypes:
  rifle, heavy_rifle, pistol, dual_pistol, heavy_hip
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

BF2_HOLDTYPES = ("pistol", "dual_pistol", "rifle", "heavy_rifle", "heavy_hip")

# Reload clip timeouts (seconds) for human_clone_combat.ag conduits.
BF2_RELOAD_TIMEOUTS = {
    "rifle": 2.30,
    "heavy_rifle": 2.05,
    "pistol": 2.05,
    "dual_pistol": 2.10,
    "heavy_hip": 2.60,
}

# Fire clip timeouts (seconds) for human_clone_combat.ag conduits.
BF2_FIRE_TIMEOUTS = {
    "rifle": 0.34,
    "heavy_rifle": 0.40,
    "pistol": 0.40,
    "dual_pistol": 0.42,
    "heavy_hip": 0.42,
}

# Bore-relative wrist calibration matching CloneWeaponCatalog.Wrist(left).
WRIST_CALIB = {
    "rifle": (3.0, 10.0, 90.0),
    "heavy_rifle": (3.0, 10.0, 90.0),
    "pistol": (0.0, 9.0, 90.0),
    "dual_pistol": (0.0, 9.0, 90.0),
    "heavy_hip": (16.0, 13.0, 87.0),
}

# Support-hand bore-relative orientation matching CloneWeaponRig.Update.
SUPPORT_ORIENT = {
    "rifle": (-6.0, -72.0, 4.0),
    "heavy_rifle": (-6.0, -72.0, 4.0),
    "heavy_hip": (28.0, -40.0, 174.0),
}

CLIP_SPECS = {
    # ------------------------------------------------------------------
    # 1. rifle (DC-15S, DC-15X, WESTAR-M5, DC-17m)
    # ------------------------------------------------------------------
    ("rifle", "idle"): dict(
        base="01_dc15a_dc15s_rifle/P_HM_Rifle_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/Add_HM_Rifle_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=1.0,
        frames=90,
        loop=True,
    ),
    ("rifle", "walk"): dict(
        base="01_dc15a_dc15s_rifle/C_HM_Rifle_Walk_Fwd_01.json",
        frames=58,
        loop=True,
    ),
    ("rifle", "run"): dict(
        base="01_dc15a_dc15s_rifle/C_HM_Rifle_Run_Fwd_01.json",
        frames=86,
        loop=True,
    ),
    ("rifle", "aim"): dict(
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
    ("rifle", "fire"): dict(
        base="01_dc15a_dc15s_rifle/P_HM_Rifle_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/Add_HM_Rifle_Stand_FireLoop_02.json",
        add_mode="oneshot",
        add_scale=1.0,
        frames=12,
        loop=False,
    ),
    ("rifle", "aim_fire"): dict(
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
    ("rifle", "reload"): dict(
        base="06_weapon_parts_and_reloads/A_HM_Rifle_Overheat_AC_Fail.json",
        frames=71,
        loop=False,
        is_reload=True,
    ),
    ("rifle", "safe"): dict(
        base="01_dc15a_dc15s_rifle/T_RelaxedToReady.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/Add_HM_Rifle_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=0.50,
        stance_clip="01_dc15a_dc15s_rifle/T_RelaxedToReady.json",
        aim_brace_offset=V([0.6, 0.2, 0.4]),
        frames=90,
        loop=True,
    ),
    ("rifle", "safe_walk"): dict(
        base="01_dc15a_dc15s_rifle/T_RelaxedToReady.json",
        base_frame=0,
        motion="01_dc15a_dc15s_rifle/C_HM_Rifle_Walk_Fwd_01.json",
        motion_bob=0.75,
        frames=44,
        loop=True,
    ),
    ("rifle", "safe_run"): dict(
        base="01_dc15a_dc15s_rifle/T_RelaxedToReady.json",
        base_frame=0,
        motion="01_dc15a_dc15s_rifle/C_HM_Rifle_Run_Fwd_01.json",
        motion_bob=0.95,
        frames=86,
        loop=True,
    ),
    # ------------------------------------------------------------------
    # 2. heavy_rifle (DC-15A Long / Heavy Blaster LMG)
    # ------------------------------------------------------------------
    ("heavy_rifle", "idle"): dict(
        base="01_dc15a_dc15s_rifle/P_HM_Lmg_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/Add_HM_Rifle_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=0.85,
        frames=90,
        loop=True,
    ),
    ("heavy_rifle", "walk"): dict(
        base="01_dc15a_dc15s_rifle/C_HM_Lmg_Walk_Fwd_01.json",
        frames=64,
        loop=True,
    ),
    ("heavy_rifle", "run"): dict(
        base="01_dc15a_dc15s_rifle/C_HM_Lmg_Run_Fwd_01.json",
        frames=80,
        loop=True,
    ),
    ("heavy_rifle", "aim"): dict(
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
    ("heavy_rifle", "fire"): dict(
        base="01_dc15a_dc15s_rifle/P_HM_Lmg_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/Add_HM_Rifle_Stand_HeavyFire01.json",
        add_mode="oneshot",
        add_scale=0.38,  # Keep the recoiling stock in the gap between the ribs and upper arm.
        frames=14,
        loop=False,
    ),
    ("heavy_rifle", "aim_fire"): dict(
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
    ("heavy_rifle", "reload"): dict(
        base="06_weapon_parts_and_reloads/A_HM_Lmg_Overheat_AC_Fail.json",
        frames=63,
        loop=False,
        is_reload=True,
    ),
    ("heavy_rifle", "safe"): dict(
        base="01_dc15a_dc15s_rifle/T_RelaxedToReady.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/Add_HM_Rifle_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=0.45,
        stance_clip="01_dc15a_dc15s_rifle/T_RelaxedToReady.json",
        aim_brace_offset=V([2.0, -0.4, 0.8]),
        frames=90,
        loop=True,
    ),
    ("heavy_rifle", "safe_walk"): dict(
        base="01_dc15a_dc15s_rifle/T_RelaxedToReady.json",
        base_frame=0,
        motion="01_dc15a_dc15s_rifle/C_HM_Lmg_Walk_Fwd_01.json",
        motion_bob=0.75,
        frames=64,
        loop=True,
    ),
    ("heavy_rifle", "safe_run"): dict(
        base="01_dc15a_dc15s_rifle/T_RelaxedToReady.json",
        base_frame=0,
        motion="01_dc15a_dc15s_rifle/C_HM_Lmg_Run_Fwd_01.json",
        motion_bob=0.95,
        frames=80,
        loop=True,
    ),
    # ------------------------------------------------------------------
    # 3. pistol (Officer DC-17 Blaster Pistol)
    # ------------------------------------------------------------------
    ("pistol", "idle"): dict(
        base="02_dc17_pistol_and_dual/P_HM_Pistol_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/ADD_HM_Pistol_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=1.0,
        frames=90,
        loop=True,
    ),
    ("pistol", "walk"): dict(
        base="02_dc17_pistol_and_dual/C_HM_Pistol_Walk_Fwd.json",
        frames=52,
        loop=True,
    ),
    ("pistol", "run"): dict(
        base="02_dc17_pistol_and_dual/C_HM_Pistol_Run_Fwd.json",
        frames=86,
        loop=True,
    ),
    ("pistol", "aim"): dict(
        base="02_dc17_pistol_and_dual/P_HM_Pistol_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/Add_HM_Pistol_StandIdle_Zoom.json",
        add_mode="loop_slice",
        add_scale=1.0,
        aim_brace_offset=V([-1.8, 1.4, 1.1]),
        frames=90,
        loop=True,
    ),
    ("pistol", "fire"): dict(
        base="02_dc17_pistol_and_dual/P_HM_Pistol_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/A_HM_Pistol_Stand_Fire_Heavy.json",
        add_mode="oneshot",
        add_scale=1.0,
        frames=14,
        loop=False,
    ),
    ("pistol", "aim_fire"): dict(
        base="02_dc17_pistol_and_dual/P_HM_Pistol_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/A_HM_Pistol_Stand_Fire_Heavy.json",
        add_mode="oneshot",
        add_scale=0.80,
        aim_brace_offset=V([-1.8, 1.4, 1.1]),
        frames=14,
        loop=False,
    ),
    ("pistol", "reload"): dict(
        base="02_dc17_pistol_and_dual/A_HM_Pistol_Overheat_AC_Fail.json",
        frames=63,
        loop=False,
        is_reload=True,
    ),
    ("pistol", "safe"): dict(
        base="02_dc17_pistol_and_dual/P_HM_Pistol_Relaxed_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/ADD_HM_Pistol_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=0.50,
        stance_clip="01_dc15a_dc15s_rifle/T_RelaxedToReady.json",
        aim_brace_offset=V([-3.2, -1.2, -4.0]),
        frames=90,
        loop=True,
    ),
    ("pistol", "safe_walk"): dict(
        base="02_dc17_pistol_and_dual/P_HM_Pistol_Relaxed_01.json",
        base_frame=0,
        motion="02_dc17_pistol_and_dual/C_HM_Pistol_Walk_Fwd.json",
        motion_bob=0.80,
        aim_brace_offset=V([-3.2, -1.2, -4.0]),
        frames=52,
        loop=True,
    ),
    ("pistol", "safe_run"): dict(
        base="02_dc17_pistol_and_dual/P_HM_Pistol_Relaxed_01.json",
        base_frame=0,
        motion="02_dc17_pistol_and_dual/C_HM_Pistol_Run_Fwd.json",
        motion_bob=1.00,
        aim_brace_offset=V([-3.2, -1.2, -4.0]),
        frames=86,
        loop=True,
    ),
    # ------------------------------------------------------------------
    # 4. dual_pistol (ARC Trooper Dual DC-17)
    # ------------------------------------------------------------------
    ("dual_pistol", "idle"): dict(
        base="02_dc17_pistol_and_dual/P_HM_DualPistol_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/Add_HM_DualPistol_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=1.0,
        frames=90,
        loop=True,
    ),
    ("dual_pistol", "walk"): dict(
        base="02_dc17_pistol_and_dual/C_HM_DualPistol_Walk_Fwd_01.json",
        frames=58,
        loop=True,
    ),
    ("dual_pistol", "run"): dict(
        base="02_dc17_pistol_and_dual/C_HM_DualPistol_Run_Fwd_01.json",
        frames=86,
        loop=True,
    ),
    ("dual_pistol", "aim"): dict(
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
    ("dual_pistol", "fire"): dict(
        base="02_dc17_pistol_and_dual/P_HM_DualPistol_StandIdle_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/A_HM_DualPistol_Stand_RightFire_01.json",
        add_mode="oneshot",
        add_scale=1.0,
        frames=15,
        loop=False,
    ),
    ("dual_pistol", "aim_fire"): dict(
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
    ("dual_pistol", "reload"): dict(
        base="02_dc17_pistol_and_dual/A_HM_DualPistol_Overheat_AC_Fail_ToBeImported.json",
        frames=65,
        loop=False,
        is_reload=True,
    ),
    ("dual_pistol", "safe"): dict(
        base="02_dc17_pistol_and_dual/P_ARC_DualPistol_Relaxed_01.json",
        base_frame=0,
        add="05_additive_ads_recoil_sway/Add_HM_DualPistol_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=0.50,
        stance_clip="01_dc15a_dc15s_rifle/T_RelaxedToReady.json",
        aim_brace_offset=V([1.2, 4.2, -3.5]),
        aim_brace_offset_L=V([-4.2, -0.6, -2.8]),
        frames=90,
        loop=True,
    ),
    ("dual_pistol", "safe_walk"): dict(
        base="02_dc17_pistol_and_dual/P_ARC_DualPistol_Relaxed_01.json",
        base_frame=0,
        motion="02_dc17_pistol_and_dual/C_HM_DualPistol_Walk_Fwd_01.json",
        motion_bob=0.80,
        aim_brace_offset=V([1.2, 4.2, -3.5]),
        aim_brace_offset_L=V([-4.2, -0.6, -2.8]),
        frames=58,
        loop=True,
    ),
    ("dual_pistol", "safe_run"): dict(
        base="02_dc17_pistol_and_dual/P_ARC_DualPistol_Relaxed_01.json",
        base_frame=0,
        motion="02_dc17_pistol_and_dual/C_HM_DualPistol_Run_Fwd_01.json",
        motion_bob=1.00,
        aim_brace_offset=V([1.2, 4.2, -3.5]),
        aim_brace_offset_L=V([-4.2, -0.6, -2.8]),
        frames=86,
        loop=True,
    ),
    # ------------------------------------------------------------------
    # 5. heavy_hip (Heavy Sentry / Z-6 Rotary Blaster Cannon)
    # ------------------------------------------------------------------
    ("heavy_hip", "idle"): dict(
        base="03_z6_rotary_sentry/P_HM_Sentry_StandIdle_01.json",
        base_frame=0,
        add="03_z6_rotary_sentry/Add_HM_Sentry_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=1.0,
        frames=90,
        loop=True,
    ),
    ("heavy_hip", "walk"): dict(
        base="03_z6_rotary_sentry/C_HM_Sentry_WalkFwd_01.json",
        frames=66,
        loop=True,
    ),
    ("heavy_hip", "run"): dict(
        base="03_z6_rotary_sentry/C_Gunner_Stand_Run_Fwd_01.json",
        frames=80,
        loop=True,
    ),
    ("heavy_hip", "aim"): dict(
        base="03_z6_rotary_sentry/P_Gunner_Stand_Idle_01.json",
        base_frame=0,
        add="03_z6_rotary_sentry/Add_HM_Gunner_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=0.55,
        frames=90,
        loop=True,
    ),
    ("heavy_hip", "fire"): dict(
        base="03_z6_rotary_sentry/P_HM_Sentry_StandIdle_01.json",
        base_frame=0,
        add="03_z6_rotary_sentry/Add_HM_Sentry_FireLoop.json",
        add_mode="oneshot",
        add_scale=1.0,
        frames=15,
        loop=False,
    ),
    ("heavy_hip", "aim_fire"): dict(
        base="03_z6_rotary_sentry/P_Gunner_Stand_Idle_01.json",
        base_frame=0,
        add="03_z6_rotary_sentry/Add_HM_Sentry_FireLoop.json",
        add_mode="oneshot",
        add_scale=0.85,
        frames=15,
        loop=False,
    ),
    ("heavy_hip", "reload"): dict(
        base="03_z6_rotary_sentry/P_HM_Sentry_StandIdle_01.json",
        base_frame=0,
        add="03_z6_rotary_sentry/Add_HM_Sentry_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=0.35,
        frames=80,
        loop=False,
        z6_cool_reload=True,
    ),
    ("heavy_hip", "safe"): dict(
        base="01_dc15a_dc15s_rifle/T_RelaxedToReady.json",
        base_frame=0,
        add="03_z6_rotary_sentry/Add_HM_Sentry_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=0.45,
        stance_clip="01_dc15a_dc15s_rifle/T_RelaxedToReady.json",
        z6_safe_carry=True,
        frames=90,
        loop=True,
    ),
    ("heavy_hip", "safe_walk"): dict(
        base="01_dc15a_dc15s_rifle/T_RelaxedToReady.json",
        base_frame=0,
        motion="01_dc15a_dc15s_rifle/C_HM_Rifle_Walk_Fwd_01.json",
        motion_bob=0.70,
        z6_safe_carry=True,
        frames=58,
        loop=True,
    ),
    ("heavy_hip", "safe_run"): dict(
        base="01_dc15a_dc15s_rifle/T_RelaxedToReady.json",
        base_frame=0,
        motion="01_dc15a_dc15s_rifle/C_HM_Rifle_Run_Fwd_01.json",
        motion_bob=1.00,
        z6_safe_carry=True,
        frames=86,
        loop=True,
    ),
    ("heavy_hip", "crouch_walk"): dict(
        base="03_z6_rotary_sentry/P_HM_Sentry_StandIdle_01.json",
        base_frame=0,
        add="03_z6_rotary_sentry/Add_HM_Sentry_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=0.35,
        frames=36,
        loop=True,
    ),
    ("heavy_hip", "safe_crouch_walk"): dict(
        base="01_dc15a_dc15s_rifle/T_RelaxedToReady.json",
        base_frame=0,
        add="03_z6_rotary_sentry/Add_HM_Sentry_StandIdleLoop_01.json",
        add_mode="loop_slice",
        add_scale=0.35,
        z6_safe_carry=True,
        frames=36,
        loop=True,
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

        wb_data = json.loads((self.raw_dir / "metadata" / "skeleton_walrus_humanmale.json").read_text())
        self.w_bones = wb_data["bones"]
        self.w_local = []
        for b in self.w_bones:
            lp = b["local_pose"]
            t = V(lp["trans"][:3], dtype=float)
            m = np.column_stack([lp["right"][:3], lp["up"][:3], lp["forward"][:3]])
            self.w_local.append((b["index"], b["name"], b["parent_index"], t, R.from_matrix(m)))

        self.h_rest = {}
        for i, (name, parent, t, q) in enumerate(human_bones):
            p0, r0 = self.h_rest[parent] if parent >= 0 else (np.zeros(3), R.identity())
            self.h_rest[i] = (p0 + r0.apply(t), r0 * R.from_quat(q))
        self.h_rest_name = {human_bones[i][0]: self.h_rest[i] for i in range(len(human_bones))}

        self.w_rest = self._walrus_fk()

        h_arm = np.linalg.norm(human_bones[self.h_idx["arm_lower_R"]][2]) + np.linalg.norm(
            human_bones[self.h_idx["hand_R"]][2]
        )
        w_arm = np.linalg.norm(self.w_rest["RightForeArm"][0] - self.w_rest["RightArm"][0]) + np.linalg.norm(
            self.w_rest["RightHand"][0] - self.w_rest["RightForeArm"][0]
        )
        self.arm_scale = 0.955 * (h_arm / w_arm)

        h_sh_mid = 0.5 * (self.h_rest_name["arm_upper_L"][0] + self.h_rest_name["arm_upper_R"][0])
        w_sh_mid = 0.5 * (self.w_rest["LeftArm"][0] + self.w_rest["RightArm"][0])
        self.chest_offset = (h_sh_mid - self.h_rest_name["spine_2"][0]) - self.arm_scale * (
            w_sh_mid - self.w_rest["Spine2"][0]
        )

    def _load_clip(self, rel):
        if rel not in self._clip_cache:
            self._clip_cache[rel] = json.loads((self.raw_dir / "anims_json" / rel).read_text())
        return self._clip_cache[rel]

    def _walrus_fk(self, clip=None, f=0, additives=(), *, tracks=None, center=True):
        """Return model-space inches. A track subset must include all its ancestors."""
        world = {}
        for idx, name, p_idx, t_rest, q_rest in self.w_local if tracks is None else tracks:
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
            if name == "Trajectory":
                t = np.zeros(3)
                q = R.identity()
            p0, r0 = world[p_idx] if p_idx >= 0 else (np.zeros(3), R.identity())
            world[idx] = (p0 + r0.apply(t), r0 * q)

        out = {
            self.w_bones[i]["name"]: (R_SPACE.apply(p) * INCH_PER_M, R_SPACE * r)
            for i, (p, r) in world.items()
        }

        if center and hasattr(self, "w_rest"):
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
            span = min(total, max(1, n - 1))
            f = int(round(i * span / max(1, total))) % n
            return f, 1.0
        if mode == "oneshot":
            f = min(i, n - 1)
            remain = total - i
            taper = min(1.0, remain / 3.0) if remain < 3 else 1.0
            return f, taper
        return min(i, n - 1), 1.0

    def _pose_from_walrus(
        self,
        w,
        holdtype,
        is_reload=False,
        aim_offset_R=None,
        aim_offset_L=None,
        z6_safe_carry=False,
        z6_move_bob=None,
        rifle_safe_bob=None,
        walking_center=False,
        z6_cool_u=None,
        z6_crouch_u=None,
        action="idle",
    ):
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

        solve("pelvis")

        z6_cool = z6_cool_u is not None
        z6_cool_dip = z6_cool_eff = z6_catch = z6_vent = z6_lift_brace = z6_sway = 0.0
        if z6_cool:
            u = float(z6_cool_u)
            def _ss(a, b, x):
                t = float(np.clip((x - a) / (b - a), 0.0, 1.0))
                return t * t * (3.0 - 2.0 * t)
            # Snappy heavy drop (0..16%), active vent/cooling shakes (16..60%), slow heavy lift (60..100%).
            drop_t = float(np.clip(u / 0.16, 0.0, 1.0))
            dip_down = 1.0 - (1.0 - drop_t) ** 3
            dip_up = 1.0 - _ss(0.60, 1.00, u)
            z6_cool_dip = dip_down * dip_up
            # Heavy momentum catch & rebound right as the barrel hits the bottom of the plunge.
            z6_catch = float(np.sin(np.pi * np.clip((u - 0.12) / 0.16, 0.0, 1.0)) ** 2) if 0.12 <= u <= 0.28 else 0.0
            # Two deliberate cooling/venting shakes while held down (rolls & bobs the cannon and torso).
            vent_env = _ss(0.18, 0.28, u) * (1.0 - _ss(0.54, 0.64, u))
            z6_vent = float(np.sin(2.0 * np.pi * (u - 0.20) / 0.34)) * vent_env
            z6_sway = float(np.cos(2.0 * np.pi * (u - 0.20) / 0.34)) * vent_env
            # Brief downward anticipation dip before heaving the heavy rotary cannon back up.
            heave_dip = float(np.sin(np.pi * np.clip((u - 0.54) / 0.12, 0.0, 1.0))) if 0.54 <= u <= 0.66 else 0.0
            # Backward torso/shoulder counter-brace while hoisting the heavy weapon slowly back up.
            z6_lift_brace = float(np.sin(np.pi * np.clip((u - 0.60) / 0.36, 0.0, 1.0)) ** 1.4) if 0.60 <= u <= 0.96 else 0.0
            z6_cool_eff = float(np.clip(z6_cool_dip + 0.14 * z6_catch + 0.06 * z6_vent + 0.09 * heave_dip, 0.0, 1.16))

        z6_combat = holdtype == "heavy_hip" and not is_reload and not z6_safe_carry
        z6_crouch_move = holdtype == "heavy_hip" and action in ("crouch_walk", "safe_crouch_walk")
        if z6_safe_carry:
            z6_torso_yaw = -16.0
        elif z6_cool:
            z6_torso_yaw = 18.0 - 9.5 * z6_cool_eff + 4.5 * z6_vent + 3.5 * z6_lift_brace
        elif z6_combat:
            # Slightly un-blade the Sentry torso (head stays straight forward) so both arms reach
            # the heavy Z-6 naturally with a much straighter left elbow (~30-42 deg vs 95 deg).
            z6_torso_yaw = 14.0 if action in ("aim", "aim_fire") else (10.0 if action in ("walk", "run", "crouch_walk") else 18.0)
        else:
            z6_torso_yaw = 0.0
        for wn, hn, damp, ty_frac, lean_f, head_p in [
            ("Spine", "spine_0", 0.90, 0.30, 0.25, 0.0),
            ("Spine1", "spine_1", 0.95, 0.65, 0.35, 0.0),
            ("Spine2", "spine_2", 1.00, 1.00, 0.40, 0.0),
            ("Neck", "neck_0", 0.95, 0.35, 0.00, 5.5),
            ("Head", "head", 1.00, 0.00, 0.00, 10.5),
        ]:
            rot = retarget_rot(wn, hn, damp)
            if z6_torso_yaw or (z6_cool and (lean_f or head_p)):
                if z6_cool:
                    # Spine drops visibly into the plunge, sways with vent shakes, and counter-leans back on lift.
                    spine_pitch = (13.0 * z6_cool_eff + 3.0 * z6_catch - 5.5 * z6_lift_brace) * lean_f
                    head_pitch = head_p * (z6_cool_eff + 0.15 * z6_catch - 0.30 * z6_lift_brace)
                    pitch_add = spine_pitch + head_pitch
                    yaw_add = (6.0 * z6_cool_dip - 4.5 * z6_vent) if head_p else z6_torso_yaw * ty_frac
                    roll_add = (3.2 * z6_vent + 2.0 * z6_sway - 2.2 * z6_lift_brace) * lean_f + (2.5 * z6_vent if head_p else 0.0)
                else:
                    pitch_add, yaw_add, roll_add = 0.0, z6_torso_yaw * ty_frac, 0.0
                rot = _rot(pitch_add, yaw_add, roll_add) * rot
            solve(hn, rot)

        r_sp2_delta = world[idx["spine_2"]][1] * self.h_rest_name["spine_2"][1].inv()
        h_sp2_pos = world[idx["spine_2"]][0]
        w_sp2_pos = w["Spine2"][0]
        dc15a_carry = holdtype == "heavy_rifle" and action in ("idle", "fire")
        rifle_move = holdtype == "rifle" and action in ("walk", "run")
        safe_move = rifle_safe_bob is not None
        dc15a_move = holdtype == "heavy_rifle" and action in ("walk", "run")
        pistol_move = holdtype == "pistol" and action in ("walk", "run")
        dual_pistol_move = holdtype == "dual_pistol" and action in ("walk", "run")

        if z6_safe_carry:
            # Natural heavy-gunner relaxed safety carry for Z-6:
            # Straighter hanging arms (~22 deg L / ~33 deg R elbow bend) and lower cannon carry
            # (~28 deg down, ~42 deg left) with a straight, unbent left wrist (~21 deg) wrapped
            # naturally around the cylindrical top carry handle.
            # When walking/running on safety (z6_move_bob), apply the real BF2 stride bounce & sway
            # so the torso, arms, and cannon move dynamically with every step.
            bob_pos = z6_move_bob[0] if z6_move_bob is not None else np.zeros(3)
            bob_pyr = z6_move_bob[1] if z6_move_bob is not None else (0.0, 0.0, 0.0)
            r_gun_base = _rot(0.0, -z6_torso_yaw, 0.0) * r_sp2_delta
            if action == "safe_crouch_walk":
                # Compensate Citizen Crouch_Walk spine_2 (+37 deg forward lean) under weapon_move mask
                # so the Z-6 rides cleanly above & clear of the raised knees while Citizen drives torso & head.
                bore_R = r_gun_base * _rot(-18.0, 26.0, -4.0)
                hand_R_rot = bore_R * _rot(*WRIST_CALIB[holdtype])
                hand_L_rot = bore_R * _rot(20.0, -28.0, 178.0)
                target_R = h_sp2_pos + r_gun_base.apply(V([11.0, -7.8, -2.5]))
            else:
                bore_R = r_gun_base * _rot(28.0 + bob_pyr[0], 42.0 + bob_pyr[1], -2.0 + bob_pyr[2])
                hand_R_rot = bore_R * _rot(*WRIST_CALIB[holdtype])
                hand_L_rot = bore_R * _rot(20.0, -28.0, 178.0)
                target_R = h_sp2_pos + r_gun_base.apply(V([4.0, -8.8, -13.0]) + bob_pos)
            if action == "safe":
                # Bring the rear housing ahead of the thigh on the forward stride.
                target_R += V([4.45, 0, 4.25] if walking_center else [3.4, 0, 3.65])
            grip_R = target_R + hand_R_rot.apply(V([3.65, -0.43, -1.54]))
            target_L = grip_R + bore_R.apply(V([11.464, 0.0, 7.209])) - hand_L_rot.apply(V([3.65, 0.0, 1.85]))
        else:
            bore_R = w["Wep_Root"][1] * R_SPACE.inv()
            if safe_move:
                # Citizen already drives the moving spine. Keep the relaxed carry
                # and the recorded hand oscillation in chest space.
                lateral, rise, travel = rifle_safe_bob
                carbine = holdtype == "rifle"
                pitch, yaw, roll = (27.6, 49.4, 46.8) if carbine else (21.8, 41.1, 8.5)
                bore_R = r_sp2_delta * _rot(pitch - .6 * rise, yaw + .5 * lateral, roll + .4 * travel)
            elif rifle_move:
                # The two rifle takes have different wrist centers from the gunner.
                # Retain their chest-local sway without doubling Citizen's torso lean.
                walk = action == "walk"
                wrist = self.arm_scale * w["Spine2"][1].inv().apply(w["RightHand"][0] - w_sp2_pos)
                center = [7.73, 11.67, 1.54] if walk else [5.98, 11.25, -3.74]
                lateral, rise, travel = wrist - center
                pitch, yaw, roll = (-5.85, 46.7, -10.4) if walk else (-10.0, 49.53, -8.54)
                bore_R = r_sp2_delta * _rot(pitch - 0.6 * rise, yaw + 0.5 * lateral, roll + 0.4 * travel)
            elif dc15a_move:
                # Preserve the recorded wrist bob in chest space. Citizen supplies the
                # moving spine, so take out the source lean before placing the stock.
                wrist = self.arm_scale * w["Spine2"][1].inv().apply(w["RightHand"][0] - w_sp2_pos)
                center = [-4.08, 6.47, -5.29] if action == "walk" else [-4.18, 5.83, -6.35]
                lateral, rise, travel = wrist - center
                bore_R = r_sp2_delta * _rot(-4.5 - 1.8 * rise, 43.5 + 0.8 * lateral, -10.0 + travel)
            elif dc15a_carry:
                # Cant the pad toward the flank and open the elbow as the rifle rolls in recoil.
                elbow_swing = np.deg2rad(-19.5) - 2.0 * bore_R.as_euler("xyz")[0]
                bore_R = _rot(-1.0, 5.0, -2.5) * bore_R
            elif pistol_move:
                # Anchor DC-17 straight ahead (+X) in chest space instead of inheriting BF2's
                # bladed officer spine yaw (-35 deg right under Citizen's weapon_move mask).
                walk = action == "walk"
                wrist = self.arm_scale * w["Spine2"][1].inv().apply(w["RightHand"][0] - w_sp2_pos)
                bob_x = float(np.clip(wrist[2] * 0.12, -1.2, 1.2))
                bob_y = float(np.clip(wrist[0] * 0.08, -0.8, 0.8))
                bob_z = float(np.clip((wrist[1] - 4.0) * 0.15, -1.0, 1.0))
                p_pitch = (-2.0 if walk else -10.0) - 1.5 * bob_z
                p_yaw = (6.0 if walk else 4.0) + 1.2 * bob_y
                bore_R = r_sp2_delta * _rot(p_pitch, p_yaw, 0.0)
            elif dual_pistol_move:
                # Keep both ARC DC-17 pistols aiming straight forward (+X) at chest-ready height
                # instead of splayed outward or waving up beside the helmet.
                walk = action == "walk"
                wristR = self.arm_scale * w["Spine2"][1].inv().apply(w["RightHand"][0] - w_sp2_pos)
                wristL = self.arm_scale * w["Spine2"][1].inv().apply(w["LeftHand"][0] - w_sp2_pos)
                bob_x = float(np.clip((wristR[2] - wristL[2]) * 0.12, -1.2, 1.2))
                bob_z = float(np.clip((wristR[1] - wristL[1]) * 0.15, -1.0, 1.0))
                d_pitch = (-12.0 if walk else -20.0)
                bore_R = r_sp2_delta * _rot(d_pitch - 1.5 * bob_z, 4.0, 0.0)
            elif z6_cool:
                # Snappy barrel-dip cooling cycle with active heat-vent rolls and slow heavy hoist.
                bore_R = bore_R * _rot(
                    7.0 + 28.0 * z6_cool_eff + 3.5 * z6_vent,
                    22.0 * z6_cool_eff - 5.0 * z6_vent,
                    11.0 * z6_cool_dip + 11.0 * z6_vent,
                )
            elif z6_combat:
                if action == "crouch_walk":
                    # Under weapon_move mask, Citizen's Crouch_Walk drives pelvis..head naturally (keeping
                    # the head rock-steady and torso moving in lockstep) with spine_2 pitched ~37 deg forward.
                    # Pitch bore_R up relative to spine_2 so the Z-6 rides level & cleanly above both knees!
                    bore_R = bore_R * _rot(-34.0, 2.0, 0.0)
                else:
                    pitch_bias = (
                        -1.0 if action == "crouch_idle"
                        else (5.0 if action in ("aim", "aim_fire")
                        else (12.0 if action == "run"
                        else (6.0 if action == "walk" else 7.0)))
                    )
                    bore_R = bore_R * _rot(pitch_bias, 0.0, 0.0)
            wrist_R_calib = _rot(*WRIST_CALIB[holdtype])
            hand_R_rot = bore_R * wrist_R_calib

            if holdtype == "dual_pistol":
                if dual_pistol_move:
                    bore_L = r_sp2_delta * _rot(d_pitch + 1.5 * bob_z, 6.0 if not walk else 2.0, 0.0)
                else:
                    bore_L = w["LeftHandAttach"][1] * R_SPACE.inv()
                p, y, rl = WRIST_CALIB[holdtype]
                hand_L_rot = bore_L * _rot(p, -y, rl)
            elif holdtype in SUPPORT_ORIENT and not is_reload:
                sup_pyr = (10.0, -64.0, 174.0) if (z6_combat and action in ("run", "crouch_walk")) else SUPPORT_ORIENT[holdtype]
                hand_L_rot = bore_R * _rot(*sup_pyr)
            else:
                hand_L_rot = retarget_rot("LeftHand", "hand_L", 1.0)

            chest_shift = r_sp2_delta.apply(self.chest_offset)
            target_R = h_sp2_pos + chest_shift + self.arm_scale * (w["RightHand"][0] - w_sp2_pos)
            if dc15a_carry:
                # Keep a quarter of the lateral sway around the armored carry line (inches).
                sway = target_R[1] - h_sp2_pos[1] + 8.1
                target_R += V([1.4, -1.6 - 0.75 * sway, -1.25])
            if safe_move:
                carry = V([11.71, -3.35, -4.48] if carbine else [11.27, -3.59, -5.69])
                target_R = h_sp2_pos + r_sp2_delta.apply(carry + [.12 * travel, .13 * lateral, .22 * rise])
            if rifle_move:
                carry = V([11.28, -5.67, -3.4] if walk else [11.6, -4.28, -3.51])
                target_R = h_sp2_pos + r_sp2_delta.apply(carry + [0.11 * travel, 0.12 * lateral, 0.23 * rise])
            if dc15a_move:
                target_R = h_sp2_pos + r_sp2_delta.apply(
                    [8.85 + 0.25 * travel, -6.45 + 0.2 * lateral, -4.65 + 0.5 * rise]
                )
            if pistol_move:
                target_R = h_sp2_pos + r_sp2_delta.apply(
                    [15.8 + 0.45 * bob_x, -6.2 + 0.30 * bob_y, (1.0 if walk else 2.2) + 0.45 * bob_z]
                )
                # Natural relaxed free left arm counterbalance swing along left flank.
                target_L = h_sp2_pos + r_sp2_delta.apply(
                    [4.0 - 1.0 * bob_x, 9.6, -10.8 + 0.6 * bob_z]
                )
                hand_L_rot = r_sp2_delta * _rot(15.0, 0.0, 12.0) * self.h_rest_name["hand_L"][1]
            elif dual_pistol_move:
                z_base = 0.5 if walk else 1.8
                target_R = h_sp2_pos + r_sp2_delta.apply([14.8 + 0.65 * bob_x, -6.8, z_base + 0.55 * bob_z])
                target_L = h_sp2_pos + r_sp2_delta.apply([14.8 - 0.65 * bob_x, 6.8, z_base - 0.55 * bob_z])
            elif dc15a_carry or dc15a_move or rifle_move or safe_move:
                # Catalog sockets in bore space after legacy conversion and both contact offsets.
                grip_R = target_R + hand_R_rot.apply(V([3.65, 0.0, -1.47]))
                # Use the sniper foregrip as the pole reference for runtime support IK.
                span = [11.223, 0.0, 3.181] if holdtype == "rifle" else [10.45997, 0.0, 3.169996]
                grip_L = grip_R + bore_R.apply(V(span))
                target_L = grip_L - hand_L_rot.apply(V([3.65, 0.0, 1.85]))
            elif pistol_move:
                # Anchor DC-17 straight ahead (+X) in chest space instead of inheriting BF2's
                # bladed officer spine yaw (-35 deg right under Citizen's weapon_move mask).
                walk = action == "walk"
                wrist = self.arm_scale * w["Spine2"][1].inv().apply(w["RightHand"][0] - w_sp2_pos)
                bob_x = float(np.clip(wrist[2] * 0.12, -1.2, 1.2))
                bob_y = float(np.clip(wrist[0] * 0.08, -0.8, 0.8))
                bob_z = float(np.clip((wrist[1] - 4.0) * 0.15, -1.0, 1.0))
                p_pitch = (-2.0 if walk else -10.0) - 1.5 * bob_z
                p_yaw = (6.0 if walk else 4.0) + 1.2 * bob_y
                bore_R = r_sp2_delta * _rot(p_pitch, p_yaw, 0.0)
            elif dual_pistol_move:
                # Keep both ARC DC-17 pistols aiming straight forward (+X) at chest-ready height
                # instead of splayed outward or waving up beside the helmet.
                walk = action == "walk"
                wristR = self.arm_scale * w["Spine2"][1].inv().apply(w["RightHand"][0] - w_sp2_pos)
                wristL = self.arm_scale * w["Spine2"][1].inv().apply(w["LeftHand"][0] - w_sp2_pos)
                bob_x = float(np.clip((wristR[2] - wristL[2]) * 0.12, -1.2, 1.2))
                bob_z = float(np.clip((wristR[1] - wristL[1]) * 0.15, -1.0, 1.0))
                d_pitch = (-12.0 if walk else -20.0)
                bore_R = r_sp2_delta * _rot(d_pitch - 1.5 * bob_z, 4.0, 0.0)
            elif z6_cool:
                target_R = (
                    target_R
                    + V([
                        3.6 - 1.4 * z6_cool_eff + 0.5 * z6_sway,
                        1.8 + 1.2 * z6_cool_eff + 0.6 * z6_vent,
                        -3.8 + 3.2 * z6_cool_eff - 0.9 * z6_catch + 0.8 * z6_vent + 0.6 * z6_lift_brace,
                    ])
                    + r_sp2_delta.apply(V([3.2 - 1.0 * z6_cool_eff, 0.0, 0.0]))
                )
                grip_R = target_R + hand_R_rot.apply(V([3.65, -0.43, -1.54]))
                target_L = grip_R + bore_R.apply(V([11.464, 0.0, 7.209])) - hand_L_rot.apply(V([3.65, 0.0, 1.85]))
            elif z6_combat:
                # Lower and clear the heavy Z-6 in front of the torso so the left elbow hangs much
                # straighter (~32-42 deg bend) with a straight wrist (~15 deg) and zero chest/bicep clip.
                # During Run/Crouch-Walk the thighs drive high, so lift & hold hand_R higher and
                # forward cleanly above the raised knees & thighs.
                if action == "crouch_walk":
                    # Compensate for Citizen Crouch_Walk's +37 deg forward spine_2 pitch under weapon_move mask
                    # and hold the heavy Z-6 cleanly above & clear of the raised knees on every stride.
                    target_R = target_R + V([10.5, -1.6, 5.8]) + r_sp2_delta.apply(V([3.2, 0.0, 0.0]))
                elif action == "crouch_idle":
                    target_R = target_R + V([4.4, 1.4, -0.6]) + r_sp2_delta.apply(V([3.0, 0.0, 0.0]))
                elif action == "run":
                    target_R = target_R + V([4.6, -1.8, -1.6]) + r_sp2_delta.apply(V([2.0, 0.0, 0.0]))
                else:
                    sc = 0.72 if action == "walk" else (0.85 if action in ("aim", "aim_fire") else 1.0)
                    target_R = target_R + V([3.6 * sc, 1.8, -3.8 * sc]) + r_sp2_delta.apply(V([3.2 * sc, 0.0, 0.0]))
                if action == "idle":
                    # Clear the right thigh and absorb part of the Sentry stance's hip drop.
                    target_R += V([-1.85, -3.65, -.95] if walking_center else [.55, -2.65, 2.9])
                grip_R = target_R + hand_R_rot.apply(V([3.65, -0.43, -1.54]))
                target_L = grip_R + bore_R.apply(V([11.464, 0.0, 7.209])) - hand_L_rot.apply(V([3.65, 0.0, 1.85]))
            else:
                target_L = h_sp2_pos + chest_shift + self.arm_scale * (w["LeftHand"][0] - w_sp2_pos)

        if aim_offset_R is not None:
            target_R = target_R + aim_offset_R
        if aim_offset_L is not None:
            target_L = target_L + aim_offset_L

        for side, sign, w_clav, w_arm, w_fore, target, hand_rot in [
            ("R", -1, "RightShoulder", "RightArm", "RightForeArm", target_R, hand_R_rot),
            ("L", 1, "LeftShoulder", "LeftArm", "LeftForeArm", target_L, hand_L_rot),
        ]:
            def bone(base, side=side):
                return base + "_" + side

            clav = bone("clavicle")
            if safe_move:
                shrug = _rot(0.0, 7.9, -5.5) if carbine else _rot(0.0, 13.1, -5.9)
                if side == "L":
                    shrug = _rot(0.0, -25.0, -6.0)
                solve(clav, r_sp2_delta * shrug * self.h_rest_name[clav][1])
            elif rifle_move:
                # Rotate about the bind sockets, leaving space for the sniper stock.
                if side == "R":
                    shrug = _rot(0.0, 24.0, -14.0 if walk else -10.15)
                else:
                    shrug = _rot(0.0, -25.0, -22.0) if walk else _rot(0.0, -19.49, -20.7)
                solve(clav, r_sp2_delta * shrug * self.h_rest_name[clav][1])
            elif dc15a_move:
                # Slightly raise the trigger shoulder to clear the pad. Only rotate
                # the clavicles, keeping both bells attached to their bind sockets.
                shrug = _rot(0.0, -sign * 7.0, -8.0 if side == "R" else -5.0)
                solve(clav, r_sp2_delta * shrug * self.h_rest_name[clav][1])
            elif pistol_move or dual_pistol_move:
                solve(clav, r_sp2_delta * _rot(0.0, -sign * 5.0, -sign * 3.0) * self.h_rest_name[clav][1])
            elif z6_safe_carry:
                # Relaxed dropped shoulders for heavy cannon carry instead of rifle clavicle shrug.
                solve(clav, r_sp2_delta * _rot(0.0, -sign * 4.5, -sign * 4.0) * self.h_rest_name[clav][1])
            elif z6_combat:
                # Protract clavicles cleanly forward into the Clone chestplate shoulder sockets
                # (matching none_idle/heavy_rifle) so the shoulder bell sits flush with zero gap.
                clav_yaw = (-7.5 if action == "run" else (-6.5 - (1.2 * z6_cool_eff if z6_cool else 0.0))) if side == "L" else (4.5 + (1.2 * z6_lift_brace if z6_cool else 0.0))
                if z6_cool:
                    shrug = (3.5 * z6_cool_eff + 1.8 * z6_catch - 2.6 * z6_lift_brace + 1.0 * z6_vent) if side == "L" else (2.2 * z6_cool_eff + 1.5 * z6_catch - 2.4 * z6_lift_brace - 0.8 * z6_vent)
                    clav_roll = -sign * (4.0 + shrug)
                else:
                    clav_roll = -sign * 4.0
                solve(clav, r_sp2_delta * _rot(0.0, clav_yaw, clav_roll) * self.h_rest_name[clav][1])
            else:
                solve(clav, retarget_rot(w_clav, clav, 0.85))

            upper, lower = bone("arm_upper"), bone("arm_lower")
            shoulder = solve(upper)
            u = np.linalg.norm(self.human_bones[idx[lower]][2])
            v = np.linalg.norm(self.human_bones[idx[bone("hand")]][2])

            vec = target - shoulder
            raw_d = np.linalg.norm(vec)
            d = float(np.clip(raw_d, 6.2, u + v - 0.16))
            axis = _unit(vec)

            if safe_move:
                pole_dir = [4.75, -1.95, -9.19] if carbine else [3.47, -1.74, -9.8]
                if side == "L":
                    pole_dir = [0.2, 0.45, -1.0]
                w_elbow_vec = r_sp2_delta.apply(pole_dir)
            elif dc15a_move or rifle_move:
                pole_dir = [0.50, -0.60, -0.65] if side == "R" else [0.56, 0.25, -0.85]
                w_elbow_vec = r_sp2_delta.apply(pole_dir)
            elif pistol_move:
                pole_dir = [-0.45, -0.55, -0.80] if side == "R" else [-0.85, 0.45, -0.50]
                w_elbow_vec = r_sp2_delta.apply(pole_dir)
            elif dual_pistol_move:
                w_elbow_vec = r_sp2_delta.apply([-0.45, sign * 0.55, -0.82])
            elif z6_safe_carry:
                # Right elbow hangs naturally back-down along right flank; left elbow hangs naturally
                # down-outward clear of the chest/ribcage.
                w_elbow_vec = V([-0.92, -0.22, -0.20]) if side == "R" else V([-0.65, 0.65, -0.35])
            elif z6_combat and side == "L":
                # Keep the left bicep & elbow clear of the pectoral edge without over-twisting
                # arm_upper_L (which rolls the Clone shoulder bell backward off the front socket).
                if z6_cool:
                    w_elbow_vec = r_sp2_delta.apply(V([-0.62 + 0.10 * z6_vent, 0.76 + 0.14 * z6_catch + 0.12 * z6_lift_brace, -0.46 - 0.12 * z6_catch]))
                else:
                    w_elbow_vec = r_sp2_delta.apply(V([-0.62, 0.72, -0.55]) if action == "run" else V([-0.62, 0.76, -0.46]))
            elif z6_combat and (action in ("run", "crouch_walk", "crouch_idle") or z6_cool) and side == "R":
                # Keep the right forearm & wrist cleanly outside the right belt pouches during Run/Reload.
                if z6_cool:
                    w_elbow_vec = r_sp2_delta.apply(V([-0.80, -0.65 - 0.18 * z6_catch - 0.16 * z6_lift_brace, -0.35 + 0.14 * z6_vent]))
                else:
                    w_elbow_vec = r_sp2_delta.apply(V([-0.80, -0.65, -0.35]))
            else:
                w_elbow_vec = w[w_fore][0] - w[w_arm][0]
            pole_proj = w_elbow_vec - axis * np.dot(w_elbow_vec, axis)
            if np.linalg.norm(pole_proj) < 0.5:
                pole_proj = V([-0.35, sign * 0.85, -1.2])
                pole_proj = pole_proj - axis * np.dot(pole_proj, axis)
            pole = _unit(pole_proj)
            if rifle_move:
                right, left = (-8.1, 10.1) if walk else (-7.95, 17.75)
                swing = right if side == "R" else left
                pole = R.from_rotvec(axis * swing, degrees=True).apply(pole)
            if dc15a_carry and side == "R":
                pole = R.from_rotvec(axis * elbow_swing).apply(pole)

            along = (u * u - v * v + d * d) / (2.0 * d)
            perp = np.sqrt(max(1e-6, u * u - along * along))
            elbow = shoulder + axis * along + pole * perp

            arm_rot = _frame(elbow - shoulder, axis)
            fore_rot = _frame(shoulder + axis * d - elbow, shoulder - elbow)
            if safe_move and side == "R":
                fore_rot = fore_rot * _rot(roll=30.0)
            if rifle_move and side == "R":
                # Pronate the sleeve around the forearm, independent of the trigger grip.
                fore_rot = fore_rot * _rot(roll=77.57 if walk else 63.85)
            solve(upper, arm_rot)
            solve(lower, fore_rot)

            if side == "L" and (holdtype == "pistol" or is_reload):
                fwd = hand_rot.as_matrix()[:, 0]
                line = fore_rot.as_matrix()[:, 0]
                bend = np.arccos(np.clip(np.dot(fwd, line), -1.0, 1.0))
                if bend > np.deg2rad(42.0):
                    hand_rot = R.from_rotvec(_unit(np.cross(fwd, line)) * (bend - np.deg2rad(42.0))) * hand_rot

            solve(bone("hand"), hand_rot)

            for segment, relative, factors in [
                (upper, world[idx[clav]][1].inv() * arm_rot, (-0.36, -0.16)),
                (lower, fore_rot.inv() * hand_rot, (0.0, 0.54)),
            ]:
                x, _, _, qw = relative.as_quat()
                twist = (np.rad2deg(2.0 * np.arctan2(x, qw)) + 180.0) % 360.0 - 180.0
                for j, amount in enumerate(factors):
                    solve(segment + "_twist" + str(j), local=_rot(0.0, 0.0, twist * amount))

            grasp = (side == "R") or (holdtype == "dual_pistol")
            relaxed = 0.0
            if side == "L" and holdtype == "pistol":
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
                if digit == "index" and grasp and holdtype != "heavy_hip":
                    bends = (-9, 14, 17)
                    spread = -3
                elif holdtype == "heavy_hip" and grasp and digit == "index":
                    bends = (49, 53, 32)
                elif holdtype == "heavy_hip" and not grasp and digit == "index":
                    bends = (64, 71, 38)
                elif not grasp and holdtype in ("rifle", "heavy_rifle"):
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
        if safe_move:
            walk = action == "safe_walk"
            # Local degrees measured against the weapon_move blend. The base
            # arm swing differs between the two weapon classes and the two gaits.
            if carbine:
                lower = (14.05, -15.04, 3.05) if walk else (12.77, -18.04, -0.67)
            else:
                lower = (11.49, -1.47, 14.65) if walk else (8.58, -13.45, 3.79)
            for joint, correction in (
                ("clavicle_R", (0.8, 0.0, 2.8)),
                ("arm_upper_R", (-2.0, -0.5, 0.0)),
                ("arm_lower_R", lower),
            ):
                out[joint] = (R.from_quat(out[joint]) * R.from_rotvec(correction, degrees=True)).as_quat()
        if rifle_move:
            # Compensate for Citizen's rifle pose under weapon_move (local degrees).
            for joint, correction in (
                ("clavicle_L", (-0.07, -1.37, 0.47) if walk else (-2.53, -5.41, 0.67)),
                ("clavicle_R", (1.58, -0.75, 4.03) if walk else (-0.28, -1.71, 6.93)),
                ("arm_upper_R", (-2.33, -1.49, -0.36) if walk else (-1.16, -0.08, -0.98)),
                ("arm_lower_R", (23.97, -10.57, 14.42) if walk else (17.67, -16.1, 10.95)),
                ("arm_upper_L", (1.22, 3.72, -0.76) if walk else (1.38, 6.62, 0.67)),
            ):
                out[joint] = (R.from_quat(out[joint]) * R.from_rotvec(correction, degrees=True)).as_quat()
        if dc15a_move:
            # weapon_move retains part of Citizen's arm swing (24% at the right
            # elbow). Local rotation vectors in degrees counter the blended swing
            # and keep the pad outside the bicep throughout the running stride.
            walk = action == "walk"
            for joint, correction in (
                ("clavicle_R", (0, 0, 0) if walk else (2.81, 5.49, 2.93)),
                ("arm_upper_R", (-3.0, -1.8, 0.9) if walk else (4.92, 3.41, 1.22)),
                ("arm_lower_R", (2.5, -4.2, 19.0) if walk else (-11.12, -20.75, 7.04)),
                ("hand_R", (0, 0, 0) if walk else (-0.97, 3.27, 1.43)),
                ("arm_upper_L", (3.4, 1.5, 3.3) if walk else (2.67, 5.92, 2.41)),
                ("arm_lower_L", (-2.6, 2.3, 5.1) if walk else (-0.2, 4.1, -1.4)),
            ):
                out[joint] = (R.from_quat(out[joint]) * R.from_rotvec(correction, degrees=True)).as_quat()
        return out

    def _stance(self, holdtype, action):
        if action == "safe":
            spec = CLIP_SPECS[holdtype, "safe"]
            clip_rel = spec.get("stance_clip", spec["base"])
        else:
            spec = CLIP_SPECS[holdtype, "aim" if action in ("aim", "aim_fire") else "idle"]
            clip_rel = spec["base"]
        w = self._walrus_fk(self._load_clip(clip_rel))
        midpoint = (w["LeftFoot"][0] + w["RightFoot"][0]) * .5
        hip = w["Hips"][0] - midpoint
        hip[2] = self.h_rest_name["pelvis"][0][2] + w["Hips"][0][2] - self.w_rest["Hips"][0][2]
        delta = w["Hips"][1] * self.w_rest["Hips"][1].inv()
        return w, midpoint, hip, delta * self.h_rest_name["pelvis"][1]

    def _plant(self, frames, stance, sway):
        """Lock the boots in model space. Solve after loop closure so blending cannot slide them."""
        w, midpoint, hip, pelvis = stance
        rest = self.h_rest_name
        # Use the source breathing translation, removing the drift of the sampled slice.
        t = np.linspace(0, 1, len(frames))[:, None]
        sway = sway - sway[0] - t * t * (3 - 2 * t) * (sway[-1] - sway[0])
        sway *= .35
        for f, shift in zip(frames, sway):
            f["hip_position"] = hip + shift
            f["pelvis"] = pelvis.as_quat()

        for src in ("Left", "Right"):
            side = "_" + src[0]
            upper, lower, ankle, ball = [n + side for n in ("leg_upper", "leg_lower", "ankle", "ball")]
            a, k, foot, toe = [w[src + n][0] for n in ("UpLeg", "Leg", "Foot", "ToeBase")]
            target = foot - midpoint
            # Measured from the 501st/Wolffe boot mesh. Level the heel and toe together.
            target[2] = 3.543
            yaw = np.degrees(np.arctan2(*(toe - foot)[1::-1]))
            bind_yaw = rest[ball][1].as_euler("xyz", degrees=True)[2]
            boot = _rot(-.479, yaw) * _rot(yaw=-bind_yaw) * rest[ankle][1]
            # The graph blends these root-relative targets linearly between stances.
            # This keeps the soles on the plane while the bent leg rotations interpolate.
            ik = "foot" + side + "_IK_target"
            root_pos, root_rot = rest["root_IK"]
            ik_position = root_rot.inv().apply(target - root_pos)
            ik_rotation = (root_rot.inv() * boot).as_quat()
            joint = hip + pelvis.apply(self.human_bones[self.h_idx[upper]][2])
            # Different femur/tibia proportions. Fit once per stance, never stretch per frame.
            offsets = V([self.human_bones[self.h_idx[n]][2] for n in (lower, ankle)])
            u, v = np.linalg.norm(offsets, axis=1)
            cosine = np.dot(_unit(k - a), _unit(foot - k))
            fit = np.linalg.norm(target - joint) / np.sqrt(u*u + v*v + 2*u*v*cosine)
            if abs(fit - 1) > .02:
                raise ValueError(f"Unexpected {src} leg fit {fit}")
            u, v = u * fit, v * fit
            source_axis = _unit(foot - a)
            pole = k - a - source_axis * np.dot(k - a, source_axis)
            for f, shift in zip(frames, sway):
                origin = joint + shift
                d = np.linalg.norm(target - origin)
                axis = (target - origin) / d
                along = (u*u - v*v + d*d) / (2*d)
                if along >= u:
                    raise ValueError(f"Straight knee in {src} stance")
                forward = _unit(pole - axis * np.dot(pole, axis))
                knee = origin + axis * along + forward * np.sqrt(u*u - along*along)
                thigh = _frame(knee - origin, forward)
                shin = _frame(target - knee, forward)
                f[lower + "_position"], f[ankle + "_position"] = offsets * fit
                f[upper] = (pelvis.inv() * thigh).as_quat()
                f[lower] = (thigh.inv() * shin).as_quat()
                f[ankle] = (shin.inv() * boot).as_quat()
                f[ball] = V(self.human_bones[self.h_idx[ball]][3])
                f[ik] = ik_rotation
                f[ik + "_position"] = ik_position
                # Distribute axial twist relative to the bind pose, leaving the knee hinge intact.
                for segment, child, amounts in [(upper, upper, (-.5, -.25)), (lower, ankle, (0, .5))]:
                    bind = R.from_quat(self.human_bones[self.h_idx[child]][3])
                    r = R.from_quat(f[child])
                    rel = bind.inv() * r if segment == upper else r * bind.inv()
                    x, _, _, qw = rel.as_quat()
                    twist = (np.degrees(2 * np.arctan2(x, qw)) + 180) % 360 - 180
                    for j, amount in enumerate(amounts):
                        name = segment + "_twist" + str(j)
                        local = R.from_quat(self.human_bones[self.h_idx[name]][3])
                        f[name] = (_rot(roll=twist * amount) * local).as_quat()

    def braced_clip(self, heavy, action):
        """Model-space upper body (or full-body BF2 sprint for dc15s_sprint)."""
        kind = "heavy_hip" if heavy else "rifle"
        aimed = action == "aim"
        sprinting = action in ("sprint", "sprint_upper") and not heavy
        sprint_full_body = action == "sprint" and not heavy
        crouching = action in ("crouch", "crouch_ads")
        pose = "aim" if aimed else "idle"
        spec = CLIP_SPECS[kind, pose]
        adds = [(self._load_clip(spec["add"]), 1, 1)] if aimed and not heavy else []
        source = self._walrus_fk(self._load_clip(spec["base"]), 0, adds)
        neutral = self._pose_from_walrus(source, kind, action=pose)

        # For DC-15S Sprint, retarget the real full-body Battlefront II C_HM_Rifle_Sprint_Fwd_01
        # (exact source of wardrobe's bf2_sprint_fwd) across 1 full L+R stride (source frames 0..9
        # resampled smoothly to 21 frames = 0.70s at 30fps, matching 13.07 FPS bf2_sprint_fwd!),
        # keeping BF2's athletic sprinting legs, hip bounce & forward drive while hugging the
        # DC-15S tight against the chestplate with zero clipping.
        sprint_raw_w = None
        sprint_sp_delta = None
        sprint_leg_scale = 1.0
        sprint_floor_shift = 0.0
        if sprinting:
            sp_clip = self._load_clip("01_dc15a_dc15s_rifle/C_HM_Rifle_Sprint_Fwd_01.json")
            # Sample 1 full L+R sprint stride (0..9) and close frame 9 == frame 0 cleanly.
            sprint_raw_w = [self._walrus_fk(sp_clip, k) for k in range(10)]
            sprint_raw_w[-1] = sprint_raw_w[0]
            raw_sp = V([
                (wk["Spine2"][1] * self.w_rest["Spine2"][1].inv()).as_euler("xyz", degrees=True)
                for wk in sprint_raw_w
            ])
            raw_sp[-1] = raw_sp[0]
            sprint_sp_delta = raw_sp
            h_ul = np.linalg.norm(self.human_bones[self.h_idx["leg_lower_L"]][2])
            h_ll = np.linalg.norm(self.human_bones[self.h_idx["ankle_L"]][2])
            w_ul = np.linalg.norm(self.w_rest["LeftLeg"][0] - self.w_rest["LeftUpLeg"][0])
            w_ll = np.linalg.norm(self.w_rest["LeftFoot"][0] - self.w_rest["LeftLeg"][0])
            sprint_leg_scale = (h_ul + h_ll) / (w_ul + w_ll)
            # Calibrate minimum stance ankle Z to exact boot-sole height (3.543") so boots kiss the floor.
            min_fz = 999.0
            for wk in sprint_raw_w[:-1]:
                hz = self.h_rest_name["pelvis"][0][2] + (wk["Hips"][0][2] - self.w_rest["Hips"][0][2]) * sprint_leg_scale
                for sn in ("Left", "Right"):
                    min_fz = min(min_fz, hz + (wk[sn + "Foot"][0][2] - wk["Hips"][0][2]) * sprint_leg_scale)
            sprint_floor_shift = 3.543 - min_fz

        count = 32 if crouching else {
            "ready": 90,
            "aim": 90,
            "walk": 26 if heavy else 44,
            "run": 19,
            "run_left": 19,
            "run_right": 19,
            "sprint": 21,
            "sprint_upper": 21,
            "kick": 15 if heavy else 3,
        }[action]
        frames = []
        for i in range(count + 1):
            phase = 2 * np.pi * i / count
            stride = .7 if crouching else {"walk": 1, "run": 1.65, "run_left": 1.65, "run_right": 1.65, "sprint": 1.85, "sprint_upper": 1.85}.get(action, 0)
            breath = np.sin(phase) * (.35 if aimed else 1) if action in ("ready", "aim") else 0
            sway = stride * np.sin(phase)
            sway_lag = stride * np.sin(phase - .32)
            lift = stride * np.sin(2 * phase - .45)
            lift_lag = stride * np.sin(2 * phase - .75)
            # A DC-15S impulse is weighted at runtime for each round. The rotary
            # loop cycles five times per half second and never restarts between shots.
            kick = 0
            if action == "kick":
                kick = .5 - .5 * np.cos(5 * phase) if heavy else float(i > 0)
            out = neutral.copy()
            world = {}

            def joint(name, rotation=None):
                index = self.h_idx[name]
                _, parent, offset, bind = self.human_bones[index]
                p, r = world.get(parent, self.h_rest[parent] if parent >= 0 else (np.zeros(3), R.identity()))
                if rotation is None:
                    rotation = r * R.from_quat(out.get(name, bind))
                else:
                    out[name] = (r.inv() * rotation).as_quat()
                world[index] = p + r.apply(offset), rotation
                return world[index]

            if sprinting:
                # Resample BF2 C_HM_Rifle_Sprint_Fwd_01 (1 full L+R stride = 9 source frames)
                # smoothly over 21 frames at 30fps (0.70s = exact bf2_sprint_fwd cadence).
                u = (i / float(count)) * 9.0
                k0 = int(np.floor(u)) % 9
                k1 = (k0 + 1) % 9
                frac = u - np.floor(u)
                w0, w1 = sprint_raw_w[k0], sprint_raw_w[k1]

                def interp_w(bname):
                    p0, r0 = w0[bname]
                    p1, r1 = w1[bname]
                    return p0 * (1.0 - frac) + p1 * frac, _slerp_two(r0, r1, frac)

                w_hip_p, w_hip_r = interp_w("Hips")
                hip_delta_r = w_hip_r * self.w_rest["Hips"][1].inv()

                if sprint_full_body:
                    # Retarget full-body BF2 sprint pelvis + both athletic sprinting legs onto human.skel!
                    pelvis_rot = hip_delta_r * self.h_rest_name["pelvis"][1]
                    hip_pos = V([
                        self.h_rest_name["pelvis"][0][0] + (w_hip_p[0] - self.w_rest["Hips"][0][0]) * sprint_leg_scale,
                        self.h_rest_name["pelvis"][0][1] + (w_hip_p[1] - self.w_rest["Hips"][0][1]) * sprint_leg_scale,
                        self.h_rest_name["pelvis"][0][2] + (w_hip_p[2] - self.w_rest["Hips"][0][2]) * sprint_leg_scale + sprint_floor_shift,
                    ])
                    out["hip_position"] = hip_pos
                    out["pelvis"] = pelvis_rot.as_quat()
                    world[self.h_idx["pelvis"]] = (hip_pos, pelvis_rot)

                    for src, side in (("Left", "_L"), ("Right", "_R")):
                        upper, lower, ankle, ball = [n + side for n in ("leg_upper", "leg_lower", "ankle", "ball")]
                        wa_p, _ = interp_w(src + "UpLeg")
                        wk_p, _ = interp_w(src + "Leg")
                        wf_p, wf_r = interp_w(src + "Foot")
                        wt_p, wt_r = interp_w(src + "ToeBase")

                        origin = hip_pos + pelvis_rot.apply(self.human_bones[self.h_idx[upper]][2])
                        target = hip_pos + (wf_p - w_hip_p) * sprint_leg_scale
                        target[2] = max(3.543, target[2])
                        u_len = np.linalg.norm(self.human_bones[self.h_idx[lower]][2])
                        v_len = np.linalg.norm(self.human_bones[self.h_idx[ankle]][2])
                        vec = target - origin
                        d = float(np.clip(np.linalg.norm(vec), 5.0, u_len + v_len - 0.12))
                        axis = _unit(vec)
                        src_axis = _unit(wf_p - wa_p)
                        pole_raw = (wk_p - wa_p) - src_axis * np.dot(wk_p - wa_p, src_axis)
                        if np.linalg.norm(pole_raw) < 0.25:
                            pole_raw = V([1.0, 0.15 if src == "Left" else -0.15, 0.0])
                        forward = _unit(pole_raw - axis * np.dot(pole_raw, axis))
                        along = (u_len * u_len - v_len * v_len + d * d) / (2.0 * d)
                        knee = origin + axis * along + forward * np.sqrt(max(1e-6, u_len * u_len - along * along))
                        thigh = _frame(knee - origin, forward)
                        shin = _frame(origin + axis * d - knee, forward)
                        boot_delta = wf_r * self.w_rest[src + "Foot"][1].inv()
                        boot = boot_delta * self.h_rest_name[ankle][1]
                        toe_delta = wt_r * self.w_rest[src + "ToeBase"][1].inv()
                        toe_world = toe_delta * self.h_rest_name[ball][1]
                        out[upper] = (pelvis_rot.inv() * thigh).as_quat()
                        out[lower] = (thigh.inv() * shin).as_quat()
                        out[ankle] = (shin.inv() * boot).as_quat()
                        out[ball] = (boot.inv() * toe_world).as_quat()
                        for segment, child, amounts in [(upper, upper, (-.5, -.25)), (lower, ankle, (0, .5))]:
                            bind = R.from_quat(self.human_bones[self.h_idx[child]][3])
                            r_c = R.from_quat(out[child])
                            rel = bind.inv() * r_c if segment == upper else r_c * bind.inv()
                            x, _, _, qw = rel.as_quat()
                            twist = (np.degrees(2 * np.arctan2(x, qw)) + 180) % 360 - 180
                            for j, amount in enumerate(amounts):
                                tname = segment + "_twist" + str(j)
                                local = R.from_quat(self.human_bones[self.h_idx[tname]][3])
                                out[tname] = (_rot(roll=twist * amount) * local).as_quat()

                    # Retarget the REAL BF2 C_HM_Rifle_Sprint_Fwd_01 spine lean (~35-44 deg forward!)
                    # directly from Walrus Spine/Spine1/Spine2/Neck/Head so the torso bends naturally
                    # with the sprinting legs 1:1 with wardrobe's bf2_sprint_fwd!
                    for wn, hn in (("Spine", "spine_0"), ("Spine1", "spine_1"), ("Spine2", "spine_2"), ("Neck", "neck_0"), ("Head", "head")):
                        _, wr = interp_w(wn)
                        r_delta = wr * self.w_rest[wn][1].inv()
                        joint(hn, r_delta * self.h_rest_name[hn][1])
                else:
                    # Upper-body Overlay for diagonal running (Shift+A+W / Shift+D+W):
                    # Match dc15s_sprint's exact ~40 deg forward athletic lean & chest height
                    # so switching Shift+W <-> Shift+A+W <-> Shift+D+W NEVER pops the torso or
                    # rifle upward!
                    joint("pelvis", self.h_rest_name["pelvis"][1])
                    for wn, hn, p_frac in (("Spine", "spine_0", 0.30), ("Spine1", "spine_1", 0.65), ("Spine2", "spine_2", 1.00)):
                        _, wr = interp_w(wn)
                        r_rel = hip_delta_r.inv() * (wr * self.w_rest[wn][1].inv())
                        joint(hn, _rot(28.0 * p_frac, 0.0, 0.0) * r_rel * self.h_rest_name[hn][1])
                    # Lift neck & head so visor stays focused straight ahead downrange!
                    joint("neck_0", _rot(22.0, 0.0, 0.0) * self.h_rest_name["neck_0"][1])
                    joint("head", _rot(10.0, 0.0, 0.0) * self.h_rest_name["head"][1])

                chest, sp2_rot = world[self.h_idx["spine_2"]]
                r_sp2 = sp2_rot * self.h_rest_name["spine_2"][1].inv()

                # Hug the DC-15S tight & diagonally right across the forward-leaning chestplate!
                # Expressed directly in spine_2 frame so the rifle hugs flush against the chest
                # throughout the entire 40-degree athletic sprint lean (zero chest/arm clipping!).
                wep_pitch = 4.0 + 1.0 * lift_lag
                wep_yaw = 52.0 + 1.4 * sway_lag
                wep_roll = 16.0 + 1.2 * sway
                bore = r_sp2 * _rot(wep_pitch, wep_yaw, wep_roll)
                right = bore * _rot(*WRIST_CALIB[kind])
                left = bore * _rot(*SUPPORT_ORIENT[kind])
                carry_loc = V([
                    8.35 + 0.20 * sway,
                    -5.75 + 0.35 * sway_lag,
                    -0.35 + 0.38 * lift_lag,
                ])
                trigger = chest + r_sp2.apply(carry_loc)
                contact, span = [3.65, 0, -1.47], [10.011, 0, 4.322]
                palm = trigger + right.apply(contact) + bore.apply(span)
                for side, sign, hand, target in (("R", -1, right, trigger), ("L", 1, left, palm - left.apply([3.65, 0, 1.85]))):
                    clav_name = "clavicle_" + side
                    clav_rot = r_sp2 * _rot(
                        0.0,
                        (-10.0 if side == "L" else 12.0) - sign * 1.5 * sway,
                        (-6.0 if side == "L" else -6.0) + sign * 0.8 * lift,
                    ) * self.h_rest_name[clav_name][1]
                    joint(clav_name, clav_rot)
                    upper, lower = "arm_upper_" + side, "arm_lower_" + side
                    shoulder, _ = joint(upper)
                    u, v = [np.linalg.norm(self.human_bones[self.h_idx[n]][2]) for n in (lower, "hand_" + side)]
                    axis = _unit(target - shoulder)
                    d = float(np.clip(np.linalg.norm(target - shoulder), 6.2, u + v - 0.14))
                    forward = hand.apply([1, 0, 0])
                    wrist_pole = axis * np.dot(forward, axis) - forward
                    tuck_bias = r_sp2.apply(V([-0.25, -0.35, -0.90]) if side == "R" else V([0.10, 0.30, -0.92]))
                    tuck_bias = tuck_bias - axis * np.dot(tuck_bias, axis)
                    pole = _unit(_unit(wrist_pole) * 0.85 + _unit(tuck_bias) * 0.15)
                    along = (u * u - v * v + d * d) / (2 * d)
                    elbow = shoulder + axis * along + pole * np.sqrt(max(1e-6, u * u - along * along))
                    arm = _frame(elbow - shoulder, axis)
                    fore = _frame(shoulder + axis * d - elbow, shoulder - elbow)
                    joint(upper, arm)
                    joint(lower, fore)
                    joint("hand_" + side, hand)
                    for segment, relative, factors in ((upper, clav_rot.inv() * arm, (-.36, -.16)),
                                                       (lower, fore.inv() * hand, (0, .54))):
                        x, _, _, w = relative.as_quat()
                        twist = (np.degrees(2 * np.arctan2(x, w)) + 180) % 360 - 180
                        for j, factor in enumerate(factors):
                            out[segment + "_twist" + str(j)] = _rot(roll=twist * factor).as_quat()
                frames.append(out)
                continue

            dc15s_run_fire = (not heavy) and action in ("run", "run_left", "run_right")
            if dc15s_run_fire:
                # Biomechanical 3-way Blend1D run-fire poses (dc15s_run_left / dc15s_run / dc15s_run_right):
                # Strict seated-pauldron clavicles (identical to none_idle & z6_combat: L yaw=-4.5
                # roll=-3.0, R yaw=+4.5 roll=+3.0) so Clone shoulder bells NEVER detach or gap!
                # Natural tactical bladed chest (-28 deg, matching dc15s_walk) + chest-local trigger
                # pocket keeps BOTH wrists < 25 deg and BOTH elbows clear of the torso across the full
                # -14..+16 deg arm/head pivot range!
                run_cfg = {
                    # action: (arm_yaw, chest_local_trigger_offset)
                    "run_left":  (-14.0, [ 6.2, -9.2, 1.0]),  # Shift+A+W -> arms & head pivot -14R
                    "run":       (  0.0, [ 8.6, -8.4, 1.2]),  # Shift+W   -> straight ahead
                    "run_right": (+16.0, [11.0, -7.2, 1.2]),  # Shift+D+W -> arms & head pivot +16L
                }[action]
                arm_yaw, chest_loc = run_cfg

                joint("pelvis", self.h_rest_name["pelvis"][1])
                for name, frac in (("spine_0", 0.25), ("spine_1", 0.60), ("spine_2", 1.00)):
                    joint(
                        name,
                        _rot((6.5 + 0.8 * lift) * frac, (-28.0 - 1.0 * sway) * frac, 0.6 * sway_lag * frac)
                        * self.h_rest_name[name][1],
                    )
                chest, sp2_rot = world[self.h_idx["spine_2"]]
                r_sp2 = sp2_rot * self.h_rest_name["spine_2"][1].inv()
                # Turn neck & head directly toward arm_yaw so the Clone looks straight downrange!
                joint("neck_0", _rot(5.0 + 0.20 * lift, -10.0 + arm_yaw * 0.45, 0.0) * self.h_rest_name["neck_0"][1])
                joint("head", _rot(2.5 + 0.35 * lift, arm_yaw * 0.98, 0.0) * self.h_rest_name["head"][1])

                bore = _rot(3.0 + 0.45 * lift_lag, arm_yaw + 0.35 * sway_lag, -2.0 + 0.50 * sway_lag)
                right = bore * _rot(*WRIST_CALIB[kind])
                left = bore * _rot(*SUPPORT_ORIENT[kind])
                trigger = chest + r_sp2.apply(chest_loc) + V([0.10 * sway, 0.12 * sway_lag, 0.16 * lift_lag])
                contact, span = [3.65, 0, -1.47], [10.011, 0, 4.322]
                palm = trigger + right.apply(contact) + bore.apply(span)
                for side, sign, hand, target in (
                    ("R", -1, right, trigger),
                    ("L", 1, left, palm - left.apply([3.65, 0, 1.85])),
                ):
                    clav_name = "clavicle_" + side
                    # STRICT seated-pauldron clavicle (exact none_idle/z6_combat sign: zero gap!)
                    clav_rot = r_sp2 * _rot(0.0, -sign * 4.5, -sign * 3.0) * self.h_rest_name[clav_name][1]
                    joint(clav_name, clav_rot)
                    upper, lower = "arm_upper_" + side, "arm_lower_" + side
                    shoulder, _ = joint(upper)
                    u, v = [np.linalg.norm(self.human_bones[self.h_idx[n]][2]) for n in (lower, "hand_" + side)]
                    axis = _unit(target - shoulder)
                    d = float(np.clip(np.linalg.norm(target - shoulder), 6.2, u + v - 0.14))
                    forward = hand.apply([1, 0, 0])
                    pole = _unit(axis * np.dot(forward, axis) - forward)
                    if side == "R":
                        # Subtle tactical downward tuck so right elbow stays naturally below shoulder
                        pole = _unit(pole + V([0.0, 0.0, -0.45]))
                        pole = _unit(pole - axis * np.dot(pole, axis))
                    along = (u * u - v * v + d * d) / (2 * d)
                    elbow = shoulder + axis * along + pole * np.sqrt(max(1e-6, u * u - along * along))
                    arm = _frame(elbow - shoulder, axis)
                    fore = _frame(shoulder + axis * d - elbow, shoulder - elbow)
                    joint(upper, arm)
                    joint(lower, fore)
                    joint("hand_" + side, hand)
                    for segment, relative, factors in ((upper, clav_rot.inv() * arm, (-.36, -.16)),
                                                       (lower, fore.inv() * hand, (0, .54))):
                        x, _, _, w = relative.as_quat()
                        twist = (np.degrees(2 * np.arctan2(x, w)) + 180) % 360 - 180
                        for j, factor in enumerate(factors):
                            out[segment + "_twist" + str(j)] = _rot(roll=twist * factor).as_quat()
                frames.append(out)
                continue

            dc15s_walk = (not heavy) and action == "walk"
            for name, w_f in (("spine_0", 0.25), ("spine_1", 0.35), ("spine_2", 0.40)):
                chest, r = joint(name)
                if dc15s_walk:
                    # Calm, grounded 44-frame tactical walk matched to WalkSpeed = 60 in/s:
                    # subtle counter-rotation (+-2.4 deg), gentle weight shift (+-1.2 deg),
                    # and smooth step absorption (+-0.9 deg) without any arm shake.
                    joint(
                        name,
                        _rot((1.6 + 0.9 * lift) * w_f, -2.4 * sway * w_f, 1.2 * sway_lag * w_f) * r,
                    )
                else:
                    lean = .16 * breath + .21 * lift + (.9 if action == "run" else 0)
                    if heavy:
                        # Hinge at the waist, retaining the calibrated shoulder frame.
                        lean += {"spine_0": 8, "spine_1": 0, "spine_2": -8}[name]
                    joint(name, _rot(lean, -.65 * sway, .23 * sway) * r)
            # Keep the visor looking downrange instead of inheriting the
            # gunner's sideways glance or the full cant of the shoulder pocket.
            if dc15s_walk:
                joint("neck_0", _rot(7.8 + 0.25 * lift, -18.0 + 0.9 * sway, -2.0 - 0.45 * sway_lag) * self.h_rest_name["neck_0"][1])
                joint("head", _rot(4.0 + 0.45 * lift, 0.5 * sway, 5.0 - 0.45 * sway_lag) * self.h_rest_name["head"][1])
            else:
                joint("neck_0", _rot(8, -18, 2 if heavy else -2) * self.h_rest_name["neck_0"][1])
                joint("head", _rot((6 if aimed else 4) + .23 * lift + .15 * breath, -.3 * sway,
                                   (1 if heavy else 5) + .3 * sway) * self.h_rest_name["head"][1])

            # Trigger and carry handle contacts measured in bore space (inches).
            # Keep the barrel above the advancing thigh, including a crouched stride.
            if heavy:
                wrist = V([3.65, -12.1, -9.1 if not aimed else -9.3])
                if crouching:
                    # Pass the drum outside the leading thigh, leaving room
                    # for the shoulder to drop during the support phase.
                    wrist = V([5.85, -14.75, -.6])
                contact, span = [3.65, -.43, -1.54], [11.464, 0, 7.209]
                support = _rot(10, -64, 174) if action in ("crouch", "run") else _rot(*SUPPORT_ORIENT[kind])
                pitch, roll, travel = -.18 * kick, -20 if crouching else -22, .09
            else:
                wrist = V([9.65, -10.8, 2.4] if aimed else [9.4, -10.4, 1.5])
                if action == "run":
                    wrist += [-.65, -.1, -1.1]
                contact, span = [3.65, 0, -1.47], [10.011, 0, 4.322]
                support = _rot(*SUPPORT_ORIENT[kind])
                pitch, roll, travel = (4 if action == "run" else 0) - 1.35 * kick, -2, .52
            if dc15s_walk:
                # Trained tactical rifle platform: steady arms with subtle heavy inertial float
                # following the torso stride (zero frantic bounce or hand shaking).
                bore = _rot(pitch + 0.55 * lift_lag, 0.65 * sway_lag, roll + 0.70 * sway_lag)
                trigger = chest + wrist + [0.10 * sway, 0.14 * sway_lag, 0.18 * lift_lag]
            else:
                bore = _rot(pitch + .38 * lift + .28 * breath, .55 * sway + .22 * breath, roll + .8 * sway)
                trigger = chest + wrist + [-travel * kick + .09 * lift, .23 * sway, .19 * lift + .11 * breath]
            right = bore * _rot(*WRIST_CALIB[kind])
            left = bore * support
            palm = trigger + right.apply(contact) + bore.apply(span)
            for side, sign, hand, target in (("R", -1, right, trigger), ("L", 1, left, palm - left.apply([3.65, 0, 1.85]))):
                _, clav = joint("clavicle_" + side)
                if dc15s_walk:
                    clav = _rot(0.0, -sign * 0.6 * sway, sign * 0.45 * lift) * clav
                    joint("clavicle_" + side, clav)
                upper, lower = "arm_upper_" + side, "arm_lower_" + side
                shoulder, _ = joint(upper)
                u, v = [np.linalg.norm(self.human_bones[self.h_idx[n]][2]) for n in (lower, "hand_" + side)]
                axis = _unit(target - shoulder)
                d = np.linalg.norm(target - shoulder)
                if d > u + v - .05:
                    raise ValueError(f"{kind} {action} {i} {side} beyond reach: {d}")
                # Choose the elbow plane closest to a straight wrist, without
                # translating the shoulder or scaling either segment.
                forward = hand.apply([1, 0, 0])
                if heavy and side == "L" and action == "crouch":
                    # The rig returns to its standing handle orientation as
                    # the knees extend. Leave elbow room for both grips.
                    forward = (bore * _rot(25, -47, 174)).apply([1, 0, 0])
                pole = _unit(axis * np.dot(forward, axis) - forward)
                if heavy and crouching:
                    bias = V([-0.25, sign * 0.35, -0.90])
                    weight = .8 if side == "L" else 1.0
                    pole = _unit(pole + weight * (bias - axis * np.dot(bias, axis)))
                along = (u*u - v*v + d*d) / (2*d)
                elbow = shoulder + axis * along + pole * np.sqrt(u*u - along*along)
                arm = _frame(elbow - shoulder, axis)
                fore = _frame(target - elbow, shoulder - elbow)
                joint(upper, arm)
                joint(lower, fore)
                joint("hand_" + side, hand)
                for segment, relative, factors in ((upper, clav.inv() * arm, (-.36, -.16)),
                                                    (lower, fore.inv() * hand, (0, .54))):
                    x, _, _, w = relative.as_quat()
                    twist = (np.degrees(2 * np.arctan2(x, w)) + 180) % 360 - 180
                    for j, factor in enumerate(factors):
                        out[segment + "_twist" + str(j)] = _rot(roll=twist * factor).as_quat()
            frames.append(out)
        return frames

    def build_clip(self, holdtype, action, upper_frames=None):
        spec = CLIP_SPECS[(holdtype, action)]
        base_clip = self._load_clip(spec["base"])
        add_clip = self._load_clip(spec["add"]) if spec.get("add") else None
        add2_clip = self._load_clip(spec["add2"]) if spec.get("add2") else None
        motion_clip = self._load_clip(spec["motion"]) if spec.get("motion") else None
        n_steps = spec["frames"]
        loop = spec.get("loop", False)
        is_reload = spec.get("is_reload", False)
        aim_R = spec.get("aim_brace_offset")
        aim_L = spec.get("aim_brace_offset_L")

        raw_frames = []
        sway = []
        base_n = base_clip["frames"]

        # Precompute authentic BF2 stride motion for safe_walk / safe_run so the spine, head,
        # shoulders, and carried weapon move dynamically with every step instead of freezing.
        mot_frames = None
        mean_rel_R = mean_rel_L = None
        w_safe_ref = None
        if motion_clip is not None:
            mot_n = motion_clip["frames"]
            mot_frames = [
                self._walrus_fk(
                    motion_clip,
                    min(int(round(i * (mot_n - 1) / max(1, n_steps))), mot_n - 1),
                )
                for i in range(n_steps + 1)
            ]
            # Spine2-local hand positions across the walk/run cycle for zero-mean stride bob.
            rels_R = [wm["Spine2"][1].inv().apply(wm["RightHand"][0] - wm["Spine2"][0]) for wm in mot_frames]
            rels_L = [wm["Spine2"][1].inv().apply(wm["LeftHand"][0] - wm["Spine2"][0]) for wm in mot_frames]
            mean_rel_R = np.mean(rels_R, axis=0)
            mean_rel_L = np.mean(rels_L, axis=0)
            w_safe_ref = self._walrus_fk(base_clip, spec.get("base_frame", 0))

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

            z6_bob = None
            rifle_bob = None
            if mot_frames is not None:
                wm = mot_frames[i]
                bob_scale = spec.get("motion_bob", 0.85)
                sp2_m_p, sp2_m_r = wm["Spine2"]
                sp2_s_p, sp2_s_r = w_safe_ref["Spine2"]
                d_sp2 = sp2_m_r * sp2_s_r.inv()
                # Real BF2 stride oscillation in Spine2 frame, rotated into current world frame.
                osc_R_loc = (sp2_m_r.inv().apply(wm["RightHand"][0] - sp2_m_p) - mean_rel_R) * bob_scale
                osc_L_loc = (sp2_m_r.inv().apply(wm["LeftHand"][0] - sp2_m_p) - mean_rel_L) * bob_scale
                osc_R_w = sp2_m_r.apply(osc_R_loc)
                osc_L_w = sp2_m_r.apply(osc_L_loc)
                if holdtype in ("rifle", "heavy_rifle") and action in ("safe_walk", "safe_run"):
                    rifle_bob = self.arm_scale * osc_R_loc

                w = dict(wm)
                for bone_key, osc in [
                    ("RightArm", osc_R_w * 0.25),
                    ("RightForeArm", osc_R_w * 0.65),
                    ("RightHand", osc_R_w),
                    ("LeftArm", osc_L_w * 0.25),
                    ("LeftForeArm", osc_L_w * 0.65),
                    ("LeftHand", osc_L_w),
                    ("Wep_Root", osc_R_w),
                    ("LeftHandAttach", osc_L_w),
                ]:
                    if bone_key in w_safe_ref:
                        p_s, r_s = w_safe_ref[bone_key]
                        w[bone_key] = (sp2_m_p + d_sp2.apply(p_s - sp2_s_p) + osc, d_sp2 * r_s)

                if spec.get("z6_safe_carry", False):
                    # Convert real BF2 stride oscillation into heavy-cannon momentum (clipped safely
                    # inside arm reach while keeping noticeable stride bounce and barrel inertia).
                    is_run = action == "safe_run"
                    bob_x = float(np.clip(osc_R_w[0] * (0.55 if is_run else 0.45), -0.9, 0.9))
                    bob_y = float(np.clip(osc_R_w[1] * (0.65 if is_run else 0.50), -0.8, 0.8))
                    bob_z = float(np.clip(osc_R_w[2] * (0.75 if is_run else 0.60), -0.9, 1.1))
                    # During Run the torso leans forward ~16 deg and knees drive high; lift & hold
                    # the heavy Z-6 clear in front of the thighs so it never clips during sprint.
                    pitch_bias = 0.0
                    if is_run:
                        bob_x += 3.0
                        bob_y -= 0.8
                        bob_z += 2.6
                        pitch_bias = -6.0
                    elif action == "safe_crouch_walk":
                        # Raise & level the Z-6 cleanly above the crouched thighs/knees.
                        bob_x += 4.2
                        bob_y += 0.6
                        bob_z += 6.2
                        pitch_bias = -16.0
                    z6_bob = (
                        V([bob_x, bob_y, bob_z]),
                        (pitch_bias - bob_z * 2.0, bob_y * 2.8, bob_y * 2.2),
                    )
            else:
                w = self._walrus_fk(base_clip, bf, additives)
                if spec.get("z6_crouch_stride", False) and spec.get("z6_safe_carry", False):
                    ang1 = 2.0 * np.pi * (i / float(max(1, n_steps)))
                    s1, c1 = float(np.sin(ang1)), float(np.cos(ang1))
                    s2, c2 = float(np.sin(2.0 * ang1)), float(np.cos(2.0 * ang1))
                    z6_bob = (
                        V([4.2 + 0.85 * c2, 0.6 + 1.15 * s1, 6.2 + 1.15 * c2]),
                        (-16.0 + 3.8 * s2, 4.5 * s1, 4.5 * c1),
                    )

            if action in ("idle", "aim", "safe"):
                shift = np.zeros(3)
                for clip, frame, scale in additives:
                    positions = clip["pos"].get("Hips")
                    if positions:
                        shift += R_SPACE.apply(positions[min(frame, len(positions) - 1)]) * INCH_PER_M * scale
                sway.append(shift)
            raw_frames.append(
                self._pose_from_walrus(
                    w,
                    holdtype,
                    is_reload=is_reload,
                    aim_offset_R=aim_R,
                    aim_offset_L=aim_L,
                    z6_safe_carry=spec.get("z6_safe_carry", False),
                    z6_move_bob=z6_bob,
                    rifle_safe_bob=rifle_bob,
                    z6_cool_u=(i / float(max(1, n_steps))) if spec.get("z6_cool_reload", False) else None,
                    z6_crouch_u=(i / float(max(1, n_steps))) if spec.get("z6_crouch_stride", False) else None,
                    action=action,
                )
            )

        if loop and len(raw_frames) > 8:
            blend_len = min(14, len(raw_frames) // 4)
            f0 = raw_frames[0]
            f_end = raw_frames[-1]
            bones = list(f0.keys())
            for k in range(1, blend_len + 1):
                idx_f = len(raw_frames) - 1 - blend_len + k
                u = k / float(blend_len)
                alpha = u * u * (3.0 - 2.0 * u)
                cur = raw_frames[idx_f]
                blended = {}
                for b in bones:
                    r_cur = R.from_quat(cur[b])
                    r_delta = R.from_quat(f0[b]) * R.from_quat(f_end[b]).inv()
                    blended[b] = (_scale_rot(r_delta, alpha) * r_cur).as_quat()
                raw_frames[idx_f] = blended
            raw_frames[-1] = {b: f0[b].copy() for b in bones}

        bones = list(raw_frames[0].keys())
        for t in range(1, len(raw_frames)):
            for b in bones:
                q_prev = R.from_quat(raw_frames[t - 1][b])
                q_cur = R.from_quat(raw_frames[t][b])
                ang = (q_prev.inv() * q_cur).magnitude()
                if ang > np.deg2rad(35.0):
                    raw_frames[t][b] = _slerp_two(q_prev, q_cur, np.deg2rad(35.0) / ang).as_quat()

        # Match the standing carry in local joint space. Retain the cyclic part of
        # the source stride, without the source take's different shoulder and wrist set.
        if (holdtype, action) == ("rifle", "safe_walk"):
            # Calm, grounded military patrol walk for DC-15S & rifles on safety (44 frames = 1.47s
            # per 1 full L+R stride matching WalkSpeed = 60 in/s).
            # Preserves rifle_safe's EXACT anatomical shoulder/arm/elbow orientation (zero flipped
            # shoulder pauldrons, zero arm shaking!) while gently breathing & counter-rotating the
            # spine with subtle weighty weapon follow-through.
            ref = CLIP_SPECS[holdtype, "safe"]
            base_w = self._walrus_fk(self._load_clip(ref["base"]), ref["base_frame"])
            neutral = self._pose_from_walrus(
                base_w, holdtype, action="safe", walking_center=True,
                aim_offset_R=ref.get("aim_brace_offset"),
            )
            n_w = {}
            for bn in (
                "pelvis", "spine_0", "spine_1", "spine_2",
                "clavicle_R", "arm_upper_R", "arm_lower_R", "hand_R",
                "clavicle_L", "arm_upper_L", "arm_lower_L", "hand_L",
            ):
                bi = self.h_idx[bn]
                _, bp, boff, bq = self.human_bones[bi]
                pp, pr = n_w.get(bp, self.h_rest[bp] if bp >= 0 else (np.zeros(3), R.identity()))
                n_w[bi] = (pp + pr.apply(boff), pr * R.from_quat(neutral.get(bn, bq)))
            n_sp2_p, n_sp2_r = n_w[self.h_idx["spine_2"]]
            n_hr_p, n_hr_r = n_w[self.h_idx["hand_R"]]
            wrist_loc = n_sp2_r.inv().apply(n_hr_p - n_sp2_p)
            bore_loc = n_sp2_r.inv() * n_hr_r * _rot(*WRIST_CALIB[holdtype]).inv()
            # Preserve exact anatomical elbow vectors from rifle_safe in spine_2 frame so
            # shoulder bells & upper arms NEVER twist backward or pop out of their sockets!
            el_loc_R = n_sp2_r.inv().apply(n_w[self.h_idx["arm_lower_R"]][0] - n_w[self.h_idx["arm_upper_R"]][0])
            el_loc_L = n_sp2_r.inv().apply(n_w[self.h_idx["arm_lower_L"]][0] - n_w[self.h_idx["arm_upper_L"]][0])

            count = len(raw_frames) - 1
            rebuilt = []
            for i in range(count + 1):
                # 1 calm L+R stride cycle across 44 frames (1.47s, matching WalkSpeed = 60 in/s).
                phase = 2.0 * np.pi * i / max(1, count)
                s1 = float(np.sin(phase))
                s1_lag = float(np.sin(phase - 0.30))
                s2 = float(np.sin(2.0 * phase - 0.45))
                s2_wep = float(np.sin(2.0 * phase - 0.72))
                out = neutral.copy()
                world = {}

                def joint_sw(name, rotation=None):
                    index = self.h_idx[name]
                    _, parent, offset, bind = self.human_bones[index]
                    p, r = world.get(parent, self.h_rest[parent] if parent >= 0 else (np.zeros(3), R.identity()))
                    if rotation is None:
                        rotation = r * R.from_quat(out.get(name, bind))
                    else:
                        out[name] = (r.inv() * rotation).as_quat()
                    world[index] = p + r.apply(offset), rotation
                    return world[index]

                # Smooth, grounded military patrol torso sway: +1.2 deg lean, +-1.0 deg step nod,
                # +-3.0 deg counter-rotation yaw, +-1.5 deg lateral weight-shift roll.
                for name, frac in (("spine_0", 0.25), ("spine_1", 0.35), ("spine_2", 0.40)):
                    _, r = joint_sw(name)
                    joint_sw(
                        name,
                        _rot((1.2 + 1.0 * s2) * frac, -3.0 * s1 * frac, 1.5 * s1_lag * frac) * r,
                    )
                sp2_pos, sp2_rot = world[self.h_idx["spine_2"]]
                r_sp2 = sp2_rot * self.h_rest_name["spine_2"][1].inv()

                # Neck & head stay calm and steady scanning forward (~65% counter-stabilized).
                _, neck_r = joint_sw("neck_0")
                joint_sw("neck_0", _rot(-0.4 + 0.25 * s2, 1.1 * s1, -0.5 * s1_lag) * neck_r)
                _, head_r = joint_sw("head")
                joint_sw("head", _rot(-0.5 + 0.45 * s2, 0.9 * s1, -0.5 * s1_lag) * head_r)

                # Subtle weighty inertial follow-through on the carried blaster (zero arm shake!).
                bore = sp2_rot * bore_loc * _rot(0.55 * s2_wep, 0.70 * s1_lag, 0.65 * s1_lag)
                right = bore * _rot(*WRIST_CALIB[holdtype])
                left = bore * _rot(*SUPPORT_ORIENT[holdtype])
                trigger = sp2_pos + sp2_rot.apply(wrist_loc) + r_sp2.apply(
                    V([0.12 * s1, 0.16 * s1_lag, 0.18 * s2_wep])
                )
                palm = trigger + right.apply(V([3.65, 0.0, -1.47])) + bore.apply(V([10.011, 0.0, 4.322]))
                left_target = palm - left.apply(V([3.65, 0.0, 1.85]))

                for side, sign, hand, target, el_loc in (
                    ("R", -1, right, trigger, el_loc_R),
                    ("L", 1, left, left_target, el_loc_L),
                ):
                    clav_name = "clavicle_" + side
                    _, clav_r = joint_sw(clav_name)
                    clav_r = _rot(0.0, -sign * 0.7 * s1, sign * 0.45 * s2) * clav_r
                    joint_sw(clav_name, clav_r)
                    upper, lower = "arm_upper_" + side, "arm_lower_" + side
                    shoulder, _ = joint_sw(upper)
                    u, v = [np.linalg.norm(self.human_bones[self.h_idx[n]][2]) for n in (lower, "hand_" + side)]
                    vec = target - shoulder
                    d = float(np.clip(np.linalg.norm(vec), 6.2, u + v - 0.14))
                    axis = _unit(vec)
                    # Anatomical elbow pole from rifle_safe — guaranteed zero shoulder flip!
                    pole_dir = sp2_rot.apply(el_loc)
                    pole_raw = pole_dir - axis * np.dot(pole_dir, axis)
                    pole = _unit(pole_raw)
                    along = (u * u - v * v + d * d) / (2.0 * d)
                    elbow = shoulder + axis * along + pole * np.sqrt(max(1e-6, u * u - along * along))
                    arm = _frame(elbow - shoulder, axis)
                    fore = _frame(shoulder + axis * d - elbow, shoulder - elbow)
                    joint_sw(upper, arm)
                    joint_sw(lower, fore)
                    joint_sw("hand_" + side, hand)
                    for segment, relative, factors in ((upper, clav_r.inv() * arm, (-0.36, -0.16)),
                                                       (lower, fore.inv() * hand, (0.0, 0.54))):
                        x, _, _, qw = relative.as_quat()
                        twist = (np.degrees(2.0 * np.arctan2(x, qw)) + 180.0) % 360.0 - 180.0
                        for j, factor in enumerate(factors):
                            out[segment + "_twist" + str(j)] = _rot(roll=twist * factor).as_quat()
                rebuilt.append(out)
            raw_frames = rebuilt
        elif (holdtype, action) in (("heavy_hip", "safe_walk"), ("heavy_hip", "walk")):
            rest = "safe" if action == "safe_walk" else "idle"
            ref = CLIP_SPECS[holdtype, rest]
            neutral = self._pose_from_walrus(
                self._walrus_fk(self._load_clip(ref["base"]), ref["base_frame"]),
                holdtype, action=rest, walking_center=True, aim_offset_R=ref.get("aim_brace_offset"),
                z6_safe_carry=ref.get("z6_safe_carry", False),
            )
            for bone in bones:
                stride = R.from_quat([frame[bone] for frame in raw_frames])
                delta = stride[:-1].mean().inv() * stride
                center = R.from_quat(neutral[bone])
                cycle = center * R.from_rotvec(.45 * delta.as_rotvec())
                for frame, q in zip(raw_frames, cycle.as_quat()):
                    frame[bone] = q

        if upper_frames is not None:
            if holdtype == "heavy_hip" and action == "idle":
                # Build raised knee-clearing upper-body variant for kneeling Crouch Idle.
                crouch_frames = []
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
                    w_c = self._walrus_fk(base_clip, bf, additives)
                    crouch_frames.append(self._pose_from_walrus(w_c, holdtype, action="crouch_idle"))
                if loop and len(crouch_frames) > 8:
                    blend_len = min(14, len(crouch_frames) // 4)
                    f0_c, fe_c = crouch_frames[0], crouch_frames[-1]
                    bkeys = list(f0_c.keys())
                    for k in range(1, blend_len + 1):
                        idx_f = len(crouch_frames) - 1 - blend_len + k
                        u = k / float(blend_len)
                        alpha = u * u * (3.0 - 2.0 * u)
                        cur = crouch_frames[idx_f]
                        crouch_frames[idx_f] = {
                            b: (_scale_rot(R.from_quat(f0_c[b]) * R.from_quat(fe_c[b]).inv(), alpha) * R.from_quat(cur[b])).as_quat()
                            for b in bkeys
                        }
                    crouch_frames[-1] = {b: f0_c[b].copy() for b in bkeys}
                upper_frames.extend(crouch_frames)
            else:
                upper_frames.extend(f.copy() for f in raw_frames)
        if action not in ("walk", "run", "safe_walk", "safe_run", "crouch_walk", "safe_crouch_walk"):
            stance = self._stance(holdtype, action)
            # Rebase spine_0 so that the weapon, hands and head retain their world rotations.
            correction = stance[3].inv() * self.h_rest_name["pelvis"][1]
            for f in raw_frames:
                f["spine_0"] = (correction * R.from_quat(f["spine_0"])).as_quat()
            if sway:
                self._plant(raw_frames, stance, V(sway))
        return raw_frames


def export_all_bf2(human_bones, export_fn, raw_dir=RAW_DEFAULT):
    """Bake standing, safe-carry, and locomotion-compatible clips for the primary blasters."""
    retargeter = Bf2Retargeter(human_bones, raw_dir=raw_dir)
    for holdtype in BF2_HOLDTYPES:
        actions = ("idle", "safe", "safe_walk", "safe_run", "walk", "run", "aim", "fire", "aim_fire", "reload")
        if holdtype == "heavy_hip":
            actions = (*actions, "crouch_walk", "safe_crouch_walk")
        for action in actions:
            name = f"{holdtype}_{action}"
            upper = [] if action not in ("walk", "run", "safe_walk", "safe_run", "crouch_walk", "safe_crouch_walk") else None
            frames = retargeter.build_clip(holdtype, action, upper)
            export_fn(name, frames)
            if upper:
                export_fn(name + "_upper", upper)
            print(f"{name} ({len(frames)} keys)", flush=True)
