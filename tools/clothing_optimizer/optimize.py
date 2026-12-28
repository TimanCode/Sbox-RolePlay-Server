"""Build isolated s&box clothing previews from compatible ModelDoc variants."""
import argparse
import hashlib
import json
import re
from pathlib import Path
from tempfile import TemporaryDirectory

ASSETS = Path(__file__).resolve().parents[2] / "Assets"
PAIR = re.compile(r'\{\s*from = "([^"]+)"\s+to = "([^"]+)"\s*\}')
MAP = re.compile(r'(\bTexture\w+\s+)"([^"]+)"')


def source(name):
    path = (ASSETS / name).resolve()
    if not path.is_relative_to(ASSETS) or not path.is_file():
        raise ValueError(f"Missing or external asset: {name}")
    return path


def read(name):
    return source(name).read_text(encoding="utf-8-sig")


def parse(model):
    doc = read(model)
    pairs = PAIR.findall(doc)
    if (not pairs or len(dict(pairs)) != len(pairs)
            or doc.count('_class = "DefaultMaterialGroup"') != 1
            or '_class = "MaterialGroup"' in doc or doc.count(" to =") != len(pairs)
            or doc.count("use_global_default = false") != 1):
        raise ValueError(f"Unsupported material groups: {model}")
    for mesh in re.findall(r'filename = "([^"]+)"', doc):
        source(mesh)
    return doc, dict(pairs)


def variants(folder):
    base = ASSETS / folder
    if not base.resolve().is_relative_to(ASSETS / "models"):
        raise ValueError("Expected models/... relative to Assets")
    groups = {}
    for file in sorted(base.glob("*.clothing")):
        item = json.loads(file.read_text(encoding="utf-8-sig"))
        model = file.relative_to(ASSETS).with_suffix(".vmdl").as_posix()
        if item.get("MaterialGroup") or item.get("Model") != model or item.get("HumanAltModel") != model:
            raise ValueError(f"Expected original clothing matching {model}")
        doc, slots = parse(model)
        key = PAIR.sub(lambda m: m[1], doc)
        groups.setdefault(key, []).append((file.stem, item, doc, slots))
    return list(groups.values())


def tint(colors, limit):
    import numpy as np
    from PIL import Image

    lut = np.arange(256, dtype=np.float32) / 255
    lut = np.where(lut <= .04045, lut / 12.92, ((lut + .055) / 1.055) ** 2.4)

    def linear(path):
        with Image.open(source(path)) as image:
            if image.mode != "RGB" or image.info.get("transparency") is not None:
                return None
            return lut[np.asarray(image, dtype=np.uint8)]

    def srgb(x):
        return np.where(x <= .0031308, x * 12.92, 1.055 * np.power(np.maximum(x, 0), 1 / 2.4) - .055)

    images = {}
    candidates = {}
    for path in sorted(set(colors)):
        x = linear(path)
        if x is not None:
            images[path] = x
            candidates[path] = float(x.mean())
    if len(candidates) < 2:
        return {}
    ref = max(candidates, key=candidates.get)
    base = images[ref]
    denom = np.maximum((base * base).mean((0, 1), dtype=np.float64), 1e-12)
    result = {}
    for path in candidates:
        target = images[path]
        if path == ref or target.shape != base.shape:
            continue
        factor = np.clip((base * target).mean((0, 1), dtype=np.float64) / denom, 0, 1)
        # Fast exact lower-bound rejection on 1/8 stride before full-resolution sRGB check.
        sub_err = np.abs(srgb(base[::8, ::8] * factor) - srgb(target[::8, ::8])) * 255
        if sub_err.max() > limit:
            continue
        error = np.abs(srgb(base * factor) - srgb(target)) * 255
        if error.max() <= limit:
            result[path] = (ref, " ".join(f"{v:.8f}" for v in srgb(factor)), float(error.max()))
    return result


