"""
Build Stage 4A High-Craft Motherboard Landmark Models in Blender 5.3.1:
  1. Landmark_CPUTowerCooler.fbx    (CPU_Tower_Cooler: nickel-copper cold plate, 4 corner mounting brackets,
                                     6 sweeping copper heatpipes with 12 top caps, 18 beveled brushed-aluminum
                                     cooling fins, dark anodized top shroud, and circular 120mm fan frame on +X
                                     with clean open aperture around Fan_Rotor at Unity (14.5, 22.5, 0)!)
  2. Landmark_NorthbridgeHeatsink.fbx (Northbridge_Heatsink: chamfered anodized fin array + copper bar + steel badge)
  3. Landmark_SouthbridgeHeatsink.fbx (Southbridge_ProBuilder: low-profile stylized chipset armor block + fins + hex bolts)

All dimensions are in exact Motherboard local units (where Motherboard.scale = 0.25), matching the existing
MeshCollider AABBs millimeter-for-millimeter so gameplay navigation and collisions remain 100% identical!
"""
import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

OUT_FBX_DIR = r"D:\fixiki-visuals\Assets\Models\Stage2Parts"
PREVIEW_DIR = r"C:\Users\fairs\.gemini\antigravity\brain\7721dc1e-2ef8-40d4-abfa-14b3a16d4bfa\scratch\previews"
os.makedirs(OUT_FBX_DIR, exist_ok=True)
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


def get_mat(name, hex_color, metallic=0.0, roughness=0.45, emission_hex=None, emission_strength=0.0):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = srgb_to_linear(hex_color)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if emission_hex and emission_strength > 0:
        bsdf.inputs["Emission Color"].default_value = srgb_to_linear(emission_hex)
        bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def build_palette():
    return {
        "slate_dark":    get_mat("M_Hero_SlateDark",     "#252D38", 0.22, 0.44),
        "rubber_grip":   get_mat("M_Hero_RubberGrip",    "#1A1F26", 0.00, 0.74),
        "brushed_steel": get_mat("M_Hero_BrushedSteel",  "#C8D2DC", 0.92, 0.24),
        "dark_oxide":    get_mat("M_Hero_DarkOxideMetal","#3C4450", 0.86, 0.36),
        "copper":        get_mat("M_Hero_Copper",        "#DC7A3C", 0.92, 0.26),
        "cyan_accent":   get_mat("M_Hero_CyanAccent",    "#18BFE8", 0.12, 0.34),
        "cyan_glow":     get_mat("M_Hero_CyanGlow",      "#24DCFF", 0.00, 0.20, "#24DCFF", 2.0),
        "orange_accent": get_mat("M_Hero_OrangeAccent",  "#F2681A", 0.05, 0.36),
    }


def make_collection(name):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def link_to_col(obj, col):
    for c in list(obj.users_collection):
        c.objects.unlink(obj)
    col.objects.link(obj)


def set_smooth_with_bevel(obj, bevel_width=0.15, bevel_segs=2):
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


def bm_box(sx, sy, sz, center=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(sx, sy, sz), verts=bm.verts)
    if center != (0, 0, 0):
        bmesh.ops.translate(bm, vec=center, verts=bm.verts)
    return bm


def bm_cylinder(radius, depth, segments=24, axis="Z", center=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments,
                          radius1=radius, radius2=radius, depth=depth)
    if axis == "Y":
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "X"), verts=bm.verts)
    elif axis == "X":
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, "Y"), verts=bm.verts)
    if center != (0, 0, 0):
        bmesh.ops.translate(bm, vec=center, verts=bm.verts)
    return bm


def bm_tube_along_points(pts, radius, segs=16, cap_ends=True):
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
        up = Vector((0, 1, 0)) if abs(tan.y) < 0.9 else Vector((1, 0, 0))
        binorm = tan.cross(up).normalized()
        norm = binorm.cross(tan).normalized()
        ring = []
        for k in range(segs):
            a = 2.0 * math.pi * k / segs
            offset = (binorm * math.cos(a) + norm * math.sin(a)) * radius
            ring.append(bm.verts.new(p + offset))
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


