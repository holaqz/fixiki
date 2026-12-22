"""
Build Stage 5 Cozy 1:1 Pixar Workshop Room (Landmark_WorkshopRoom.fbx) in Blender 5.3.1:
Matches Combined_Workshop_Room_Static.asset bounds 1:1:
  - Room interior: x,y(Unity z) in [-4.80, +4.80], z(Unity y) in [0.00, 3.50]
  - Workbench Desk: x in [-0.35, +0.35], y(Unity z) in [-1.00, +1.00], z(Unity y) in [0.85, 0.93]
  - Desk Legs: x=+-0.275, y=+-0.90, z in [0.00, 0.85]
  - Clean planar/box UVs mapped to our 5 seamless 1024x1024 PBR texture sets:
      M_Env_WorkshopWood, M_Env_CuttingMat, M_Env_WorkshopWall, M_Env_WorkshopFloor
  - Articulated Pixar brass/orange desk lamp at safe back-right corner (x=+0.26, y=+0.88),
    overhead studio pendant light bar at (-0.4, 0, 3.22), wooden ceiling beams, baseboards,
    and wall pegboard/shelving accent on the +X back wall!

Uses zero-rotation baked 180-deg Z FBX export => Unity(X, Y, Z) = Blender(+X, +Z, +Y), localRotation=(0,0,0).
"""
import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

OUT_FBX_DIR = r"D:\fixiki-visuals\Assets\Models\Stage2Parts"
TEX_DIR = r"D:\fixiki-visuals\Assets\Textures\Environment"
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
        if mat.users == 0 and (mat.name.startswith("M_") or mat.name.startswith("M_Env_")):
            bpy.data.materials.remove(mat)


def srgb_to_linear(hex_str):
    hex_str = hex_str.lstrip("#")
    r, g, b = (int(hex_str[i:i+2], 16) / 255.0 for i in (0, 2, 4))
    conv = lambda c: c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    return (conv(r), conv(g), conv(b), 1.0)


def get_mat(name, hex_color, metallic=0.0, roughness=0.45, tex_albedo=None, emission_hex=None, emission_strength=0.0):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = srgb_to_linear(hex_color)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if tex_albedo and os.path.exists(tex_albedo):
        img = bpy.data.images.load(tex_albedo, check_existing=True)
        tex_node = nt.nodes.new("ShaderNodeTexImage")
        tex_node.image = img
        nt.links.new(tex_node.outputs["Color"], bsdf.inputs["Base Color"])
    if emission_hex and emission_strength > 0:
        bsdf.inputs["Emission Color"].default_value = srgb_to_linear(emission_hex)
        bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def build_palette():
    return {
        "wood":          get_mat("M_Env_WorkshopWood",   "#FFFFFF", 0.00, 0.48, os.path.join(TEX_DIR, "T_WorkshopWood_A.png")),
        "cutting_mat":   get_mat("M_Env_CuttingMat",     "#FFFFFF", 0.00, 0.72, os.path.join(TEX_DIR, "T_CuttingMat_A.png")),
        "wall":          get_mat("M_Env_WorkshopWall",   "#FFFFFF", 0.00, 0.78, os.path.join(TEX_DIR, "T_WorkshopWall_A.png")),
        "floor":         get_mat("M_Env_WorkshopFloor",  "#FFFFFF", 0.00, 0.56, os.path.join(TEX_DIR, "T_WorkshopFloor_A.png")),
        "wood_trim":     get_mat("M_Hero_WoodWarm",      "#8E603A", 0.00, 0.52),
        "slate_dark":    get_mat("M_Hero_SlateDark",     "#252D38", 0.22, 0.44),
        "brushed_steel": get_mat("M_Hero_BrushedSteel",  "#C8D2DC", 0.92, 0.24),
        "dark_oxide":    get_mat("M_Hero_DarkOxideMetal","#3C4450", 0.86, 0.36),
        "copper":        get_mat("M_Hero_Copper",        "#DC7A3C", 0.92, 0.26),
        "brass":         get_mat("M_Hero_Brass",         "#DFB145", 0.92, 0.28),
        "orange_accent": get_mat("M_Hero_OrangeAccent",  "#F2681A", 0.05, 0.36),
        "blue_accent":   get_mat("M_Hero_BlueAccent",    "#1F6FE5", 0.05, 0.36),
        "yellow_accent": get_mat("M_Hero_YellowAccent",  "#F5C024", 0.08, 0.36),
        "lamp_glow":     get_mat("M_Hero_FlashlightLens","#FFF5D6", 0.00, 0.14, None, "#FFEFA8", 4.0),
    }