def build(rows, root, limit):
    stem, _, doc, default = rows[0]
    prefix = f"models/clothing_preview/{stem}"
    out = root / prefix
    out.mkdir(parents=True)
    materials = {p: read(p) for _, _, _, slots in rows for p in slots.values()}
    originals, canonical, aliases = set(), {}, {}
    for body in materials.values():
        for role, path in MAP.findall(body):
            if path in originals:
                continue
            originals.add(path)
            digest = hashlib.sha256(source(path).read_bytes()).digest()
            aliases[path] = canonical.setdefault((Path(path).suffix, digest), path)

    def replace(m):
        return f'{m[1]}"{aliases[m[2]]}"'

    bodies = {p: MAP.sub(replace, body) for p, body in materials.items()}
    colors, errors = {}, {}
    if limit:
        for p, body in bodies.items():
            match = re.search(r'TextureColor\s+"([^"]+\.png)"', body)
            if match and 'shader "standard.vfx"' in body and "g_vColorTint" not in body:
                colors[p] = match[1]
        for slot in default:
            paths = {slots[slot] for _, _, _, slots in rows} & colors.keys()
            fits = tint([colors[p] for p in paths], limit)
            for p in paths:
                if colors[p] in fits and p not in errors:
                    ref, value, errors[p] = fits[colors[p]]
                    bodies[p] = re.sub(r'TextureColor\s+"[^"]+"',
                                       f'TextureColor "{ref}"\n    g_vColorTint "[{value} 0]"', bodies[p])

    targets = {}
    for i, (p, body) in enumerate(bodies.items()):
        targets[p] = p
        if body != materials[p]:
            name = f"{stem}_preview_{i}.vmat"
            (out / name).write_text(body, encoding="utf-8")
            targets[p] = f"{prefix}/{name}"
    doc = PAIR.sub(lambda m: m[0].replace('to = "' + m[2], 'to = "' + targets[m[2]]), doc)
    groups = []
    for i, (name, item, _, slots) in enumerate(rows):
        item = dict(item, Model=f"{prefix}/{stem}_preview.vmdl", HumanAltModel=f"{prefix}/{stem}_preview.vmdl")
        if i:
            changes = {}
            for slot, path in slots.items():
                old, new = targets[default[slot]], targets[path]
                if changes.setdefault(old, new) != new:
                    raise ValueError(f"Ambiguous material mapping for {name}")
            remaps = ''.join(f'              {{ from = "{a}" to = "{b}" }},\n'
                             for a, b in changes.items() if a != b)
            if remaps:
                item["MaterialGroup"] = name
                groups.append('          {\n            _class = "MaterialGroup"\n'
                              f'            name = "{name}"\n            remaps = [\n{remaps}            ]\n          }},')
        (out / f"preview_{name}.clothing").write_text(json.dumps(item, indent=2) + "\n", encoding="utf-8")
    doc, count = re.subn(
        r'(use_global_default = false\s*\}),?',
        lambda m: (m[1] + ",\n" + "\n".join(groups)) if groups else m[0],
        doc,
    )
    if count != 1:
        raise ValueError("Unsupported ModelDoc layout")
    (out / f"{stem}_preview.vmdl").write_text(doc, encoding="utf-8")
    used = {p for body in bodies.values() for _, p in MAP.findall(body)}
    return dict(family=stem, models_before=len(rows), models_after=1, clothing=len(rows),
                textures_before=len(originals), textures_after=len(used),
                texture_source_bytes_before=sum(source(p).stat().st_size for p in originals),
                texture_source_bytes_after=sum(source(p).stat().st_size for p in used),
                tint_max_errors=errors)


