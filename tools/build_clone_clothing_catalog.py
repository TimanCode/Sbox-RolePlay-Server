"""Regenerate the native wardrobe from ModelDoc sources. Python 3.10+, no DCC required."""
import argparse
from collections import Counter
from itertools import combinations
import json
from pathlib import Path
import re

ASSETS = Path(__file__).resolve().parents[1] / "Assets"
ROOTS = ("clones",)
# Only the equipment replacements occupy outer slots. The inner suit is independent.
# Complete belts share Waist. Other accessories remain stackable.
CATEGORIES = {
    "helmet": "Hat", "cap": "HatUniform", "visor": "Eyewear",
    "macrobinoculars": "GlassesSpecial", "antenna": "HeadTech", "cheek_flaps": "Headwear",
    "chest": "Tops", "legs": "Trousers", "uniform": "Uniform",
    "base": "Underwear", "base_chest": "Shirt", "base_legs": "Bottoms",
    "backpack": "Vest", "chest_rig": "Vest", "pauldron": "Tops", "suspenders": "Vest",
    "bandolier": "Vest", "shoulder_antenna": "Tops", "rank_plaque": "Tops",
    "belt": "Bottoms", "kama": "Skirt", "holster": "Bottoms",
}
UNDER = {"base": "Chest, Groin", "base_chest": "Chest", "base_legs": "Groin"}
OVER = {"helmet": "HeadTop", "cap": "HeadTop", "chest": "Chest", "legs": "Groin",
        "uniform": "Chest, Groin", "belt": "Waist"}
HIDE = {"chest": "Chest, Hands", "legs": "Legs, Feet", "helmet": "Head",
        "uniform": "Head, Chest, Hands, Legs, Feet", "base": "Head, Chest, Hands, Legs, Feet",
        "base_chest": "Chest, Hands", "base_legs": "Legs, Feet"}
ATTACHMENTS = {
    "airborne_bandolier": "bandolier", "arc_kama": "kama", "arf_cheek_flaps": "cheek_flaps",
    "base_clone_belt": "belt", "belt_pouches": "belt", "chest_ammo_rig": "chest_rig", "clone_mortar_folded": "backpack",
    "dc17_holster_rig": "holster", "gree_suspenders": "suspenders",
    "macrobinoculars": "macrobinoculars", "macrobinoculars_bly": "macrobinoculars",
    "rangefinder_antenna": "antenna", "rank_plaque": "rank_plaque",
    "shoulder_antenna": "shoulder_antenna",
}
UNITS = {
    "legion501": "501st", "legion104": "104th", "legion212": "212th", "legion327": "327th",
    "legion41": "41st", "legion41_camo": "41st_camo", "legion41_gree": "41st",
    "airborne_2nd": "2nd_airborne", "coruscant_guard": "guard", "engineering_battalion": "engineer",
    "medical_corps": "medic", "shadow_trooper": "shadow", "standard_trooper": "standard",
    "commander_rex": "501st", "commander_bly": "327th", "commander_cody": "212th",
    "commander_wolffe": "104th",
}
WORDS = {"arc": "ARC", "arf": "ARF", "jt12": "JT-12", "dc17": "DC-17", "phase2": "Phase II",
         "501st": "501st", "41st": "41st", "104th": "104th", "212th": "212th", "327th": "327th",
         "2nd": "2nd"}


def label(slug):
    return " ".join(WORDS.get(w, w.capitalize()) for w in slug.split("_") if w)


def describe(p):
    stem, parent = p.stem, p.parent.name
    if p.parts[2] == "gear":
        suffix = stem.removeprefix(parent).lstrip("_")
        unit = next((v for v in UNITS.values() if suffix == v or suffix.endswith("_" + v)), "")
        slot = ATTACHMENTS.get(parent, parent.split("_")[-1])
        if parent == "base_clone_belt":
            if suffix in ("41st_gree", "327th_bly", "212th_cody"):
                unit = suffix.split("_")[0]
            return slot, "Base Utility Belt", label(suffix) or "Standard", unit
        if slot == "jetpack":
            slot = "backpack"
        return slot, label(parent.removeprefix("clone_")), label(suffix) or "Standard", unit
    if parent == "clone_undersuit":
        return {
            "clone_undersuit": ("base", "Undersuit", "Bare Head", ""),
            "clone_undersuit_nohead": ("base", "Undersuit", "Helmet Ready", ""),
            "clone_undersuit_chest": ("base_chest", "Undersuit", "Compression Shirt", ""),
            "clone_undersuit_legs": ("base_legs", "Undersuit", "Compression Trousers", ""),
        }[stem]
    if parent == "clone_officer":
        slot = stem.removeprefix("clone_officer_")
        title = {"chest": "Tunic", "legs": "Trousers", "cap": "Cap", "holster": "Holster"}[slot]
        return slot, "Officer " + title, "Standard", ""
    if parent == "clone_cadet":
        if stem.endswith("_helmet"):
            return "helmet", "Cadet Helmet", "Training", ""
        _, _, color, index = stem.split("_")
        return "uniform", "Cadet Uniform", f"{color.capitalize()} Squad {index}", ""
    group = p.parts[3]
    unit = UNITS[group]
    role = stem.removeprefix(group + "_").rsplit("_", 1)[0] if parent == "roles" else ""
    variant = label(group) if group.startswith("commander_") else label(unit)
    if group == "legion41_gree":
        variant = "Commander Gree"
    part = stem.split("_")[-1]
    if stem.endswith("_visor_down"):
        return "helmet", "Helmet", variant + " (Visor Down)", unit
    title = {"legs": "Leg Armor", "chest": "Chest Armor", "helmet": "Helmet",
             "backpack": "Backpack", "jetpack": "Jetpack"}[part]
    return "backpack" if part == "jetpack" else part, title, (variant + " " + label(role)).strip(), unit


