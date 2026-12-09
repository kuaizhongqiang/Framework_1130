#!/usr/bin/env python3
"""FBX -> 白模 GLB（Blender 端）。

口径（plan §5.1.3 / `D-20261209-01`）：
  - 导出 `export_image_format='NONE'`、导入 `use_image_search=False`：产物必须是白模；
  - 单位钉死 1 单位 = 1 m；导入后 `transform_apply` 烘焙变换；
  - 折边 89°，运行期不再重算法线；
  - 写 `<report>.json`（ok + 统计 + 警告），Node 侧据此判定成败，不靠退出码猜。

用法：
  blender -b --factory-startup --python tools/model/blender/fbx_to_glb.py -- --probe
  blender -b --factory-startup --python tools/model/blender/fbx_to_glb.py -- \
      --in Assets/Art/Models/src/fuzi.fbx --out web/public/models/fuzi.glb --report /tmp/fuzi.json
"""
import argparse
import json
import os
import sys

import bpy

SHARP_ANGLE_DEG = 89.0
MAX_EXTENT = 500.0
METERS = 1.0


def parse_args():
    argv = sys.argv
    argv = argv[argv.index("--") + 1 :] if "--" in argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--probe", action="store_true")
    parser.add_argument("--in", dest="src", default="")
    parser.add_argument("--out", dest="dst", default="")
    parser.add_argument("--report", default="")
    parser.add_argument("--scale", type=float, default=1.0)
    return parser.parse_args(argv)


def probe():
    """Print the operator property sets so parameters are fixed from reality, not memory."""
    for path in ("import_scene.fbx", "export_scene.gltf"):
        module_name, op_name = path.split(".")
        operator = getattr(getattr(bpy.ops, module_name), op_name)
        props = operator.get_rna_type().properties
        names = sorted(prop.identifier for prop in props if prop.identifier != "rna_type")
        print(f"[PROBE] {path}: {len(names)} props")
        print("[PROBE] " + ", ".join(names))


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def import_fbx(path):
    # `use_image_search=False` keeps textures out of the scene; the GLB must stay white.
    bpy.ops.import_scene.fbx(
        filepath=path,
        global_scale=METERS,
        use_manual_orientation=False,
        use_custom_normals=False,
        use_image_search=False,
        ignore_leaf_bones=True,
        use_prepost_rot=True,
        use_anim=False,
    )


def normalise_units():
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = METERS
    scene.unit_settings.length_unit = "METERS"


def bake_transform():
    for obj in list(bpy.context.scene.objects):
        if obj.type in {"CAMERA", "LIGHT", "EMPTY"}:
            bpy.data.objects.remove(obj, do_unlink=True)
            continue
    for obj in bpy.context.scene.objects:
        obj.select_set(True)
    if bpy.context.selected_objects:
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)


def shade_by_angle():
    angle = SHARP_ANGLE_DEG * 3.141592653589793 / 180.0
    for obj in bpy.context.scene.objects:
        if obj.type != "MESH":
            continue
        if hasattr(obj.data, "shade_smooth_by_angle"):
            obj.data.shade_smooth_by_angle(angle=angle)
        elif hasattr(obj.data, "use_auto_smooth"):
            obj.data.use_auto_smooth = True
            obj.data.auto_smooth_angle = angle


def bounds_and_counts():
    from mathutils import Vector

    lo = Vector((float("inf"),) * 3)
    hi = Vector((float("-inf"),) * 3)
    triangles = 0
    materials = []
    for obj in bpy.context.scene.objects:
        if obj.type != "MESH":
            continue
        matrix = obj.matrix_world
        for corner in obj.bound_box:
            world = matrix @ Vector(corner)
            lo = Vector((min(lo[i], world[i]) for i in range(3)))
            hi = Vector((max(hi[i], world[i]) for i in range(3)))
        triangles += sum(len(poly.vertices) - 2 for poly in obj.data.polygons)
        for slot in obj.material_slots:
            if slot.material is not None and slot.material.name not in materials:
                materials.append(slot.material.name)
    extent = max((hi - lo), default=0.0) if triangles else 0.0
    return {
        "bounds": {"min": [round(v, 6) for v in lo], "max": [round(v, 6) for v in hi]},
        "triangles": triangles,
        "materials": materials,
        "maxExtent": float(extent),
    }


def export_glb(path):
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        export_materials="EXPORT",
        export_image_format="NONE",
        export_texcoords=True,
        export_normals=True,
        export_tangents=False,
        export_apply=True,
        use_selection=False,
        export_yup=True,
        export_animations=False,
        export_skins=False,
        export_morph=False,
        export_cameras=False,
        export_lights=False,
    )


def main():
    args = parse_args()
    if args.probe:
        probe()
        return 0
    if not args.src or not args.dst:
        print("[FAIL] 需要 --in 与 --out")
        return 2

    report = {"ok": False, "src": args.src, "dst": args.dst, "warnings": []}
    try:
        clear_scene()
        import_fbx(args.src)
        normalise_units()
        bake_transform()
        shade_by_angle()

        stats = bounds_and_counts()
        report.update(stats)
        if stats["maxExtent"] > MAX_EXTENT:
            report["warnings"].append(f"maxExtent {stats['maxExtent']:.1f} > {MAX_EXTENT}，需在 scale-overrides.json 登记乘数")
        export_glb(args.dst)
        report["ok"] = os.path.exists(args.dst)
    except Exception as error:  # noqa: BLE001 - report failures instead of crashing silently
        report["error"] = f"{type(error).__name__}: {error}"

    if args.report:
        os.makedirs(os.path.dirname(os.path.abspath(args.report)), exist_ok=True)
        with open(args.report, "w", encoding="utf-8") as handle:
            json.dump(report, handle, ensure_ascii=False, indent=2)
    print("[REPORT] " + json.dumps({k: report[k] for k in ("ok", "triangles") if k in report}, ensure_ascii=False))
    return 0 if report["ok"] else 1


if __name__ == "__main__":
    sys.exit(main())