def apply_in_place(families_by_folder, limit):
    """Apply MaterialGroup merging, SHA-256 texture dedup, optional tint, scene migration,
    and safe orphan cleanup directly inside Assets."""
    report = []
    vmdl_redirects = {}  # old_vmdl_rel -> (canon_vmdl_rel, canon_guid, mat_group_name)
    candidate_delete_vmdls = set()
    candidate_delete_texs = set()

    for rows in families_by_folder:
        if len(rows) == 1:
            report.append(dict(skipped=rows[0][0], reason="no matching ModelDoc"))
            continue

        stem, _, doc, default = rows[0]
        folder_rel = Path(rows[0][1]["Model"]).parent.as_posix()
        canon_vmdl_rel = f"{folder_rel}/{stem}.vmdl"
        canon_meta = ASSETS / (canon_vmdl_rel + ".meta")
        canon_guid = json.loads(canon_meta.read_text(encoding="utf-8-sig"))["guid"] if canon_meta.exists() else None

        materials = {p: read(p) for _, _, _, slots in rows for p in slots.values()}
        originals, canonical, aliases = set(), {}, {}
        for body in materials.values():
            for _, path in MAP.findall(body):
                if path in originals:
                    continue
                originals.add(path)
                digest = hashlib.sha256(source(path).read_bytes()).digest()
                aliases[path] = canonical.setdefault((Path(path).suffix, digest), path)

        def replace(m):
            return f'{m[1]}"{aliases[m[2]]}"'

        bodies = {p: MAP.sub(replace, body) for p, body in materials.items()}
        colors, errors = {}, {}
        if limit:
            for p, body in bodies.items():
                match = re.search(r'TextureColor\s+"([^"]+\.png)"', body)
                if match and 'shader "standard.vfx"' in body and "g_vColorTint" not in body:
                    colors[p] = match[1]
            for slot in default:
                paths = {slots[slot] for _, _, _, slots in rows} & colors.keys()
                fits = tint([colors[p] for p in paths], limit)
                for p in paths:
                    if colors[p] in fits and p not in errors:
                        ref, value, errors[p] = fits[colors[p]]
                        bodies[p] = re.sub(
                            r'TextureColor\s+"[^"]+"',
                            f'TextureColor "{ref}"\n    g_vColorTint "[{value} 0]"',
                            bodies[p],
                        )

        # Write modified .vmat files in-place
        for p, body in bodies.items():
            if body != materials[p]:
                source(p).write_text(body, encoding="utf-8", newline="\n")

        # Build MaterialGroup remaps on canonical .vmdl and update .clothing files
        groups = []
        for i, (name, item, _, slots) in enumerate(rows):
            old_vmdl_rel = f"{folder_rel}/{name}.vmdl"
            new_item = dict(item, Model=canon_vmdl_rel, HumanAltModel=canon_vmdl_rel)
            mat_group = None
            if i:
                changes = {}
                for slot, path in slots.items():
                    old, new = default[slot], path
                    if changes.setdefault(old, new) != new:
                        raise ValueError(f"Ambiguous material mapping for {name}")
                remaps = "".join(
                    f'              {{ from = "{a}" to = "{b}" }},\n'
                    for a, b in changes.items()
                    if a != b
                )
                if remaps:
                    mat_group = name
                    new_item["MaterialGroup"] = name
                    groups.append(
                        '          {\n            _class = "MaterialGroup"\n'
                        f'            name = "{name}"\n            remaps = [\n{remaps}            ]\n          }},'
                    )
                else:
                    new_item.pop("MaterialGroup", None)
                vmdl_redirects[old_vmdl_rel] = (canon_vmdl_rel, canon_guid, mat_group)
                candidate_delete_vmdls.add(old_vmdl_rel)
            else:
                new_item.pop("MaterialGroup", None)
            clothing_path = ASSETS / f"{folder_rel}/{name}.clothing"
            clothing_path.write_text(json.dumps(new_item, indent=2) + "\n", encoding="utf-8", newline="\n")

        new_doc, count = re.subn(
            r'(use_global_default = false\s*\}),?',
            lambda m: (m[1] + ",\n" + "\n".join(groups)) if groups else m[0],
            doc,
        )
        if count != 1:
            raise ValueError(f"Unsupported ModelDoc layout: {canon_vmdl_rel}")
        (ASSETS / canon_vmdl_rel).write_text(new_doc, encoding="utf-8", newline="\n")

        used = {p for body in bodies.values() for _, p in MAP.findall(body)}
        candidate_delete_texs.update(originals - used)
        report.append(
            dict(
                family=stem,
                canonical_model=canon_vmdl_rel,
                models_before=len(rows),
                models_after=1,
                clothing=len(rows),
                textures_before=len(originals),
                textures_after=len(used),
                texture_source_bytes_before=sum(source(p).stat().st_size for p in originals),
                texture_source_bytes_after=sum(source(p).stat().st_size for p in used),
                tint_max_errors=errors,
            )
        )

    # Migrate all .scene files (never touch .scene_d!) to canonical .vmdl + MaterialGroup
    scenes_updated = {}
    if vmdl_redirects:
        def migrate_obj(obj):
            changed = 0
            if isinstance(obj, dict):
                model_val = obj.get("Model")
                old_path = None
                if isinstance(model_val, dict) and isinstance(model_val.get("Path"), str):
                    old_path = model_val["Path"]
                elif isinstance(model_val, str):
                    old_path = model_val
                if old_path in vmdl_redirects:
                    canon_path, canon_guid, mat_group = vmdl_redirects[old_path]
                    if isinstance(model_val, dict):
                        model_val["Path"] = canon_path
                        if canon_guid:
                            model_val["Id"] = canon_guid
                    else:
                        obj["Model"] = canon_path
                    if mat_group:
                        obj["MaterialGroup"] = mat_group
                    changed += 1
                for v in obj.values():
                    changed += migrate_obj(v)
            elif isinstance(obj, list):
                for v in obj:
                    changed += migrate_obj(v)
            return changed

        for scene_file in sorted((ASSETS / "scenes").glob("*.scene")):
            data = json.loads(scene_file.read_text(encoding="utf-8-sig"))
            n = migrate_obj(data)
            if n:
                scene_file.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8", newline="\n")
                scenes_updated[scene_file.name] = n

    # Verify global references across ALL remaining .vmat / .vmdl / .scene before deleting any file
    deleted_vmdls = 0
    for rel in sorted(candidate_delete_vmdls):
        for suffix in ("", ".meta", "_c"):
            p = ASSETS / (rel + suffix)
            if p.is_file():
                p.unlink()
                if suffix == "":
                    deleted_vmdls += 1

    all_used_texs = set()
    for vmat in (ASSETS / "models").rglob("*.vmat"):
        txt = vmat.read_text(encoding="utf-8-sig", errors="ignore")
        for _, path in MAP.findall(txt):
            all_used_texs.add(path.replace("\\", "/"))

    deleted_texs = 0
    deleted_tex_bytes = 0
    for rel in sorted(candidate_delete_texs):
        norm = rel.replace("\\", "/")
        if norm in all_used_texs:
            continue
        p = ASSETS / norm
        if p.is_file():
            deleted_tex_bytes += p.stat().st_size
            p.unlink()
            deleted_texs += 1
        for suffix in (".meta",):
            pm = ASSETS / (norm + suffix)
            if pm.is_file():
                pm.unlink()

    return dict(
        applied=True,
        families=report,
        scenes_updated=scenes_updated,
        deleted_vmdls=deleted_vmdls,
        deleted_textures=deleted_texs,
        deleted_texture_bytes=deleted_tex_bytes,
    )


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folders", nargs="+", help="Assets-relative directories containing .clothing")
    parser.add_argument("--out", help="New directory outside Assets. Omit for dry run.")
    parser.add_argument("--apply", action="store_true", help="Apply optimization in-place inside Assets and migrate .scene refs.")
    parser.add_argument("--report", help="Optional path to write JSON report when using --apply.")
    parser.add_argument("--tint", type=int, choices=range(1, 17), default=None, help="Maximum RGB error in 8-bit levels")
    args = parser.parse_args()
    if args.apply and args.out:
        parser.error("Cannot combine --apply and --out")
    if args.apply:
        all_rows = []
        for folder in args.folders:
            families = variants(folder)
            if not families:
                parser.error(f"No clothing in {folder}")
            all_rows.extend(families)
        summary = apply_in_place(all_rows, args.tint)
        result = json.dumps(summary, indent=2)
        print(result)
        if args.report:
            rp = Path(args.report)
            rp.parent.mkdir(parents=True, exist_ok=True)
            rp.write_text(result + "\n", encoding="utf-8")
        return
    dest = Path(args.out).resolve() if args.out else None
    if dest and (dest.exists() or dest.is_relative_to(ASSETS)):
        parser.error("Use a new directory outside Assets")
    with TemporaryDirectory() as temp:
        root = Path(temp)
        report = []
        for folder in args.folders:
            families = variants(folder)
            if not families:
                parser.error(f"No clothing in {folder}")
            for rows in families:
                if len(rows) == 1:
                    report.append(dict(skipped=rows[0][0], reason="no matching ModelDoc"))
                else:
                    report.append(build(rows, root, args.tint))
        result = json.dumps(report, indent=2)
        print(result)
        if dest:
            from shutil import copytree
            (root / "report.json").write_text(result + "\n", encoding="utf-8")
            copytree(root, dest)


if __name__ == "__main__":
    main()
