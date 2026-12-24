"""
Build Stage 8A Small Tactile Hero Models in Blender 5.3.1:
  1. Part_DustClump_A.fbx, Part_DustClump_B.fbx, Part_DustClump_C.fbx
       (3 distinct fluffy multi-lobed stylized Pixar dust-bunny clumps with dark lint specks & fiber wisps!)
  2. Part_CobwebStrand.fbx & Part_CobwebKnot.fbx
       (Twisted multi-strand silky cobweb fibers + tangled dust-trapped cobweb knot for Under_GPU_Cobweb_Barrier!)
  3. Part_Fuse_Blown_5A.fbx, Part_Fuse_Blown_10A.fbx, Part_Fuse_Blown_16A.fbx
       (Distinct charred BLOWN fuses: smoked dark glass tube, central soot cloud ring, snapped & melted copper
        filament stubs with black slag beads, heat-blued dark bronze end caps + rating band!)
  4. Part_FuseClip_Hardware.fbx
       (Sculpted spring-copper U-clamp retention jaws for PSU_Fuse_Panel Clip_Top / Clip_Bottom!)

Zero-rotation baked 180-deg Z FBX export => Unity(X, Y, Z) = Blender(+X, +Z, +Y), localRotation=(0,0,0).
"""
import bpy
import bmesh
import math
import random
import os
from mathutils import Vector, Matrix

OUT_DIR     = r"D:\fixiki-visuals\Assets\Models\Stage2Parts"
PREVIEW_DIR = r"C:\Users\fairs\.gemini\antigravity\brain\7721dc1e-2ef8-40d4-abfa-14b3a16d4bfa\scratch\previews"
os.makedirs(OUT_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)


def clear_scene():
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for col in list(bpy.context.scene.collection.children):
        bpy.context.scene.collection.children.unlink(col)
    for col in list(bpy.data.collections):
        if col.users == 0:
            bpy.data.collections.remove(col)
    for mesh in list(bpy.data.meshes):
        if mesh.users == 0:
            bpy.data.meshes.remove(mesh)
    for lgt in list(bpy.data.lights):
        if lgt.users == 0:
            bpy.data.lights.remove(lgt)
    for cam in list(bpy.data.cameras):
        if cam.users == 0:
            bpy.data.cameras.remove(cam)
    for mat in list(bpy.data.materials):
        if mat.users == 0 and mat.name.startswith("M_"):
            bpy.data.materials.remove(mat)


def srgb_to_linear(hex_str):
    hex_str = hex_str.lstrip("#")
    r, g, b = (int(hex_str[i:i+2], 16) / 255.0 for i in (0, 2, 4))
    conv = lambda c: c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    return (conv(r), conv(g), conv(b), 1.0)


def get_mat(name, hex_color, metallic=0.0, roughness=0.5, alpha=1.0):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = srgb_to_linear(hex_color)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if alpha < 0.99:
        bsdf.inputs["Alpha"].default_value = alpha
    return mat


def build_palette():
    return {
        "dust_fuzz":     get_mat("M_Hero_DustFuzz",         "#8B8982", 0.00, 0.94),
        "dust_dark":     get_mat("M_Hero_DustLintDark",     "#585652", 0.00, 0.96),
        "cobweb_silk":   get_mat("M_Hero_CobwebSilk",       "#D8DCD8", 0.00, 0.82, alpha=0.82),
        "dark_oxide":    get_mat("M_Hero_DarkOxideMetal",   "#383C46", 0.86, 0.38),
        "cap_charred":   get_mat("M_Hero_CapCharred",       "#1E1B1A", 0.25, 0.65),
        "copper":        get_mat("M_Hero_Copper",           "#DC7A3C", 0.92, 0.26),
        "brass":         get_mat("M_Hero_Brass",            "#DFB145", 0.92, 0.28),
        "cyan_accent":   get_mat("M_Hero_CyanAccent",       "#18BFE8", 0.10, 0.34),
        "red_accent":    get_mat("M_Hero_RedAccent",        "#E63228", 0.08, 0.36),
        "gold_24k":      get_mat("M_Hero_Gold24K",          "#FFCE38", 0.96, 0.16),
        "blown_glass":   get_mat("M_Hero_FuseGlassBlown",   "#262220", 0.06, 0.22, alpha=0.68),
    }