def make_collection(name):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def link_to_col(obj, col):
    for c in list(obj.users_collection):
        c.objects.unlink(obj)
    col.objects.link(obj)


def set_smooth_with_bevel(obj, bevel_width=0.008, bevel_segs=2):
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


def create_mesh_obj(name, bm, mat, col, location=(0, 0, 0), rotation=(0, 0, 0), uv_box_scale=None, uv_planar_bounds=None):
    mesh = bpy.data.meshes.new(name)
    bm.normal_update()
    ngons = [f for f in bm.faces if len(f.verts) > 4]
    if ngons:
        bmesh.ops.triangulate(bm, faces=ngons)
    bm.normal_update()
    uv_layer = bm.loops.layers.uv.verify()
    if uv_planar_bounds is not None:
        x0, x1, y0, y1 = uv_planar_bounds
        for f in bm.faces:
            for loop in f.loops:
                co = loop.vert.co
                u = (co.y - y0) / max(y1 - y0, 1e-5)
                v = (co.x - x0) / max(x1 - x0, 1e-5)
                loop[uv_layer].uv = (u, v)
    elif uv_box_scale is not None:
        sx, sy = uv_box_scale if isinstance(uv_box_scale, tuple) else (uv_box_scale, uv_box_scale)
        for f in bm.faces:
            n = f.normal
            ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
            for loop in f.loops:
                co = loop.vert.co
                if az >= ax and az >= ay:
                    u, v = co.x * sx, co.y * sy
                elif ax >= ay and ax >= az:
                    u, v = co.y * sx, co.z * sy
                else:
                    u, v = co.x * sx, co.z * sy
                loop[uv_layer].uv = (u, v)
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


def bm_tube_along_points(pts, radius, segs=12, cap_ends=True):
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
        ring = []
        for k in range(segs):
            a = 2.0 * math.pi * k / segs
            ring.append(bm.verts.new(p + (binorm * math.cos(a) + norm * math.sin(a)) * radius))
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


def join_preserving_uvs(objs, target_name, col, default_uv_scale=1.0):
    combined_bm = bmesh.new()
    dst_uv = combined_bm.loops.layers.uv.verify()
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
        src_uv = tmp_bm.loops.layers.uv.active
        bmesh.ops.transform(tmp_bm, matrix=mat_xform, verts=tmp_bm.verts)
        tmp_bm.normal_update()
        ngons = [f for f in tmp_bm.faces if len(f.verts) > 4]
        if ngons:
            bmesh.ops.triangulate(tmp_bm, faces=ngons)
            src_uv = tmp_bm.loops.layers.uv.active
        vmap = [combined_bm.verts.new(v.co) for v in tmp_bm.verts]
        for f in tmp_bm.faces:
            try:
                nf = combined_bm.faces.new([vmap[v.index] for v in f.verts])
                nf.smooth = f.smooth
                nf.material_index = slot_map.get(f.material_index, 0)
                if src_uv is not None:
                    for sl, dl in zip(f.loops, nf.loops):
                        dl[dst_uv].uv = sl[src_uv].uv
                else:
                    n = f.normal
                    ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
                    for dl in nf.loops:
                        co = dl.vert.co
                        if az >= ax and az >= ay:
                            dl[dst_uv].uv = (co.x * default_uv_scale, co.y * default_uv_scale)
                        elif ax >= ay and ax >= az:
                            dl[dst_uv].uv = (co.y * default_uv_scale, co.z * default_uv_scale)
                        else:
                            dl[dst_uv].uv = (co.x * default_uv_scale, co.z * default_uv_scale)
            except ValueError:
                pass
        tmp_bm.free()
        bpy.data.objects.remove(o, do_unlink=True)
        if mesh_data.users == 0:
            bpy.data.meshes.remove(mesh_data)

    combined_bm.normal_update()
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


