import os
import math
import bpy
import numpy as np
from mathutils import Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
REF_PNG = os.path.join(ROOT, "ArtSource", "Blender", "FossilQuest_UniqueRef.png")
BLEND_OUT = os.path.join(ROOT, "ArtSource", "Blender", "StartMenuLogo.blend")
FBX_OUT = os.path.join(ROOT, "Assets", "Models", "UI", "FossilQuestLogo3D.fbx")
SUBTITLE_OUT = os.path.join(ROOT, "Assets", "UI", "StartMenu", "StartMenu_Subtitle.png")


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_material(name, base_color, roughness):
    mat = bpy.data.materials.new(name=name)
    nodes = mat.node_tree.nodes if mat.node_tree else None
    if not nodes:
        mat.use_nodes = True
        nodes = mat.node_tree.nodes
    bsdf = nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (*base_color, 1.0)
        bsdf.inputs["Roughness"].default_value = roughness
        if "Specular IOR Level" in bsdf.inputs:
            bsdf.inputs["Specular IOR Level"].default_value = 0.28
    return mat


def bilinear_upscale(field, factor=2):
    h, w = field.shape
    nh, nw = h * factor, w * factor
    y = np.linspace(0, h - 1, nh)
    x = np.linspace(0, w - 1, nw)
    x0 = np.floor(x).astype(int)
    y0 = np.floor(y).astype(int)
    x1 = np.minimum(x0 + 1, w - 1)
    y1 = np.minimum(y0 + 1, h - 1)
    wx = (x - x0)[None, :]
    wy = (y - y0)[:, None]
    out = (
        field[y0[:, None], x0[None, :]] * (1 - wx) * (1 - wy)
        + field[y0[:, None], x1[None, :]] * wx * (1 - wy)
        + field[y1[:, None], x0[None, :]] * (1 - wx) * wy
        + field[y1[:, None], x1[None, :]] * wx * wy
    )
    return out


def marching_squares_contours(field, level=0.5):
    """Extract closed iso-contours at `level` from a 2D float array (padded with zeros)."""
    padded = np.pad(field, 2, mode="constant", constant_values=0.0)
    h, w = padded.shape

    def interp(v0, v1):
        dv = v1 - v0
        if abs(dv) < 1e-6:
            return 0.5
        return max(0.0, min(1.0, (level - v0) / dv))

    # Map quantized endpoint -> list of connected segments
    segments = []
    # Edge indices per cell (x, y) where (x, y) is bottom-left corner:
    # 0: bottom (x,y)-(x+1,y), 1: right (x+1,y)-(x+1,y+1), 2: top (x,y+1)-(x+1,y+1), 3: left (x,y)-(x,y+1)
    table = {
        1: [(3, 0)],
        2: [(0, 1)],
        3: [(3, 1)],
        4: [(1, 2)],
        5: [(3, 2), (0, 1)],
        6: [(0, 2)],
        7: [(3, 2)],
        8: [(2, 3)],
        9: [(2, 0)],
        10: [(0, 3), (1, 2)],
        11: [(1, 2)],
        12: [(1, 3)],
        13: [(0, 1)],
        14: [(3, 0)],
    }

    for y in range(h - 1):
        row0 = padded[y]
        row1 = padded[y + 1]
        for x in range(w - 1):
            v00 = row0[x]
            v10 = row0[x + 1]
            v11 = row1[x + 1]
            v01 = row1[x]
            idx = (1 if v00 >= level else 0) | (2 if v10 >= level else 0) | (4 if v11 >= level else 0) | (8 if v01 >= level else 0)
            if idx == 0 or idx == 15:
                continue

            pts = {
                0: (x + interp(v00, v10), float(y)),
                1: (float(x + 1), y + interp(v10, v11)),
                2: (x + interp(v01, v11), float(y + 1)),
                3: (float(x), y + interp(v00, v01)),
            }
            for e0, e1 in table[idx]:
                segments.append((pts[e0], pts[e1]))

    # Chain segments into closed loops
    def key(pt):
        return (round(pt[0], 3), round(pt[1], 3))

    adj = {}
    for a, b in segments:
        ka, kb = key(a), key(b)
        if ka == kb:
            continue
        adj.setdefault(ka, []).append((kb, b))
        adj.setdefault(kb, []).append((ka, a))

    visited_edges = set()
    loops = []
    for start_k in list(adj.keys()):
        for next_k, next_pt in adj[start_k]:
            ek = (min(start_k, next_k), max(start_k, next_k))
            if ek in visited_edges:
                continue
            loop = [start_k, next_pt]
            visited_edges.add(ek)
            curr = next_k
            prev = start_k
            while curr != start_k:
                found = False
                for cand_k, cand_pt in adj.get(curr, []):
                    if cand_k == prev and len(adj.get(curr, [])) > 1:
                        continue
                    cek = (min(curr, cand_k), max(curr, cand_k))
                    if cek in visited_edges:
                        continue
                    visited_edges.add(cek)
                    loop.append(cand_pt)
                    prev = curr
                    curr = cand_k
                    found = True
                    break
                if not found:
                    break
            if len(loop) >= 6:
                loops.append(loop)
    return loops