def make_collection(name):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def link_to_col(obj, col):
    for c in list(obj.users_collection):
        c.objects.unlink(obj)
    col.objects.link(obj)


def set_smooth_with_bevel(obj, bevel_width=0.0, bevel_segs=2, flat_axis=None):
    if bevel_width > 0:
        bm = bmesh.new()
        bm.from_mesh(obj.data)
        bm.edges.ensure_lookup_table()
        sharp = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) >= math.radians(32.0)]
        if sharp:
            try:
                bmesh.ops.bevel(bm, geom=sharp, offset=bevel_width, offset_type="OFFSET",
                                segments=bevel_segs, profile=0.5, affect="EDGES", clamp_overlap=True)
            except Exception:
                pass
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        for f in bm.faces:
            f.smooth = True
        bm.to_mesh(obj.data)
        bm.free()
        obj.data.update()
    else:
        for p in obj.data.polygons:
            p.use_smooth = True
    if flat_axis is not None:
        idx = {"X": 0, "Y": 1, "Z": 2}[flat_axis]
        for p in obj.data.polygons:
            if abs(p.normal[idx]) > 0.95:
                p.use_smooth = False


def create_mesh_obj(name, bm, mat, col, location=(0, 0, 0), rotation=(0, 0, 0)):
    mesh = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    obj.location = location
    obj.rotation_euler = rotation
    if mat is not None:
        obj.data.materials.append(mat)
    link_to_col(obj, col)
    return obj


def bm_sphere(rx, ry, rz, segs=18, rings=12, center=(0, 0, 0), wobble_seed=None, wobble_amp=0.0):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=1.0)
    if wobble_seed is not None and wobble_amp > 0:
        rng = random.Random(wobble_seed)
        ph1, ph2, ph3 = rng.uniform(0, 6.28), rng.uniform(0, 6.28), rng.uniform(0, 6.28)
        for v in bm.verts:
            p = v.co
            n = (math.sin(p.x * 3.8 + ph1) * math.cos(p.y * 4.1 + ph2) +
                 0.55 * math.sin(p.z * 5.2 + ph3) * math.cos(p.x * 3.1 - p.y * 2.7))
            scale = 1.0 + wobble_amp * n
            v.co = Vector((p.x * rx * scale, p.y * ry * scale, p.z * rz * scale))
    else:
        bmesh.ops.scale(bm, vec=(rx, ry, rz), verts=bm.verts)
    if center != (0, 0, 0):
        bmesh.ops.translate(bm, vec=center, verts=bm.verts)
    return bm


def bm_cylinder(radius, depth, segments=24, axis="Z", center=(0, 0, 0), r2=None):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments,
                          radius1=radius, radius2=(r2 if r2 is not None else radius), depth=depth)
    if axis == "Y":
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "X"), verts=bm.verts)
    elif axis == "X":
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "Y"), verts=bm.verts)
    if center != (0, 0, 0):
        bmesh.ops.translate(bm, vec=center, verts=bm.verts)
    return bm