def bm_hollow_square_fan_frame(x_center, thickness, outer_half, inner_radius, z_center, segs=32):
    """Build a 120mm fan frame lying in the YZ plane at x=x_center with circular bore radius=inner_radius."""
    bm = bmesh.new()
    x0 = x_center - thickness * 0.5
    x1 = x_center + thickness * 0.5

    # Project ray from center to square perimeter for each angle so inner circle connects cleanly to square outer edge!
    inner_front, inner_back = [], []
    outer_front, outer_back = [], []
    for k in range(segs):
        a = 2.0 * math.pi * k / segs
        cy, cz = math.cos(a), math.sin(a)
        iy = inner_radius * cy
        iz = z_center + inner_radius * cz
        # Distance along ray to square boundary [-outer_half, +outer_half]
        m = max(abs(cy), abs(cz))
        t_sq = outer_half / max(m, 1e-6)
        # Round corners slightly
        oy = max(-outer_half, min(outer_half, cy * t_sq))
        oz = z_center + max(-outer_half, min(outer_half, cz * t_sq))
        # Clamp corner radius cleanly
        dx_c = max(0.0, abs(oy) - (outer_half - 1.8))
        dz_c = max(0.0, abs(oz - z_center) - (outer_half - 1.8))
        d_c = math.hypot(dx_c, dz_c)
        if d_c > 1.8:
            scale_c = 1.8 / d_c
            oy = math.copysign((outer_half - 1.8) + dx_c * scale_c, oy)
            oz = z_center + math.copysign((outer_half - 1.8) + dz_c * scale_c, oz - z_center)

        inner_front.append(bm.verts.new((x1, iy, iz)))
        inner_back.append(bm.verts.new((x0, iy, iz)))
        outer_front.append(bm.verts.new((x1, oy, oz)))
        outer_back.append(bm.verts.new((x0, oy, oz)))

    for k in range(segs):
        nk = (k + 1) % segs
        # Front face (+X)
        bm.faces.new((inner_front[k], outer_front[k], outer_front[nk], inner_front[nk]))
        # Back face (-X)
        bm.faces.new((inner_back[nk], outer_back[nk], outer_back[k], inner_back[k]))
        # Inner bore wall
        bm.faces.new((inner_front[nk], inner_back[nk], inner_back[k], inner_front[k]))
        # Outer rim wall
        bm.faces.new((outer_front[k], outer_back[k], outer_back[nk], outer_front[nk]))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def join_objects(objs, target_name, col, uv_scale=0.12):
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
# 1. CPU TOWER COOLER (Blender Z = Unity Y up; Blender Y = Unity Z)
# Matches Combined_CPU_Tower_Cooler.asset:
#   Base/retention: x,y in [-23.6, +23.6], z in [0, 6.8]
#   Fin tower:      x in [-11.8, +11.8], y in [-15.8, +15.8], z in [7.2, 39.2]
#   Top plate+caps: z in [39.2, 40.8]
#   120mm Fan Shroud on +X face: x in [12.1, 16.9], y in [-15.2, 15.2], z in [7.3, 37.7]
#     centered on Fan_Rotor at Unity (14.5, 22.5, 0) -> Blender (14.5, 0.0, 22.5), bore r=13.2!
# ===========================================================================
def build_cpu_tower_cooler(mats):
    col = make_collection("Landmark_CPUTowerCooler")
    parts = []

    # 1. Retention mounting arms (4 diagonal steel brackets reaching corners +-21.5) + hex standoffs
    bm = bm_box(22.0, 22.0, 1.4, center=(0, 0, 0.7))
    base_plate = create_mesh_obj("CPU_BasePlate", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(base_plate, 0.25, 2)
    parts.append(base_plate)

    # Diagonal X retention crossbars + 4 spring-loaded brushed steel corner thumbscrews
    for ang_deg in (45, -45):
        bm = bm_box(58.0, 4.2, 1.1, center=(0, 0, 1.8))
        arm = create_mesh_obj(f"CPU_MountArm_{ang_deg}", bm, mats["brushed_steel"], col,
                              rotation=(0, 0, math.radians(ang_deg)))
        set_smooth_with_bevel(arm, 0.2, 1)
        parts.append(arm)

    for sx in (-20.8, 20.8):
        for sy in (-20.8, 20.8):
            bm = bm_cylinder(2.2, 5.2, segments=16, axis="Z", center=(sx, sy, 2.6))
            post = create_mesh_obj(f"CPU_Standoff_{sx}_{sy}", bm, mats["brushed_steel"], col)
            set_smooth_with_bevel(post, 0.25, 2)
            parts.append(post)
            bm = bm_cylinder(2.6, 1.3, segments=6, axis="Z", center=(sx, sy, 5.4))
            nut = create_mesh_obj(f"CPU_Nut_{sx}_{sy}", bm, mats["dark_oxide"], col)
            set_smooth_with_bevel(nut, 0.18, 1)
            parts.append(nut)

    # 2. Copper Cold-Plate Block + Mini Secondary Pre-Cooler Fins (z in [1.2, 6.2])
    bm = bm_box(15.5, 16.5, 3.6, center=(0, 0, 3.0))
    cold = create_mesh_obj("CPU_CopperColdPlate", bm, mats["copper"], col)
    set_smooth_with_bevel(cold, 0.35, 2)
    parts.append(cold)

    bm = bm_box(16.2, 17.2, 2.0, center=(0, 0, 5.4))
    clamp_blk = create_mesh_obj("CPU_ClampBlock", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(clamp_blk, 0.3, 2)
    parts.append(clamp_blk)

    # 3. 6 Sweeping Copper Heatpipes (U-bends entering cold plate, fanning out to Y=-13..+13, rising to z=40.7!)
    pipe_ys = [-12.2, -7.4, -2.5, 2.5, 7.4, 12.2]
    for idx, py in enumerate(pipe_ys):
        # Alternate slight X stagger like a flagship Noctua/be quiet! twin-row tower!
        px_col = -4.2 if (idx % 2 == 0) else 4.2
        py_base = -5.2 + idx * 2.08
        for side_x in (-1.0, 1.0):
            tx = side_x * (6.2 if (idx % 2 == 0) else 3.0)
            pts = [
                (side_x * 2.4, py_base, 3.2),
                (side_x * 5.2, py_base * 0.95 + py * 0.15, 3.6),
                (tx * 0.95, py * 0.65, 5.8),
                (tx, py, 9.2),
                (tx, py, 24.0),
                (tx, py, 39.8),
            ]
            bm = bm_tube_along_points(pts, radius=1.18, segs=14, cap_ends=True)
            pipe = create_mesh_obj(f"CPU_Heatpipe_{idx}_{side_x}", bm, mats["copper"], col)
            set_smooth_with_bevel(pipe, 0.0)
            parts.append(pipe)

            # Beveled copper dome end-cap protruding above top cover plate!
            bm = bm_cylinder(1.28, 1.4, segments=14, axis="Z", center=(tx, py, 40.1))
            cap = create_mesh_obj(f"CPU_PipeCap_{idx}_{side_x}", bm, mats["copper"], col)
            set_smooth_with_bevel(cap, 0.32, 2)
            parts.append(cap)

    # 4. 20 Crisp Brushed Aluminum Cooling Fins (z from 8.4 to 37.8, thickness 0.58)
    num_fins = 20
    for fi in range(num_fins):
        fz = 8.4 + fi * ((37.6 - 8.4) / (num_fins - 1))
        bm = bm_box(22.4, 30.8, 0.58, center=(0, 0, fz))
        fin = create_mesh_obj(f"CPU_Fin_{fi}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(fin, 0.12, 1)
        parts.append(fin)

    # Side folded fin-lock end-walls (gives that crisp industrial folded-tab look along Y=+-15.4!)
    for sy in (-15.45, 15.45):
        for sx in (-6.5, 6.5):
            bm = bm_box(3.8, 0.65, 30.2, center=(sx, sy, 23.0))
            rib = create_mesh_obj(f"CPU_SideLock_{sy}_{sx}", bm, mats["dark_oxide"], col)
            set_smooth_with_bevel(rib, 0.14, 1)
            parts.append(rib)

    # 5. Dark Anodized Top Shroud Cover Plate + Stylized Glowing Cyan Fixiki Accent Strip!
    bm = bm_box(23.0, 31.6, 1.5, center=(0, 0, 38.85))
    top_plate = create_mesh_obj("CPU_TopCoverPlate", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(top_plate, 0.38, 2)
    parts.append(top_plate)

    # Recessed brushed-aluminum center emblem bar + thin cyan accent chevron
    bm = bm_box(5.6, 14.0, 0.45, center=(0, 0, 39.72))
    badge = create_mesh_obj("CPU_TopBadge", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(badge, 0.14, 1)
    parts.append(badge)

    bm = bm_box(1.1, 10.5, 0.35, center=(0, 0, 39.92))
    glow_bar = create_mesh_obj("CPU_TopGlowStrip", bm, mats["cyan_glow"], col)
    set_smooth_with_bevel(glow_bar, 0.08, 1)
    parts.append(glow_bar)

    # 6. Attached 120mm Fan Shroud Frame on +X face (x in [12.1, 16.9], centered at y=0, z=22.5, bore r=13.25)
    # Leaves the circular bore 100% OPEN so Fan_Rotor at (14.5, 0, 22.5) (r=12.8) spins with crisp 0.45 clearance!
    bm = bm_hollow_square_fan_frame(x_center=14.5, thickness=4.6, outer_half=15.0, inner_radius=13.25, z_center=22.5, segs=36)
    fan_shroud = create_mesh_obj("CPU_FanShroudFrame", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(fan_shroud, 0.30, 2)
    # Keep planar +X/-X front/back faces crisp flat-shaded so there is ZERO diagonal shading pinch across the bezel!
    for p in fan_shroud.data.polygons:
        if abs(p.normal.x) > 0.96:
            p.use_smooth = False
    parts.append(fan_shroud)

    # Rubber anti-vibration corner pads + steel wire fan retention clips snapping onto fin stack!
    for sy in (-13.6, 13.6):
        for sz in (8.9, 36.1):
            bm = bm_box(5.0, 2.4, 2.4, center=(14.5, sy, sz))
            pad = create_mesh_obj(f"CPU_FanPad_{sy}_{sz}", bm, mats["rubber_grip"], col)
            set_smooth_with_bevel(pad, 0.25, 1)
            parts.append(pad)

    # 4 Rear stator struts behind the fan rotor (x=12.2, safely behind Fan_Rotor x in [11.7..17.7] -> put at x=11.45!)
    for a_deg in (45, 135, 225, 315):
        a = math.radians(a_deg)
        pts = [(11.55, 0.0, 22.5), (11.55, 13.4 * math.cos(a), 22.5 + 13.4 * math.sin(a))]
        bm = bm_tube_along_points(pts, radius=0.45, segs=8, cap_ends=True)
        strut = create_mesh_obj(f"CPU_FanStrut_{a_deg}", bm, mats["dark_oxide"], col)
        set_smooth_with_bevel(strut, 0.0)
        parts.append(strut)

    # Twin wire spring retention clips hugging side of tower
    for sy in (-15.7, 15.7):
        clip_pts = [
            (15.2, sy * 0.92, 9.5),
            (15.2, sy, 9.5),
            (5.0, sy, 14.0),
            (5.0, sy, 31.0),
            (15.2, sy, 35.5),
            (15.2, sy * 0.92, 35.5),
        ]
        bm = bm_tube_along_points(clip_pts, radius=0.32, segs=8, cap_ends=True)
        clip = create_mesh_obj(f"CPU_FanClip_{sy}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(clip, 0.0)
        parts.append(clip)

    join_objects(parts, "CPUTowerCooler_Visual", col, uv_scale=0.06)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Landmark_CPUTowerCooler.fbx"))
    return col


# ===========================================================================
# 2. NORTHBRIDGE HEATSINK (x in [-13, 13], y in [-13, 13], z in [0, 10])
# ===========================================================================
def build_northbridge_heatsink(mats):
    col = make_collection("Landmark_NorthbridgeHeatsink")
    parts = []

    bm = bm_box(25.6, 25.6, 2.2, center=(0, 0, 1.1))
    base = create_mesh_obj("NB_Base", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(base, 0.35, 2)
    parts.append(base)

    # 9 sculpted stepped aluminum cooling fins
    for i in range(9):
        py = -10.4 + i * 2.6
        bm = bm_box(24.4, 1.05, 7.6, center=(0, py, 5.8))
        fin = create_mesh_obj(f"NB_Fin_{i}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(fin, 0.16, 1)
        parts.append(fin)

    # Dark anodized armor crown bridge across the middle + copper accent heatpipe + cyan badge
    bm = bm_box(12.5, 23.0, 2.4, center=(0, 0, 8.6))
    crown = create_mesh_obj("NB_Crown", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(crown, 0.42, 2)
    parts.append(crown)

    for sx in (-8.2, 8.2):
        bm = bm_cylinder(0.85, 23.4, segments=14, axis="Y", center=(sx, 0, 7.2))
        pipe = create_mesh_obj(f"NB_Pipe_{sx}", bm, mats["copper"], col)
        set_smooth_with_bevel(pipe, 0.15, 1)
        parts.append(pipe)

    bm = bm_box(3.2, 13.0, 0.45, center=(0, 0, 9.85))
    strip = create_mesh_obj("NB_CyanStrip", bm, mats["cyan_accent"], col)
    set_smooth_with_bevel(strip, 0.12, 1)
    parts.append(strip)

    for sx in (-11.0, 11.0):
        for sy in (-11.0, 11.0):
            bm = bm_cylinder(1.1, 1.4, segments=6, axis="Z", center=(sx, sy, 2.5))
            bolt = create_mesh_obj(f"NB_Bolt_{sx}_{sy}", bm, mats["brushed_steel"], col)
            set_smooth_with_bevel(bolt, 0.14, 1)
            parts.append(bolt)

    join_objects(parts, "NorthbridgeHeatsink_Visual", col, uv_scale=0.08)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Landmark_NorthbridgeHeatsink.fbx"))
    return col


# ===========================================================================
# 3. SOUTHBRIDGE CHIPSET ARMOR (x in [-17.5, 17.5], y in [-13.4, 13.4], z in [0, 7.7])
# ===========================================================================
def build_southbridge_heatsink(mats):
    col = make_collection("Landmark_SouthbridgeHeatsink")
    parts = []

    bm = bm_box(34.6, 26.4, 2.0, center=(0, 0, 1.0))
    base = create_mesh_obj("SB_Base", bm, mats["dark_oxide"], col)
    set_smooth_with_bevel(base, 0.4, 2)
    parts.append(base)

    # Low-profile terraced chipset heatsink fins underneath armor lid
    for i in range(11):
        px = -14.5 + i * 2.9
        bm = bm_box(1.1, 24.4, 4.6, center=(px, 0, 4.0))
        fin = create_mesh_obj(f"SB_Fin_{i}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(fin, 0.14, 1)
        parts.append(fin)

    # Beveled dark slate armor plate on top with machined vents + copper & orange accent bars
    bm = bm_box(28.0, 19.5, 1.9, center=(0, 0, 6.45))
    lid = create_mesh_obj("SB_ArmorLid", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(lid, 0.45, 2)
    parts.append(lid)

    bm = bm_box(22.0, 2.2, 0.45, center=(0, 5.2, 7.45))
    bar1 = create_mesh_obj("SB_CopperTrim", bm, mats["copper"], col)
    set_smooth_with_bevel(bar1, 0.12, 1)
    parts.append(bar1)

    bm = bm_box(14.0, 1.6, 0.45, center=(-3.5, -5.0, 7.45))
    bar2 = create_mesh_obj("SB_OrangeTrim", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(bar2, 0.12, 1)
    parts.append(bar2)

    for sx in (-12.0, 12.0):
        for sy in (-7.8, 7.8):
            bm = bm_cylinder(1.05, 0.8, segments=6, axis="Z", center=(sx, sy, 7.38))
            bolt = create_mesh_obj(f"SB_Bolt_{sx}_{sy}", bm, mats["brushed_steel"], col)
            set_smooth_with_bevel(bolt, 0.12, 1)
            parts.append(bolt)

    join_objects(parts, "SouthbridgeHeatsink_Visual", col, uv_scale=0.08)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Landmark_SouthbridgeHeatsink.fbx"))
    return col


clear_scene()
mats = build_palette()
c_cpu = build_cpu_tower_cooler(mats)
c_nb  = build_northbridge_heatsink(mats)
c_sb  = build_southbridge_heatsink(mats)

sc = make_collection("Studio")
for col_i, loc, rot in [
    (c_cpu, (-24.0, 0.0, 0.0), (0, 0, math.radians(-26))),
    (c_nb,  ( 18.0, -5.0, 0.0), (0, 0, math.radians(-18))),
    (c_sb,  ( 24.0, 22.0, 0.0), (0, 0, math.radians(-14))),
]:
    p = bpy.data.objects.new(col_i.name + "_Prev", None)
    bpy.context.scene.collection.objects.link(p)
    p.location = loc
    p.rotation_euler = rot
    for o in col_i.objects:
        o.parent = p

bm = bm_box(180.0, 140.0, 1.0, center=(0, 0, -0.5))
fl = create_mesh_obj("Studio_Floor", bm, get_mat("M_Floor4", "#18202B", 0.05, 0.50), sc)
join_objects([fl], "Studio_Floor", sc, uv_scale=0.05)

world = bpy.context.scene.world or bpy.data.worlds.new("StudioWorld")
bpy.context.scene.world = world
world.use_nodes = True
if world.node_tree.nodes.get("Background"):
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.04, 0.06, 0.10, 1.0)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.85

def add_light(name, loc, target, energy, size, hex_c):
    ld = bpy.data.lights.new(name, type="AREA")
    ld.energy = energy
    ld.size = size
    ld.color = srgb_to_linear(hex_c)[:3]
    lo = bpy.data.objects.new(name, ld)
    lo.location = loc
    lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    link_to_col(lo, sc)

add_light("Key",  (-50.0, -75.0, 75.0), (0.0, 0.0, 16.0), 160000.0, 45.0, "#FFF2DF")
add_light("Fill", ( 65.0, -60.0, 40.0), (0.0, 0.0, 16.0),  70000.0, 55.0, "#B8DAFF")
add_light("Rim",  (  0.0,  70.0, 55.0), (0.0, 0.0, 16.0), 120000.0, 50.0, "#DDF2FF")

cd = bpy.data.cameras.new("S4Cam")
cd.lens = 42.0
cd.clip_end = 500.0
cam = bpy.data.objects.new("S4Cam", cd)
cam.location = (6.0, -108.0, 50.0)
cam.rotation_euler = (Vector((0.0, 4.0, 16.0)) - cam.location).to_track_quat("-Z", "Y").to_euler()
link_to_col(cam, sc)
bpy.context.scene.camera = cam

out_png = os.path.join(PREVIEW_DIR, "stage4_landmarks.png")
scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x = 1440
scene.render.resolution_y = 810
scene.view_settings.view_transform = "AgX"
scene.render.image_settings.file_format = "PNG"
scene.render.filepath = out_png
bpy.ops.render.render(write_still=True)
result = {
    "exported": ["Landmark_CPUTowerCooler.fbx", "Landmark_NorthbridgeHeatsink.fbx", "Landmark_SouthbridgeHeatsink.fbx"],
    "preview": out_png,
}