def build_workshop_room(mats):
    col = make_collection("Landmark_WorkshopRoom")
    parts = []

    # 1. ROOM SHELL (Floor, Ceiling, 4 Walls matching [-5..+5], z in [0..3.5]!)
    # Architectural Slate-Tile Floor (UV tiled 0.65 per meter => crisp ~0.75m tiles!)
    bm = bm_box(10.0, 10.0, 0.20, center=(0, 0, -0.10))
    fl = create_mesh_obj("WS_Floor", bm, mats["floor"], col, uv_box_scale=0.65)
    parts.append(fl)

    # Ceiling
    bm = bm_box(10.0, 10.0, 0.20, center=(0, 0, 3.60))
    cl = create_mesh_obj("WS_Ceiling", bm, mats["wall"], col, uv_box_scale=0.45)
    parts.append(cl)

    # 4 Cozy Studio Beadboard Plaster Walls
    for sx in (-4.90, 4.90):
        bm = bm_box(0.20, 10.0, 3.60, center=(sx, 0, 1.80))
        parts.append(create_mesh_obj(f"WS_WallX_{sx}", bm, mats["wall"], col, uv_box_scale=(0.55, 0.55)))
    for sy in (-4.90, 4.90):
        bm = bm_box(9.60, 0.20, 3.60, center=(0, sy, 1.80))
        parts.append(create_mesh_obj(f"WS_WallY_{sy}", bm, mats["wall"], col, uv_box_scale=(0.55, 0.55)))

    # Warm Oak Baseboards + Chair Rail Molding + Ceiling Structural Beams!
    for sx in (-4.76, 4.76):
        bm = bm_box(0.08, 9.60, 0.14, center=(sx, 0, 0.07))
        parts.append(create_mesh_obj(f"WS_BaseX_{sx}", bm, mats["wood_trim"], col, uv_box_scale=1.0))
        bm = bm_box(0.06, 9.60, 0.08, center=(sx, 0, 1.12))
        parts.append(create_mesh_obj(f"WS_RailX_{sx}", bm, mats["wood_trim"], col, uv_box_scale=1.0))
    for sy in (-4.76, 4.76):
        bm = bm_box(9.60, 0.08, 0.14, center=(0, sy, 0.07))
        parts.append(create_mesh_obj(f"WS_BaseY_{sy}", bm, mats["wood_trim"], col, uv_box_scale=1.0))
        bm = bm_box(9.60, 0.06, 0.08, center=(0, sy, 1.12))
        parts.append(create_mesh_obj(f"WS_RailY_{sy}", bm, mats["wood_trim"], col, uv_box_scale=1.0))

    # 4 Warm Oak Ceiling Timber Beams
    for bx in (-3.0, -1.0, 1.0, 3.0):
        bm = bm_box(0.16, 9.60, 0.18, center=(bx, 0, 3.41))
        beam = create_mesh_obj(f"WS_Beam_{bx}", bm, mats["wood_trim"], col, uv_box_scale=0.8)
        set_smooth_with_bevel(beam, 0.012, 1)
        parts.append(beam)

    # Overhead Studio Linear Pendant Lamp matching Workshop_Ceiling_Light at (-0.4, 0, 3.1)!
    bm = bm_box(0.24, 1.75, 0.08, center=(-0.4, 0, 3.16))
    pendant = create_mesh_obj("WS_CeilingLampBody", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(pendant, 0.012, 2)
    parts.append(pendant)

    bm = bm_box(0.18, 1.65, 0.025, center=(-0.4, 0, 3.115))
    parts.append(create_mesh_obj("WS_CeilingLampGlow", bm, mats["lamp_glow"], col))

    for sy in (-0.65, 0.65):
        bm = bm_cylinder(0.012, 0.36, segments=10, axis="Z", center=(-0.4, sy, 3.34))
        parts.append(create_mesh_obj(f"WS_LampRod_{sy}", bm, mats["brushed_steel"], col))

    # 2. COZY BACK-WALL WOOD SLAT ACCENT & WORKSHOP PEGBOARD/SHELF UNIT (+X wall at x=4.72)
    bm = bm_box(0.06, 3.60, 1.90, center=(4.75, 0, 2.05))
    peg_frame = create_mesh_obj("WS_WallPegboard", bm, mats["slate_dark"], col)
    set_smooth_with_bevel(peg_frame, 0.015, 2)
    parts.append(peg_frame)

    for si in range(11):
        py = -1.65 + si * 0.33
        bm = bm_box(0.09, 0.06, 1.75, center=(4.73, py, 2.05))
        slat = create_mesh_obj(f"WS_WallSlat_{si}", bm, mats["wood_trim"], col)
        set_smooth_with_bevel(slat, 0.008, 1)
        parts.append(slat)

    # Floating Oak Wall Shelves with colorful Fixiki Parts Storage Bins!
    for sz in (1.42, 2.25):
        bm = bm_box(0.30, 2.60, 0.045, center=(4.62, 0, sz))
        shelf = create_mesh_obj(f"WS_WallShelf_{sz}", bm, mats["wood"], col, uv_box_scale=1.0)
        set_smooth_with_bevel(shelf, 0.008, 2)
        parts.append(shelf)

    bin_mats = [mats["orange_accent"], mats["blue_accent"], mats["yellow_accent"], mats["orange_accent"], mats["blue_accent"]]
    for idx, by in enumerate((-0.95, -0.48, 0.0, 0.48, 0.95)):
        bm = bm_box(0.22, 0.34, 0.18, center=(4.60, by, 1.54))
        b = create_mesh_obj(f"WS_Bin_{idx}", bm, bin_mats[idx], col)
        set_smooth_with_bevel(b, 0.012, 2)
        parts.append(b)

    # 3. HERO WORKBENCH DESK (exact tabletop x in [-0.35, +0.35], y in [-1.00, +1.00], z in [0.85, 0.93]!)
    bm = bm_box(0.70, 2.00, 0.08, center=(0, 0, 0.89))
    # Map oak planks neatly along desk length (Y) and width (X)!
    top = create_mesh_obj("WS_DeskTop", bm, mats["wood"], col, uv_box_scale=(1.25, 0.95))
    set_smooth_with_bevel(top, 0.008, 2)
    for p in top.data.polygons:
        if abs(p.normal.z) > 0.95 or abs(p.normal.x) > 0.95 or abs(p.normal.y) > 0.95:
            p.use_smooth = False
    parts.append(top)

    # Subtle brushed brass edge corner caps on desk lip
    for sy in (-0.995, 0.995):
        bm = bm_box(0.71, 0.015, 0.06, center=(0, sy, 0.89))
        trim = create_mesh_obj(f"WS_DeskTrim_{sy}", bm, mats["brass"], col)
        set_smooth_with_bevel(trim, 0.003, 1)
        parts.append(trim)

    # Self-Healing Teal ESD Cutting Mat flush on top of desk (z=0.930..0.933, clear of y=0.935 props!)
    bm = bm_box(0.60, 1.32, 0.004, center=(-0.01, -0.04, 0.9315))
    mat_obj = create_mesh_obj("WS_CuttingMat", bm, mats["cutting_mat"], col,
                              uv_planar_bounds=(-0.31, 0.29, -0.70, 0.62))
    parts.append(mat_obj)

    # Sturdy Matte Industrial Steel Desk Frame + 4 Legs + Crossbar + Lower Storage Shelf + 2 Tool Drawers!
    for sx in (-0.275, 0.275):
        for sy in (-0.90, 0.90):
            bm = bm_box(0.065, 0.065, 0.85, center=(sx, sy, 0.425))
            leg = create_mesh_obj(f"WS_DeskLeg_{sx}_{sy}", bm, mats["slate_dark"], col)
            set_smooth_with_bevel(leg, 0.008, 2)
            parts.append(leg)
            # Brass adjustable foot pad
            bm = bm_cylinder(0.042, 0.025, segments=16, axis="Z", center=(sx, sy, 0.0125))
            foot = create_mesh_obj(f"WS_Foot_{sx}_{sy}", bm, mats["brass"], col)
            set_smooth_with_bevel(foot, 0.004, 1)
            parts.append(foot)

    # Side A-frame cross rails + longitudinal apron beams + lower shelf at z=0.22
    for sy in (-0.90, 0.90):
        bm = bm_box(0.55, 0.05, 0.05, center=(0, sy, 0.22))
        r = create_mesh_obj(f"WS_SideRail_{sy}", bm, mats["slate_dark"], col)
        set_smooth_with_bevel(r, 0.006, 1)
        parts.append(r)

    bm = bm_box(0.54, 1.76, 0.035, center=(0, 0, 0.22))
    lshelf = create_mesh_obj("WS_LowerShelf", bm, mats["wood"], col, uv_box_scale=(1.2, 0.9))
    set_smooth_with_bevel(lshelf, 0.006, 1)
    parts.append(lshelf)

    # Twin under-desk oak tool drawers (z in [0.71, 0.84], handles facing -X player!)
    for dy in (-0.44, 0.44):
        bm = bm_box(0.56, 0.78, 0.125, center=(0, dy, 0.78))
        dr = create_mesh_obj(f"WS_Drawer_{dy}", bm, mats["slate_dark"], col)
        set_smooth_with_bevel(dr, 0.008, 2)
        parts.append(dr)

        bm = bm_box(0.025, 0.74, 0.115, center=(-0.295, dy, 0.78))
        face = create_mesh_obj(f"WS_DrawerFace_{dy}", bm, mats["wood_trim"], col)
        set_smooth_with_bevel(face, 0.006, 2)
        parts.append(face)

        bm = bm_cylinder(0.009, 0.18, segments=12, axis="Y", center=(-0.33, dy, 0.78))
        hdl = create_mesh_obj(f"WS_DrawerHandle_{dy}", bm, mats["brushed_steel"], col)
        set_smooth_with_bevel(hdl, 0.003, 1)
        parts.append(hdl)

    # 4. ICONIC ARTICULATED PIXAR DESK LAMP clamped cleanly at safe back-right corner (x=+0.24, y=+0.86)!
    # Completely clear of Macro_Desktop_PC (y=+0.16) and Workshop_Sealed_Order_Button (y=+0.56)!
    bm = bm_cylinder(0.068, 0.028, segments=24, axis="Z", center=(0.24, 0.86, 0.944))
    lbase = create_mesh_obj("WS_LampBase", bm, mats["orange_accent"], col)
    set_smooth_with_bevel(lbase, 0.006, 2)
    parts.append(lbase)

    bm = bm_cylinder(0.022, 0.045, segments=16, axis="Z", center=(0.24, 0.86, 0.975))
    lhub = create_mesh_obj("WS_LampHub", bm, mats["brass"], col)
    set_smooth_with_bevel(lhub, 0.004, 1)
    parts.append(lhub)

    # Articulated steel double-joint arm curving gracefully over the desk
    arm_pts = [
        (0.24, 0.86, 0.99),
        (0.28, 0.92, 1.28),
        (0.22, 0.84, 1.54),
        (0.08, 0.66, 1.56),
    ]
    bm = bm_tube_along_points(arm_pts, radius=0.011, segs=12, cap_ends=True)
    larm = create_mesh_obj("WS_LampArm", bm, mats["brushed_steel"], col)
    set_smooth_with_bevel(larm, 0.0)
    parts.append(larm)

    for jpt in ((0.28, 0.92, 1.28), (0.22, 0.84, 1.54)):
        bm = bm_cylinder(0.020, 0.032, segments=16, axis="Y", center=jpt)
        j = create_mesh_obj(f"WS_LampJoint_{jpt[2]}", bm, mats["brass"], col)
        set_smooth_with_bevel(j, 0.004, 1)
        parts.append(j)

    # Pixar conical lamp shade + warm glowing bulb aimed toward Macro PC!
    bm = bm_cylinder(0.095, 0.135, segments=28, axis="Z", center=(0, 0, 0), r2=0.032)
    shade = create_mesh_obj("WS_LampShade", bm, mats["orange_accent"], col,
                            location=(0.04, 0.59, 1.49),
                            rotation=(math.radians(24), math.radians(-28), 0))
    set_smooth_with_bevel(shade, 0.006, 2)
    parts.append(shade)

    bm = bm_cylinder(0.038, 0.045, segments=18, axis="Z", center=(0, 0, -0.025))
    bulb = create_mesh_obj("WS_LampBulb", bm, mats["lamp_glow"], col,
                           location=(0.04, 0.59, 1.49),
                           rotation=(math.radians(24), math.radians(-28), 0))
    parts.append(bulb)

    # Decorative copper solder-wire spool resting cleanly at safe back-right corner (x=+0.22, y=+0.71)
    bm = bm_cylinder(0.036, 0.068, segments=20, axis="Z", center=(0.22, 0.72, 0.964))
    spool = create_mesh_obj("WS_SolderSpoolCore", bm, mats["copper"], col)
    set_smooth_with_bevel(spool, 0.004, 1)
    parts.append(spool)
    for sz in (0.936, 0.996):
        bm = bm_cylinder(0.048, 0.010, segments=20, axis="Z", center=(0.22, 0.72, sz))
        flng = create_mesh_obj(f"WS_SpoolFlange_{sz}", bm, mats["blue_accent"], col)
        set_smooth_with_bevel(flng, 0.003, 1)
        parts.append(flng)

    join_preserving_uvs(parts, "WorkshopRoom_Visual", col, default_uv_scale=1.0)
    export_collection_fbx(col, os.path.join(OUT_FBX_DIR, "Landmark_WorkshopRoom.fbx"))
    return col


clear_scene()
mats = build_palette()
build_workshop_room(mats)

sc = make_collection("Studio")
world = bpy.context.scene.world or bpy.data.worlds.new("WSWorld")
bpy.context.scene.world = world
world.use_nodes = True
if world.node_tree.nodes.get("Background"):
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.08, 0.10, 0.14, 1.0)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.6