def rdp_closed(points, epsilon):
    """Ramer-Douglas-Peucker simplification for a closed polygon loop."""
    if len(points) < 6:
        return points

    # Find two farthest points to split the closed loop cleanly
    pts = np.array(points, dtype=np.float64)
    p0 = pts[0]
    dists = np.sum((pts - p0) ** 2, axis=1)
    idx_far = int(np.argmax(dists))
    if idx_far == 0 or idx_far == len(pts) - 1:
        idx_far = len(pts) // 2

    def rdp_open(arr, eps):
        if len(arr) <= 2:
            return arr
        a, b = arr[0], arr[-1]
        ab = b - a
        ab_len2 = np.dot(ab, ab)
        if ab_len2 < 1e-12:
            d = np.linalg.norm(arr - a, axis=1)
        else:
            t = np.clip(np.dot(arr - a, ab) / ab_len2, 0.0, 1.0)
            proj = a + t[:, None] * ab[None, :]
            d = np.linalg.norm(arr - proj, axis=1)
        max_i = int(np.argmax(d))
        if d[max_i] > eps:
            left = rdp_open(arr[: max_i + 1], eps)
            right = rdp_open(arr[max_i:], eps)
            return np.vstack([left[:-1], right])
        return np.vstack([a, b])

    part1 = rdp_open(pts[: idx_far + 1], epsilon)
    part2 = rdp_open(np.vstack([pts[idx_far:], pts[0:1]]), epsilon)
    merged = np.vstack([part1[:-1], part2[:-1]])
    return [tuple(p) for p in merged]


def polygon_area(pts):
    area = 0.0
    n = len(pts)
    for i in range(n):
        x0, y0 = pts[i]
        x1, y1 = pts[(i + 1) % n]
        area += x0 * y1 - x1 * y0
    return 0.5 * area


def build_word_from_loops(name, loops, target_width, y_offset, extrude, bevel, material):
    # Compute bounds of all loops
    xs = [p[0] for lp in loops for p in lp]
    ys = [p[1] for lp in loops for p in lp]
    min_x, max_x = min(xs), max(xs)
    min_y, max_y = min(ys), max(ys)
    cx = 0.5 * (min_x + max_x)
    cy = 0.5 * (min_y + max_y)
    scale = target_width / max(1e-4, (max_x - min_x))

    curve = bpy.data.curves.new(name=name + "_Curve", type="CURVE")
    curve.dimensions = "2D"
    curve.fill_mode = "BOTH"
    curve.extrude = extrude
    curve.bevel_depth = bevel
    curve.bevel_resolution = 3

    for lp in loops:
        if abs(polygon_area(lp)) < 12.0:
            continue
        spline = curve.splines.new("POLY")
        spline.points.add(len(lp) - 1)
        for i, (px, py) in enumerate(lp):
            spline.points[i].co = ((px - cx) * scale, (py - cy) * scale, 0.0, 1.0)
        spline.use_cyclic_u = True

    obj = bpy.data.objects.new(name, curve)
    bpy.context.collection.objects.link(obj)

    # Stand upright and rotate 180° around Z so after Unity FBX export (axis_forward=-Z, axis_up=Y)
    # the letters read left-to-right (-X to +X) and their front faces -Z directly toward the viewer.
    obj.rotation_euler = (math.radians(90.0), 0.0, math.radians(180.0))
    obj.location = (0.0, 0.0, y_offset)

    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.convert(target="MESH")
    obj = bpy.context.active_object

    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)

    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.remove_doubles(threshold=0.0005)
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")

    mesh = obj.data
    # Subtle carved sandstone micro-variation
    for v in mesh.vertices:
        p = v.co
        n1 = math.sin(p.x * 26.0 + p.z * 19.0) * math.cos(p.z * 31.0 - p.x * 15.0)
        n2 = math.sin(p.x * 57.0 - p.z * 43.0 + p.y * 37.0)
        v.co += v.normal * (0.0010 * (0.65 * n1 + 0.35 * n2))

    # Clean box-projected UVs for stone textures
    uv_layer = mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        n = poly.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop_idx in poly.loop_indices:
            co = mesh.vertices[mesh.loops[loop_idx].vertex_index].co
            if ay >= ax and ay >= az:
                uv = (co.x * 1.45, co.z * 1.45)
            elif ax >= ay and ax >= az:
                uv = (co.y * 1.45, co.z * 1.45)
            else:
                uv = (co.x * 1.45, co.y * 1.45)
            uv_layer.data[loop_idx].uv = uv

    for poly in mesh.polygons:
        poly.use_smooth = True

    edge_split = obj.modifiers.new(name="EdgeSplit", type="EDGE_SPLIT")
    edge_split.split_angle = math.radians(36.0)
    edge_split.use_edge_angle = True
    bpy.ops.object.modifier_apply(modifier=edge_split.name)

    mesh.materials.clear()
    mesh.materials.append(material)
    obj.select_set(False)
    return obj