def resource(p):
    slot, title, subtitle, unit = describe(p)
    tags = ["clone", "slot:" + slot]
    if unit:
        tags.append("legion:" + unit)
    tags.append("item:" + p.stem)
    return dict(Title=f"Clone {title} - {subtitle}", Subtitle=subtitle, Type="Clothing", Category=CATEGORIES[slot],
                Tags=",".join(tags), Model=p.as_posix(), HumanAltModel=p.as_posix(),
                SlotsUnder=UNDER.get(slot, "None"), SlotsOver=OVER.get(slot, "None"),
                HideBody=HIDE.get(slot, 0), DeformationMode="None", AllowTintSelect=False)


def inventory():
    for root in ROOTS:
        for path in sorted((ASSETS / "models" / root).rglob("*.vmdl")):
            # CloneWardrobe.Resolve maps these aliases to the first numbered skin.
            if re.fullmatch("clone_cadet_(red|yellow|green)", path.stem):
                continue
            model = path.relative_to(ASSETS)
            yield model.with_suffix(".clothing"), resource(model)
            # Packed skins share the default model. Each named material group is one item.
            for name in re.findall(r'_class\s*=\s*"MaterialGroup"\s+name\s*=\s*"([^"]+)"', path.read_text("utf-8-sig")):
                variant = model.with_stem(name)
                item = resource(variant)
                item.update(Model=model.as_posix(), HumanAltModel=model.as_posix(), MaterialGroup=name)
                yield variant.with_suffix(".clothing"), item


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="validate without writing")
    parser.add_argument("--compiled", action="store_true", help="also require compiled resources")
    args = parser.parse_args()
    expected = {}
    for path, item in inventory():
        if path in expected:
            raise ValueError(f"Duplicate model or material group: {path}")
        expected[path] = item
    errors, records, labels, names = [], [], set(), set()
    changed = 0
    for p, obj in expected.items():
        path = ASSETS / p
        encoded = json.dumps(obj, indent=2) + "\n"
        if not args.check and (not path.exists() or path.read_text("utf-8") != encoded):
            path.write_text(encoded, "utf-8", newline="\n")
            changed += 1
        key = obj["Title"]
        if key in labels or p.stem in names:
            errors.append(f"Duplicate listing: {key} {p}")
        labels.add(key)
        names.add(p.stem)
        if not path.is_file():
            errors.append(f"Missing: {p}")
    for path in ASSETS.rglob("*.clothing"):
        p = path.relative_to(ASSETS)
        obj = json.loads(path.read_text("utf-8-sig"))
        if p not in expected or obj != expected[p]:
            errors.append(f"Unexpected resource or schema drift: {p}")
            continue
        model = ASSETS / obj["Model"]
        if not model.is_file() or model.parent != path.parent:
            errors.append(f"Broken reference: {p}")
        doc = model.read_text("utf-8-sig")
        for ref in re.findall(r'(?:filename|to)\s*=\s*"([^"]+)"', doc):
            if not (ASSETS / ref).is_file():
                errors.append(f"Missing dependency of {p}: {ref}")
        if args.compiled:
            for src in (path, model):
                binary = Path(str(src) + "_c")
                if not binary.is_file() or not binary.stat().st_size:
                    errors.append(f"Missing binary: {binary}")
        slot = describe(p)[0]
        masks = [set(obj[k].split(", ")) - {"None"} for k in ("SlotsUnder", "SlotsOver")]
        records.append((slot, p, masks))
    # Independent rule for the expected conflicts, including full versus partial outfits.
    exclusive = [{"belt"}, {"cap", "helmet"}, {"uniform", "chest"}, {"uniform", "legs"},
                 {"base", "base_chest"}, {"base", "base_legs"}]
    pairs = 0
    for (a, pa, ma), (b, pb, mb) in combinations(records, 2):
        conflict = bool(ma[0] & mb[0] or ma[1] & mb[1])
        if conflict != any({a, b} <= rule for rule in exclusive):
            errors.append(f"Incorrect slot compatibility: {pa}, {pb}")
        pairs += 1
    print(f"{len(records)} resources, {changed} written, {pairs} pairs, {len(errors)} errors")
    print(dict(sorted(Counter(o["Category"] for o in expected.values()).items())))
    if errors:
        raise SystemExit("\n".join(errors[:25]))


if __name__ == "__main__":
    main()