def add_pt_light(name, loc, energy, hex_c, radius=0.35):
    ld = bpy.data.lights.new(name, type="POINT")
    ld.energy = energy
    ld.shadow_soft_size = radius
    ld.color = srgb_to_linear(hex_c)[:3]
    lo = bpy.data.objects.new(name, ld)
    lo.location = loc
    link_to_col(lo, sc)

add_pt_light("CeilingKey", (-0.4, 0.0, 2.95), 260.0, "#FFF4E4", 0.5)
add_pt_light("DeskLamp",   ( 0.0, 0.52, 1.40), 75.0, "#FFDCA8", 0.15)
add_pt_light("BackFill",   ( 2.8, -1.5, 2.20), 140.0, "#B8D6FF", 0.6)

cd = bpy.data.cameras.new("WSCam")
cd.lens = 30.0
cam = bpy.data.objects.new("WSCam", cd)
cam.location = (-1.55, -1.35, 1.62)
cam.rotation_euler = (Vector((0.35, 0.15, 1.05)) - cam.location).to_track_quat("-Z", "Y").to_euler()
link_to_col(cam, sc)
bpy.context.scene.camera = cam

out_png = os.path.join(PREVIEW_DIR, "stage5_workshop_room.png")
scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x = 1440
scene.render.resolution_y = 810
scene.view_settings.view_transform = "AgX"
scene.render.image_settings.file_format = "PNG"
scene.render.filepath = out_png
bpy.ops.render.render(write_still=True)
result = {"exported": ["Landmark_WorkshopRoom.fbx"], "preview": out_png}