def extract_unique_words():
    if not os.path.exists(REF_PNG):
        raise FileNotFoundError(f"Reference PNG missing: {REF_PNG}")

    img = bpy.data.images.load(REF_PNG)
    w, h = img.size[0], img.size[1]
    arr = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    # Luminance map (row 0 is bottom in Blender)
    lum = arr[:, :, 0] * 0.299 + arr[:, :, 1] * 0.587 + arr[:, :, 2] * 0.114
    # Normalize between background brown (~0.35) and sand text (~0.77)
    norm = np.clip((lum - 0.50) / 0.25, 0.0, 1.0)

    # Exclude top terracotta header strip (top 14 rows)
    top_cut = h - 14
    body = norm[:top_cut, :]
    row_active = (body > 0.5).sum(axis=1) > 4

    # Find contiguous non-empty horizontal text bands (bottom=subtitle, top=FOSSIL QUEST)
    bands = []
    in_band = False
    b_start = 0
    for y in range(len(row_active)):
        if row_active[y] and not in_band:
            in_band = True
            b_start = y
        elif not row_active[y] and in_band:
            in_band = False
            if y - b_start >= 10:
                bands.append((b_start, y))
    if in_band and len(row_active) - b_start >= 10:
        bands.append((b_start, len(row_active)))

    if not bands:
        raise RuntimeError("No text bands detected in reference PNG.")

    # Top-most band (highest y in Blender coordinates) is "FOSSIL QUEST"
    y0, y1 = bands[-1]
    pad_y = 2
    title_band = body[max(0, y0 - pad_y):min(top_cut, y1 + pad_y), :]
    print(f"[UNIQUE] Detected bands={bands}, using title band y={y0}..{y1}")

    # Export crisp high-res subtitle sprite from the bottom band ("Scava Identifica Esponi")
    if len(bands) >= 2:
        sy0, sy1 = bands[0]
        export_subtitle_sprite(body[max(0, sy0 - 3):min(top_cut, sy1 + 3), :])

    # Find widest empty vertical column gap near the center to split FOSSIL and QUEST
    col_energy = (title_band > 0.5).sum(axis=0)
    best_x = w // 2
    best_run = 0
    run_start = -1
    for x in range(int(w * 0.35), int(w * 0.70)):
        if col_energy[x] == 0:
            if run_start < 0:
                run_start = x
        else:
            if run_start >= 0:
                run_len = x - run_start
                if run_len > best_run:
                    best_run = run_len
                    best_x = run_start + run_len // 2
                run_start = -1

    fossil_field = bilinear_upscale(title_band[:, :best_x], factor=3)
    quest_field = bilinear_upscale(title_band[:, best_x:], factor=3)

    fossil_loops = [rdp_closed(lp, epsilon=1.65) for lp in marching_squares_contours(fossil_field, 0.5)]
    quest_loops = [rdp_closed(lp, epsilon=1.65) for lp in marching_squares_contours(quest_field, 0.5)]
    print(f"[UNIQUE] Split x={best_x} (gap={best_run}px) | loops FOSSIL={len(fossil_loops)} QUEST={len(quest_loops)}")
    return fossil_loops, quest_loops