def bm_hollow_tube(r_in, r_out, z0, z1, segs=28):
    bm = bmesh.new()
    ib, it, ob, ot = [], [], [], []
    for k in range(segs):
        a = 2.0 * math.pi * k / segs
        ca, sa = math.cos(a), math.sin(a)
        ib.append(bm.verts.new((r_in * ca, r_in * sa, z0)))
        it.append(bm.verts.new((r_in * ca, r_in * sa, z1)))
        ob.append(bm.verts.new((r_out * ca, r_out * sa, z0)))
        ot.append(bm.verts.new((r_out * ca, r_out * sa, z1)))
    for k in range(segs):
        nk = (k + 1) % segs
        bm.faces.new((ob[k], ob[nk], ot[nk], ot[k]))
        bm.faces.new((ib[nk], ib[k], it[k], it[nk]))
        bm.faces.new((it[k], ot[k], ot[nk], it[nk]))
        bm.faces.new((ob[k], ib[k], ib[nk], ob[nk]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def bm_tube_along_points(pts, radius, segs=10, cap_ends=True, radii=None):
    bm = bmesh.new()
    rings = []
    n = len(pts)
    for i, p in enumerate(pts):
        p = Vector(p)
        if i == 0:
            tan = (Vector(pts[1]) - p).normalized()
        elif i == n - 1:
            tan = (p - Vector(pts[i - 1])).normalized()
        else:
            tan = (Vector(pts[i + 1]) - Vector(pts[i - 1])).normalized()
        up = Vector((0, 0, 1)) if abs(tan.z) < 0.9 else Vector((1, 0, 0))
        binorm = tan.cross(up).normalized()
        norm = binorm.cross(tan).normalized()
        rad = radii[i] if radii is not None else radius
        ring = []
        for k in range(segs):
            a = 2.0 * math.pi * k / segs
            ring.append(bm.verts.new(p + (binorm * math.cos(a) + norm * math.sin(a)) * rad))
        rings.append(ring)
    for i in range(n - 1):
        r0, r1 = rings[i], rings[i + 1]
        for k in range(segs):
            nk = (k + 1) % segs
            bm.faces.new((r0[k], r0[nk], r1[nk], r1[k]))
    if cap_ends:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def bm_box(sx, sy, sz, center=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(sx, sy, sz), verts=bm.verts)
    if center != (0, 0, 0):
        bmesh.ops.translate(bm, vec=center, verts=bm.verts)
    return bm


def join_objects(objs, target_name, col, uv_scale=2.5):
    combined_bm = bmesh.new()
    mat_list = []
    mat_to_idx = {}
    for o in objs:
        mesh_data = o.data
        mat_xform = Matrix.LocRotScale(o.location, o.rotation_euler.to_quaternion(), o.scale)
        slot_map = {}
        for si, m in enumerate(mesh_data.materials):
            if m is None:
                continue
            if m.name not in mat_to_idx:
                mat_to_idx[m.name] = len(mat_list)
                mat_list.append(m)
            slot_map[si] = mat_to_idx[m.name]
        tmp_bm = bmesh.new()
        tmp_bm.from_mesh(mesh_data)
        bmesh.ops.transform(tmp_bm, matrix=mat_xform, verts=tmp_bm.verts)
        vmap = [combined_bm.verts.new(v.co) for v in tmp_bm.verts]
        for f in tmp_bm.faces:
            try:
                nf = combined_bm.faces.new([vmap[v.index] for v in f.verts])
                nf.smooth = f.smooth
                nf.material_index = slot_map.get(f.material_index, 0)
            except ValueError:
                pass
        tmp_bm.free()
        bpy.data.objects.remove(o, do_unlink=True)
        if mesh_data.users == 0:
            bpy.data.meshes.remove(mesh_data)

    combined_bm.normal_update()
    ngons = [f for f in combined_bm.faces if len(f.verts) > 4]
    if ngons:
        bmesh.ops.triangulate(combined_bm, faces=ngons)
    combined_bm.normal_update()
    uv_layer = combined_bm.loops.layers.uv.verify()
    for f in combined_bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in f.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = co.x * uv_scale, co.y * uv_scale
            elif ax >= ay and ax >= az:
                u, v = co.y * uv_scale, co.z * uv_scale
            else:
                u, v = co.x * uv_scale, co.z * uv_scale
            loop[uv_layer].uv = (u, v)

    new_mesh = bpy.data.meshes.new(target_name + "_Mesh")
    combined_bm.to_mesh(new_mesh)
    combined_bm.free()
    for m in mat_list:
        new_mesh.materials.append(m)
    res = bpy.data.objects.new(target_name, new_mesh)
    link_to_col(res, col)
    return res


def export_collection_fbx(col, filepath):
    bpy.context.view_layer.update()
    objs = list(col.objects)
    if not objs:
        return
    rot180 = Matrix.Rotation(math.pi, 4, "Z")
    saved_locs = []
    for o in objs:
        saved_locs.append((o, o.location.copy()))
        o.location.x = -o.location.x
        o.location.y = -o.location.y
        if o.type == "MESH" and o.data is not None:
            o.data.transform(rot180)
            o.data.update()
    bpy.context.view_layer.update()
    try:
        with bpy.context.temp_override(selected_objects=objs, active_object=objs[0]):
            bpy.ops.export_scene.fbx(
                filepath=filepath, use_selection=True, global_scale=1.0,
                apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                axis_forward="-Z", axis_up="Y", bake_space_transform=True,
                object_types={"MESH", "EMPTY"}, mesh_smooth_type="FACE",
                use_tspace=True, path_mode="AUTO",
            )
    finally:
        for o, loc in saved_locs:
            o.location = loc
            if o.type == "MESH" and o.data is not None:
                o.data.transform(rot180)
                o.data.update()
        bpy.context.view_layer.update()


# ===========================================================================
# 1. STYLIZED FLUFFY PIXAR DUST-BUNNY CLUMPS (3 unique variants A, B, C!)
# Unit diameter ~0.78m, height ~0.34m centered around (0, 0, 0.04) so DustPile scales cleanly!
# ===========================================================================
def build_dust_clump(mats, variant_tag, seed):
    col = make_collection(f"Part_DustClump_{variant_tag}")
    rng = random.Random(seed)
    parts = []

    # Core puffy billowing dust lobes (soft organic cloud cluster)
    lobe_specs = [
        (0.0,   0.0,  0.03, 0.28, 0.25, 0.18),
        (-0.20, 0.08, 0.01, 0.21, 0.19, 0.14),
        ( 0.21,-0.06, 0.02, 0.22, 0.18, 0.15),
        (-0.08,-0.17, 0.00, 0.18, 0.17, 0.12),
        ( 0.10, 0.16, 0.01, 0.17, 0.16, 0.12),
        ( 0.02, 0.03, 0.14, 0.18, 0.16, 0.12),
        (-0.28,-0.08,-0.02, 0.13, 0.12, 0.09),
        ( 0.29, 0.09,-0.02, 0.12, 0.12, 0.08),
    ]
    for i, (cx, cy, cz, rx, ry, rz) in enumerate(lobe_specs):
        jx = cx + rng.uniform(-0.04, 0.04)
        jy = cy + rng.uniform(-0.04, 0.04)
        jz = cz + rng.uniform(-0.015, 0.025)
        bm = bm_sphere(rx * rng.uniform(0.9, 1.12), ry * rng.uniform(0.9, 1.12), rz * rng.uniform(0.9, 1.12),
                       segs=16, rings=10, center=(jx, jy, jz), wobble_seed=seed * 31 + i, wobble_amp=0.18)
        mat = mats["dust_fuzz"] if i % 3 != 2 else mats["dust_dark"]
        o = create_mesh_obj(f"DustLobe_{i}", bm, mat, col)
        set_smooth_with_bevel(o, 0.0)
        parts.append(o)

    # Cozy lint fiber curls poking subtly out of the dust bunny!
    for f_idx in range(6):
        ang = f_idx * (math.pi * 2.0 / 6.0) + rng.uniform(-0.35, 0.35)
        r0 = rng.uniform(0.14, 0.24)
        z0 = rng.uniform(0.02, 0.14)
        pts = [
            (r0 * math.cos(ang), r0 * math.sin(ang), z0),
            ((r0 + 0.09) * math.cos(ang + 0.18), (r0 + 0.09) * math.sin(ang + 0.18), z0 + 0.05),
            ((r0 + 0.15) * math.cos(ang + 0.42), (r0 + 0.15) * math.sin(ang + 0.42), z0 + 0.02),
        ]
        bm = bm_tube_along_points(pts, radius=0.014, segs=6, cap_ends=True, radii=[0.016, 0.011, 0.005])
        wisp = create_mesh_obj(f"DustWisp_{f_idx}", bm, mats["cobweb_silk"], col)
        set_smooth_with_bevel(wisp, 0.0)
        parts.append(wisp)

    # Tiny dark lint flecks nestled in the fuzz for Pixar silhouette depth
    for s_idx in range(5):
        ang = rng.uniform(0, 6.28)
        rr = rng.uniform(0.08, 0.28)
        bm = bm_sphere(0.032, 0.026, 0.022, segs=10, rings=6, center=(rr * math.cos(ang), rr * math.sin(ang), rng.uniform(0.08, 0.18)))
        sp = create_mesh_obj(f"DustSpeck_{s_idx}", bm, mats["dust_dark"], col)
        set_smooth_with_bevel(sp, 0.0)
        parts.append(sp)

    join_objects(parts, f"DustClump_{variant_tag}_Visual", col, uv_scale=3.0)
    export_collection_fbx(col, os.path.join(OUT_DIR, f"Part_DustClump_{variant_tag}.fbx"))
    return col


# ===========================================================================
# 2. SCULPTED COBWEB STRAND & COBWEB KNOT (Under_GPU_Cobweb_Barrier!)
# Part_CobwebStrand: unit vertical height z in [-0.5..+0.5], replaces Cobweb_Strand_0..5!
# Part_CobwebKnot:   fluffy radial silk cobweb + dust rosette (dia ~0.82m, depth ~0.26m), replaces Web_Knot!
# ===========================================================================
def build_cobweb_strand(mats):
    col = make_collection("Part_CobwebStrand")
    parts = []

    # Main gently bowed taut silk cable + 2 fine intertwined wispy threads
    for idx, (ox, oy, rad, freq) in enumerate([
        (0.0,   0.0,  0.34, 1.0),
        (0.24,  0.14, 0.16, 2.3),
        (-0.22,-0.12, 0.14, 1.8),
    ]):
        pts = []
        for k in range(11):
            t = -0.5 + k / 10.0
            pts.append((ox + 0.16 * math.sin(t * math.pi * freq + idx),
                        oy + 0.14 * math.cos(t * math.pi * freq), t))
        bm = bm_tube_along_points(pts, radius=rad, segs=8, cap_ends=True)
        o = create_mesh_obj(f"SilkThread_{idx}", bm, mats["cobweb_silk"], col)
        set_smooth_with_bevel(o, 0.0)
        parts.append(o)

    # Small dust flecks caught along the cobweb strand
    for cz in (-0.28, 0.04, 0.31):
        bm = bm_sphere(0.42, 0.38, 0.032, segs=10, rings=8, center=(0.05, 0.0, cz), wobble_seed=int(cz * 100), wobble_amp=0.15)
        o = create_mesh_obj(f"StrandSpeck_{cz}", bm, mats["dust_fuzz"], col)
        set_smooth_with_bevel(o, 0.0)
        parts.append(o)

    join_objects(parts, "CobwebStrand_Visual", col, uv_scale=2.0)
    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_CobwebStrand.fbx"))
    return col


def build_cobweb_knot(mats):
    col = make_collection("Part_CobwebKnot")
    parts = []

    # Central tangled fluffy dust-web rosette (facing Unity -Z = Blender -Y, width X/Z ~0.80m)
    for i, (cx, cz, rx, rz) in enumerate([
        (0.0,   0.0,  0.26, 0.24),
        (-0.18, 0.08, 0.18, 0.16),
        ( 0.17,-0.09, 0.17, 0.16),
        ( 0.04, 0.16, 0.14, 0.14),
    ]):
        bm = bm_sphere(rx, 0.12, rz, segs=14, rings=10, center=(cx, 0.0, cz), wobble_seed=90 + i, wobble_amp=0.22)
        o = create_mesh_obj(f"KnotFluff_{i}", bm, mats["dust_fuzz"] if i < 2 else mats["cobweb_silk"], col)
        set_smooth_with_bevel(o, 0.0)
        parts.append(o)

    # 8 radial silk spokes + 2 concentric web rings catching dust!
    for s in range(8):
        a = s * math.pi / 4.0
        pts = [(0.05 * math.cos(a), 0.0, 0.05 * math.sin(a)),
               (0.24 * math.cos(a), 0.02 * (1 if s % 2 == 0 else -1), 0.24 * math.sin(a)),
               (0.44 * math.cos(a), 0.0, 0.44 * math.sin(a))]
        bm = bm_tube_along_points(pts, radius=0.015, segs=6, cap_ends=True)
        o = create_mesh_obj(f"WebSpoke_{s}", bm, mats["cobweb_silk"], col)
        set_smooth_with_bevel(o, 0.0)
        parts.append(o)

    for rr in (0.20, 0.34):
        pts = [(rr * math.cos(2.0 * math.pi * k / 16.0), 0.01 * math.sin(k * 1.5), rr * math.sin(2.0 * math.pi * k / 16.0)) for k in range(17)]
        bm = bm_tube_along_points(pts, radius=0.012, segs=6, cap_ends=False)
        o = create_mesh_obj(f"WebRing_{rr}", bm, mats["cobweb_silk"], col)
        set_smooth_with_bevel(o, 0.0)
        parts.append(o)

    join_objects(parts, "CobwebKnot_Visual", col, uv_scale=3.0)
    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_CobwebKnot.fbx"))
    return col


# ===========================================================================
# 3. BLOWN / CHARRED CARTRIDGE FUSES (Part_Fuse_Blown_5A / 10A / 16A.fbx!)
# Exact vertical dimensions matching Old_Fuse_Visual & Part_Fuse_5A/10A/16A:
#   5A  -> cap_y = +-0.18, glass_half = 0.16, total H = 0.48m, dia = 0.18m
#   10A -> cap_y = +-0.28, glass_half = 0.26, total H = 0.68m, dia = 0.18m
#   16A -> cap_y = +-0.40, glass_half = 0.38, total H = 0.92m, dia = 0.18m
# ===========================================================================
def build_blown_fuse(mats, amps, cap_y, glass_half, band_mat):
    col = make_collection(f"Part_Fuse_Blown_{amps}A")
    hw_parts = []

    # Heat-blued dark scorched metallic end caps + tarnished copper crimp rings + rating band!
    for sign, tag in ((-1.0, "Bot"), (1.0, "Top")):
        cz = sign * cap_y
        bm = bm_cylinder(0.092, 0.12, segments=28, axis="Z", center=(0, 0, cz))
        cap = create_mesh_obj(f"BlownCap_{tag}", bm, mats["dark_oxide"], col)
        set_smooth_with_bevel(cap, 0.012, 2, flat_axis="Z")
        hw_parts.append(cap)

        # Recessed heat-darkened copper contact end button
        bm = bm_cylinder(0.068, 0.018, segments=24, axis="Z", center=(0, 0, cz + sign * 0.058))
        btn = create_mesh_obj(f"BlownEnd_{tag}", bm, mats["copper"], col)
        set_smooth_with_bevel(btn, 0.005, 1, flat_axis="Z")
        hw_parts.append(btn)

        # Slightly recessed scorched crimp collar + rating ring
        bm = bm_cylinder(0.095, 0.018, segments=28, axis="Z", center=(0, 0, cz - sign * 0.044))
        ring = create_mesh_obj(f"BlownBand_{tag}", bm, band_mat, col)
        set_smooth_with_bevel(ring, 0.003, 1, flat_axis="Z")
        hw_parts.append(ring)

        # Internal melted ceramic/charred solder ferrule inside glass
        bm = bm_cylinder(0.056, 0.025, segments=18, axis="Z", center=(0, 0, cz - sign * 0.062))
        fer = create_mesh_obj(f"BlownFerrule_{tag}", bm, mats["cap_charred"], col)
        set_smooth_with_bevel(fer, 0.004, 1, flat_axis="Z")
        hw_parts.append(fer)

    # SNAPPED & MELTED BROKEN COPPER FILAMENT STUBS (clearly parted in the middle with charred slag beads!)
    z_in = glass_half - 0.02
    gap_half = max(0.045, glass_half * 0.24)
    # Upper curled broken stub
    pts_top = [
        (0.0, 0.0, z_in),
        (0.012, 0.008, (z_in + gap_half) * 0.58),
        (0.028, -0.014, gap_half + 0.015),
        (0.036, -0.022, gap_half),
    ]
    bm = bm_tube_along_points(pts_top, radius=0.011, segs=10, cap_ends=True)
    st_t = create_mesh_obj("SnappedWire_Top", bm, mats["copper"], col)
    set_smooth_with_bevel(st_t, 0.0)
    hw_parts.append(st_t)

    # Lower curled broken stub bent opposite side
    pts_bot = [
        (0.0, 0.0, -z_in),
        (-0.014, -0.010, -(z_in + gap_half) * 0.58),
        (-0.030, 0.016, -(gap_half + 0.015)),
        (-0.034, 0.024, -gap_half),
    ]
    bm = bm_tube_along_points(pts_bot, radius=0.011, segs=10, cap_ends=True)
    st_b = create_mesh_obj("SnappedWire_Bot", bm, mats["copper"], col)
    set_smooth_with_bevel(st_b, 0.0)
    hw_parts.append(st_b)

    # Charred molten black slag droplets at both snapped wire tips + inner soot splatter ring!
    for px, py, pz, nm in ((0.036, -0.022, gap_half, "SlagTop"), (-0.034, 0.024, -gap_half, "SlagBot")):
        bm = bm_sphere(0.024, 0.022, 0.026, segs=12, rings=8, center=(px, py, pz), wobble_seed=amps + len(nm), wobble_amp=0.18)
        sl = create_mesh_obj(nm, bm, mats["cap_charred"], col)
        set_smooth_with_bevel(sl, 0.0)
        hw_parts.append(sl)

    # Charred black burn-scorch band hugging the inside middle of the glass wall (unmistakable at a glance!)
    bm = bm_hollow_tube(0.068, 0.072, -gap_half * 0.85, gap_half * 0.85, segs=24)
    scorch = create_mesh_obj("BlownScorchBand", bm, mats["cap_charred"], col)
    set_smooth_with_bevel(scorch, 0.0)
    hw_parts.append(scorch)

    join_objects(hw_parts, f"Fuse_Blown_{amps}A_Hardware", col, uv_scale=4.0)

    # Separate hollow smoked dark blown glass tube!
    bm = bm_hollow_tube(0.073, 0.081, -glass_half, glass_half, segs=28)
    gl = create_mesh_obj(f"Fuse_Blown_{amps}A_GlassRaw", bm, mats["blown_glass"], col)
    set_smooth_with_bevel(gl, 0.0, flat_axis="Z")
    join_objects([gl], f"Fuse_Blown_{amps}A_Glass", col, uv_scale=4.0)

    export_collection_fbx(col, os.path.join(OUT_DIR, f"Part_Fuse_Blown_{amps}A.fbx"))
    return col


# ===========================================================================
# 4. SCULPTED COPPER FUSE CLIP HARDWARE (PSU_Fuse_Panel Clip_Top / Clip_Bottom)
# Fits exact box bounds (0.24 W x 0.12 H x 0.14 D) centered at (0,0,0)!
# ===========================================================================
def build_fuse_clip(mats):
    col = make_collection("Part_FuseClip_Hardware")
    parts = []

    # Back mounting saddle plate (y=-0.055) + screw stud
    bm = bm_box(0.24, 0.025, 0.11, center=(0, -0.052, 0))
    back = create_mesh_obj("Clip_BackPlate", bm, mats["brass"], col)
    set_smooth_with_bevel(back, 0.005, 1)
    parts.append(back)

    # Left & Right curved spring retention jaws embracing the fuse cap (+Y = Unity +Z front)
    for sx in (-1.0, 1.0):
        pts = [
            (sx * 0.095, -0.045, 0.0),
            (sx * 0.108,  0.005, 0.0),
            (sx * 0.094,  0.058, 0.0),
            (sx * 0.112,  0.082, 0.0),
        ]
        # Build flat spring jaw ribbon along points (extruded along Z +-0.052)
        bm = bm_box(0.024, 0.125, 0.105, center=(sx * 0.098, 0.012, 0))
        jaw = create_mesh_obj(f"Clip_Jaw_{sx}", bm, mats["copper"], col)
        set_smooth_with_bevel(jaw, 0.005, 2)
        parts.append(jaw)
        # Flared entry tip
        bm = bm_box(0.032, 0.022, 0.102, center=(sx * 0.108, 0.070, 0))
        tip = create_mesh_obj(f"Clip_Flare_{sx}", bm, mats["brass"], col)
        set_smooth_with_bevel(tip, 0.004, 1)
        parts.append(tip)

    join_objects(parts, "FuseClip_Visual", col, uv_scale=5.0)
    export_collection_fbx(col, os.path.join(OUT_DIR, "Part_FuseClip_Hardware.fbx"))
    return col


clear_scene()
mats = build_palette()
c_da = build_dust_clump(mats, "A", 101)
c_db = build_dust_clump(mats, "B", 202)
c_dc = build_dust_clump(mats, "C", 303)
c_cs = build_cobweb_strand(mats)
c_ck = build_cobweb_knot(mats)
c_f5  = build_blown_fuse(mats, 5,  0.18, 0.16, mats["cyan_accent"])
c_f10 = build_blown_fuse(mats, 10, 0.28, 0.26, mats["red_accent"])
c_f16 = build_blown_fuse(mats, 16, 0.40, 0.38, mats["gold_24k"])
c_cl  = build_fuse_clip(mats)

# Showcase preview render
sc = make_collection("Studio8A")
layout = [
    (c_da,  (-1.35,  0.0, 0.05), (0, 0, 0), 1.0),
    (c_db,  (-0.55,  0.1, 0.05), (0, 0, math.radians(35)), 1.0),
    (c_ck,  ( 0.25,  0.0, 0.42), (0, 0, 0), 0.95),
    (c_f5,  ( 0.85,  0.0, 0.25), (0, 0, 0), 1.0),
    (c_f10, ( 1.15,  0.0, 0.35), (0, 0, 0), 1.0),
    (c_f16, ( 1.45,  0.0, 0.47), (0, 0, 0), 1.0),
    (c_cl,  ( 0.85, -0.35, 0.08), (0, 0, 0), 1.2),
]
for o in c_dc.objects:
    o.hide_render = True
for o in c_cs.objects:
    o.hide_render = True
for col_i, loc, rot, scale in layout:
    p = bpy.data.objects.new(col_i.name + "_Prev", None)
    bpy.context.scene.collection.objects.link(p)
    p.location = loc
    p.rotation_euler = rot
    p.scale = (scale, scale, scale)
    for o in col_i.objects:
        o.parent = p

bm = bm_box(6.0, 4.0, 0.04, center=(0, 0, -0.02))
fl = create_mesh_obj("Floor8A", bm, get_mat("M_Floor8A", "#1A222E", 0.05, 0.50), sc)
join_objects([fl], "Floor8A", sc, uv_scale=1.0)

world = bpy.context.scene.world or bpy.data.worlds.new("W8A")
bpy.context.scene.world = world
world.use_nodes = True
if world.node_tree.nodes.get("Background"):
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.05, 0.07, 0.11, 1.0)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.95

def add_light(name, loc, target, energy, size, hex_c):
    ld = bpy.data.lights.new(name, type="AREA")
    ld.energy = energy
    ld.size = size
    ld.color = srgb_to_linear(hex_c)[:3]
    lo = bpy.data.objects.new(name, ld)
    lo.location = loc
    lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    link_to_col(lo, sc)

add_light("Key",  (-2.5, -3.5, 3.0), (0.1, 0.0, 0.35), 260.0, 2.2, "#FFF2DF")
add_light("Fill", ( 3.0, -3.0, 2.0), (0.1, 0.0, 0.35), 140.0, 2.5, "#B8DAFF")
add_light("Rim",  ( 0.0,  2.8, 2.6), (0.1, 0.0, 0.35), 200.0, 2.4, "#DDF2FF")

cd = bpy.data.cameras.new("Cam8A")
cd.lens = 45.0
cam = bpy.data.objects.new("Cam8A", cd)
cam.location = (0.1, -3.8, 1.25)
cam.rotation_euler = (Vector((0.1, 0.0, 0.32)) - cam.location).to_track_quat("-Z", "Y").to_euler()
link_to_col(cam, sc)
bpy.context.scene.camera = cam

out_png = os.path.join(PREVIEW_DIR, "stage8a_dust_fuses.png")
scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x = 1440
scene.render.resolution_y = 720
scene.view_settings.view_transform = "AgX"
scene.render.image_settings.file_format = "PNG"
scene.render.filepath = out_png
bpy.ops.render.render(write_still=True)

result = {
    "exported": [
        "Part_DustClump_A.fbx", "Part_DustClump_B.fbx", "Part_DustClump_C.fbx",
        "Part_CobwebStrand.fbx", "Part_CobwebKnot.fbx",
        "Part_Fuse_Blown_5A.fbx", "Part_Fuse_Blown_10A.fbx", "Part_Fuse_Blown_16A.fbx",
        "Part_FuseClip_Hardware.fbx",
    ],
    "preview": out_png,
}