def export_subtitle_sprite(sub_band):
    """Upscale the Canva subtitle band cleanly with smooth contour alpha and dark espresso outline for Passthrough legibility."""
    col_active = (sub_band > 0.35).sum(axis=0) > 0
    xs = np.where(col_active)[0]
    if len(xs) == 0:
        return
    x0 = max(0, int(xs[0]) - 4)
    x1 = min(sub_band.shape[1], int(xs[-1]) + 5)
    cropped = sub_band[:, x0:x1]

    up = bilinear_upscale(cropped, factor=3)
    # Pad for outline and soft shadow
    pad = 14
    up = np.pad(up, pad, mode="constant", constant_values=0.0)
    # Crisp anti-aliased fill alpha
    fill_a = np.clip((up - 0.42) / 0.16, 0.0, 1.0)

    # Smooth dilated espresso outline + subtle bottom shadow for Passthrough legibility
    h, w = fill_a.shape
    outline = np.zeros_like(fill_a)
    radius = 5
    for dy in range(-radius, radius + 1):
        for dx in range(-radius, radius + 1):
            dist = math.hypot(dx, dy)
            if dist > radius + 0.5:
                continue
            w_fall = max(0.0, min(1.0, (radius + 0.5 - dist) / 1.8))
            src_y0 = max(0, -dy)
            src_y1 = min(h, h - dy)
            src_x0 = max(0, -dx)
            src_x1 = min(w, w - dx)
            dst_y0 = max(0, dy)
            dst_y1 = min(h, h + dy)
            dst_x0 = max(0, dx)
            dst_x1 = min(w, w + dx)
            outline[dst_y0:dst_y1, dst_x0:dst_x1] = np.maximum(
                outline[dst_y0:dst_y1, dst_x0:dst_x1],
                fill_a[src_y0:src_y1, src_x0:src_x1] * w_fall,
            )

    # Shift shadow slightly downward (in Blender bottom-to-top coords, down = -y)
    shadow = np.zeros_like(outline)
    shift = 4
    shadow[:-shift, :] = outline[shift:, :] * 0.55
    bg_a = np.maximum(outline * 0.88, shadow)

    # Composite warm sand-cream (#ECD1A8) over deep espresso (#3E261C)
    fill_rgb = np.array([0.925, 0.820, 0.659], dtype=np.float32)
    out_rgb = np.array([0.243, 0.149, 0.110], dtype=np.float32)

    out_a = fill_a + bg_a * (1.0 - fill_a)
    safe_a = np.where(out_a > 1e-5, out_a, 1.0)
    rgba = np.zeros((h, w, 4), dtype=np.float32)
    for c in range(3):
        rgba[:, :, c] = (fill_rgb[c] * fill_a + out_rgb[c] * bg_a * (1.0 - fill_a)) / safe_a
    rgba[:, :, 3] = out_a

    os.makedirs(os.path.dirname(SUBTITLE_OUT), exist_ok=True)
    img = bpy.data.images.new("SubtitleExport", width=w, height=h, alpha=True)
    img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = SUBTITLE_OUT
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)
    print(f"[UNIQUE] Exported subtitle sprite: {SUBTITLE_OUT} ({w}x{h})")


def main():
    clear_scene()
    fossil_loops, quest_loops = extract_unique_words()

    # Exact sampled Canva brand colors: Warm Sand Bone (#E0BE97) & Warm Terracotta (#CA8461)
    mat_bone = make_material("MAT_Logo_Fossil_Bone", (0.880, 0.746, 0.595), 0.52)
    mat_terra = make_material("MAT_Logo_Quest_Terracotta", (0.792, 0.518, 0.380), 0.60)

    fossil_obj = build_word_from_loops(
        name="Logo_FOSSIL",
        loops=fossil_loops,
        target_width=0.92,
        y_offset=0.162,
        extrude=0.042,
        bevel=0.006,
        material=mat_bone,
    )

    quest_obj = build_word_from_loops(
        name="Logo_QUEST",
        loops=quest_loops,
        target_width=0.88,
        y_offset=-0.162,
        extrude=0.042,
        bevel=0.006,
        material=mat_terra,
    )

    for obj in (fossil_obj, quest_obj):
        bbox = [obj.matrix_world @ Vector(corner) for corner in obj.bound_box]
        mins = Vector((min(v.x for v in bbox), min(v.y for v in bbox), min(v.z for v in bbox)))
        maxs = Vector((max(v.x for v in bbox), max(v.y for v in bbox), max(v.z for v in bbox)))
        size = maxs - mins
        print(f"[LOGO] {obj.name}: min={tuple(round(c,3) for c in mins)} max={tuple(round(c,3) for c in maxs)} size={tuple(round(c,3) for c in size)} verts={len(obj.data.vertices)} tris={sum(len(p.vertices)-2 for p in obj.data.polygons)}")

    os.makedirs(os.path.dirname(BLEND_OUT), exist_ok=True)
    os.makedirs(os.path.dirname(FBX_OUT), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)

    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.export_scene.fbx(
        filepath=FBX_OUT,
        use_selection=True,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=True,
        axis_forward="-Z",
        axis_up="Y",
        mesh_smooth_type="FACE",
        use_mesh_modifiers=True,
        add_leaf_bones=False,
        path_mode="AUTO",
    )
    print(f"[LOGO] Saved blend: {BLEND_OUT}")
    print(f"[LOGO] Exported FBX: {FBX_OUT}")


if __name__ == "__main__":
    main()
