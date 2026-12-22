"""
Generate 5 high-craft seamless 1024x1024 Stylized PBR Texture Sets (Albedo + OpenGL Normal + MetallicSmoothness)
for Fixiki's PC Chassis interior and 1:1 Cozy Workshop Room:
  1. T_ChassisSteel_A/N/MS.png   - Powder-coated gunmetal PC steel panels with subtle ribs & countersunk rivets
  2. T_WorkshopWood_A/N/MS.png   - Warm oak butcher-block workbench planks with fiber grain & satin clearcoat
  3. T_CuttingMat_A/N.png        - Teal self-healing ESD cutting mat with crisp cm grid, rulers & protractor
  4. T_WorkshopWall_A/N/MS.png   - Cozy warm slate-cream plaster wall with subtle vertical studio paneling
  5. T_WorkshopFloor_A/N/MS.png  - Architectural dark slate workshop tiles with beveled grout seams

Uses Blender's bundled Python + NumPy + pure-Python PNG writer (zero external dependencies).
"""
import os
import struct
import zlib
import numpy as np

OUT_DIR = r"D:\fixiki-visuals\Assets\Textures\Environment"
os.makedirs(OUT_DIR, exist_ok=True)
SIZE = 1024


def write_png(path, arr):
    """Write uint8 HxWx3 (RGB) or HxWx4 (RGBA) numpy array to PNG."""
    h, w, c = arr.shape
    color_type = 2 if c == 3 else 6
    raw = b"".join(b"\x00" + arr[y].tobytes() for y in range(h))

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    ihdr = struct.pack(">IIBBBBB", w, h, 8, color_type, 0, 0, 0)
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b"")
    with open(path, "wb") as f:
        f.write(png)


def tileable_noise(size, grid, seed):
    rng = np.random.default_rng(seed)
    base = rng.random((grid, grid), dtype=np.float32)
    y = np.linspace(0, grid, size, endpoint=False)
    x = np.linspace(0, grid, size, endpoint=False)
    yi = np.floor(y).astype(np.int32) % grid
    xi = np.floor(x).astype(np.int32) % grid
    yf = (y - np.floor(y)).astype(np.float32)
    xf = (x - np.floor(x)).astype(np.float32)
    # Smoothstep
    yf = yf * yf * (3.0 - 2.0 * yf)
    xf = xf * xf * (3.0 - 2.0 * xf)
    yi1 = (yi + 1) % grid
    xi1 = (xi + 1) % grid
    v00 = base[yi[:, None], xi[None, :]]
    v10 = base[yi[:, None], xi1[None, :]]
    v01 = base[yi1[:, None], xi[None, :]]
    v11 = base[yi1[:, None], xi1[None, :]]
    return (v00 * (1 - xf)[None, :] + v10 * xf[None, :]) * (1 - yf)[:, None] + \
           (v01 * (1 - xf)[None, :] + v11 * xf[None, :]) * yf[:, None]


def fbm_tileable(size, octaves, seed):
    acc = np.zeros((size, size), dtype=np.float32)
    amp = 1.0
    total = 0.0
    for idx, g in enumerate(octaves):
        acc += amp * tileable_noise(size, g, seed + idx * 31)
        total += amp
        amp *= 0.52
    return acc / total


def height_to_normal(h, strength=2.5):
    dx = (np.roll(h, -1, axis=1) - np.roll(h, 1, axis=1)) * strength
    dy = (np.roll(h, -1, axis=0) - np.roll(h, 1, axis=0)) * strength
    nz = np.ones_like(h)
    nx = -dx
    ny = dy  # OpenGL +Y up (Unity Standard/URP normal map convention!)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    out = np.zeros((h.shape[0], h.shape[1], 3), dtype=np.uint8)
    out[..., 0] = np.clip((nx * inv * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    out[..., 1] = np.clip((ny * inv * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    out[..., 2] = np.clip((nz * inv * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    return out


def pack_ms(metallic, smoothness):
    out = np.zeros((metallic.shape[0], metallic.shape[1], 4), dtype=np.uint8)
    m8 = np.clip(metallic * 255.0, 0, 255).astype(np.uint8)
    s8 = np.clip(smoothness * 255.0, 0, 255).astype(np.uint8)
    out[..., 0] = m8
    out[..., 1] = m8
    out[..., 2] = m8
    out[..., 3] = s8
    return out


# ===========================================================================
# 1. POWDER-COATED PC CHASSIS STEEL (T_ChassisSteel_A/N/MS.png)
# ===========================================================================
def gen_chassis_steel():
    s = SIZE
    y = np.arange(s)[:, None]
    x = np.arange(s)[None, :]
    grain = fbm_tileable(s, [16, 48, 128, 256], seed=101)
    brush = tileable_noise(s, 64, seed=102)
    # Slight horizontal brushed streak
    brush_h = np.mean([np.roll(brush, k, axis=1) for k in (-6, -3, 0, 3, 6)], axis=0)

    height = 0.50 + (grain - 0.5) * 0.14 + (brush_h - 0.5) * 0.08

    # Subtle 2x2 stamped sheet-metal panel seams (clean thin recessed bevel lines!)
    seam_mask = np.zeros((s, s), dtype=np.float32)
    for pos in (0, s // 2):
        dx = np.minimum(np.abs(x - pos), s - np.abs(x - pos))
        dy = np.minimum(np.abs(y - pos), s - np.abs(y - pos))
        seam_x = np.clip(1.0 - dx / 4.5, 0.0, 1.0)
        seam_y = np.clip(1.0 - dy / 4.5, 0.0, 1.0)
        seam_mask = np.maximum(seam_mask, np.maximum(seam_x, seam_y))
    height -= seam_mask * 0.24

    # Subtle pressed structural reinforcement ribs inside each half-panel
    rib_mask = np.zeros((s, s), dtype=np.float32)
    for cy in (256, 768):
        for off in (-80, 0, 80):
            ry = np.abs(y - (cy + off))
            rx_ok = ((x > 70) & (x < 442)) | ((x > 582) & (x < 954))
            rib = np.clip(1.0 - np.abs(ry - 10.0) / 5.0, 0.0, 1.0) * rx_ok.astype(np.float32)
            inside = (ry < 10.0).astype(np.float32) * rx_ok.astype(np.float32)
            height += inside * 0.08
            rib_mask = np.maximum(rib_mask, rib)

    # Flush countersunk corner rivets in each panel quadrant
    rivet_mask = np.zeros((s, s), dtype=np.float32)
    for px in (36, 476, 548, 988):
        for py in (36, 476, 548, 988):
            d = np.sqrt((x - px) ** 2 + (y - py) ** 2)
            ring = np.clip(1.0 - np.abs(d - 8.5) / 2.2, 0.0, 1.0)
            cap = np.clip(1.0 - (d / 7.5) ** 2, 0.0, 1.0)
            height = height - ring * 0.16 + cap * 0.14
            rivet_mask = np.maximum(rivet_mask, cap)

    # Rich stylized gunmetal charcoal steel albedo (lifted slightly so ribs & rivets read clearly inside PC case!)
    albedo = np.zeros((s, s, 3), dtype=np.float32)
    base_r, base_g, base_b = 0.25, 0.29, 0.35
    var = (grain - 0.5) * 0.055 + (brush_h - 0.5) * 0.032 - seam_mask * 0.12 + rivet_mask * 0.13 + rib_mask * 0.045
    albedo[..., 0] = np.clip(base_r + var, 0.08, 0.65)
    albedo[..., 1] = np.clip(base_g + var * 1.04, 0.09, 0.70)
    albedo[..., 2] = np.clip(base_b + var * 1.10, 0.11, 0.76)

    metallic = np.clip(0.64 - seam_mask * 0.35 + rivet_mask * 0.28 + (grain - 0.5) * 0.08, 0.2, 0.95)
    smoothness = np.clip(0.50 - seam_mask * 0.28 + rivet_mask * 0.25 + (brush_h - 0.5) * 0.14, 0.14, 0.82)

    write_png(os.path.join(OUT_DIR, "T_ChassisSteel_A.png"), (albedo * 255).astype(np.uint8))
    write_png(os.path.join(OUT_DIR, "T_ChassisSteel_N.png"), height_to_normal(height, 3.2))
    write_png(os.path.join(OUT_DIR, "T_ChassisSteel_MS.png"), pack_ms(metallic, smoothness))


# ===========================================================================
# 2. WARM OAK BUTCHER-BLOCK WORKBENCH WOOD (T_WorkshopWood_A/N/MS.png)
# ===========================================================================
def gen_workshop_wood():
    s = SIZE
    y = np.arange(s)[:, None]
    x = np.arange(s)[None, :]

    # 8 horizontal oak planks with staggered butt joints!
    num_planks = 8
    plank_h = s // num_planks
    plank_idx = y // plank_h
    plank_local_y = y % plank_h

    rng = np.random.default_rng(202)
    plank_tint = rng.uniform(-0.045, 0.045, size=num_planks).astype(np.float32)
    plank_x_shift = rng.integers(0, s, size=num_planks)

    # Wood fiber grain stretched horizontally along X
    n_coarse = tileable_noise(s, 16, seed=203)
    n_med = tileable_noise(s, 48, seed=204)
    n_fine = tileable_noise(s, 128, seed=205)

    # Build wavy wood rings per plank using shifted coordinates
    grain = np.zeros((s, s), dtype=np.float32)
    tint_map = np.zeros((s, s), dtype=np.float32)
    seam_mask = np.zeros((s, s), dtype=np.float32)

    for p in range(num_planks):
        y0, y1 = p * plank_h, (p + 1) * plank_h
        sh = int(plank_x_shift[p])
        nc = np.roll(n_coarse[y0:y1], sh, axis=1)
        nm = np.roll(n_med[y0:y1], sh, axis=1)
        nf = np.roll(n_fine[y0:y1], sh, axis=1)
        # Elongate along X by averaging horizontal neighbors
        fiber = 0.5 * (nm + np.roll(nm, 12, axis=1)) * 0.65 + 0.35 * (nf + np.roll(nf, 5, axis=1)) * 0.5
        yy = np.linspace(0, 6.0 * np.pi, plank_h)[:, None]
        rings = 0.5 + 0.5 * np.sin(yy * (1.2 + 0.4 * (p % 3)) + nc * 5.2 + fiber * 2.4)
        grain[y0:y1] = 0.62 * rings + 0.38 * fiber
        tint_map[y0:y1] = plank_tint[p]

        # Horizontal plank groove seam
        dy_top = np.arange(plank_h)[:, None]
        dy_bot = (plank_h - 1 - dy_top)
        d_edge = np.minimum(dy_top, dy_bot)
        seam_mask[y0:y1] = np.clip(1.0 - d_edge / 2.8, 0.0, 1.0)
        # Staggered vertical butt joint seam per plank
        joint_x = (sh * 3 + 180) % s
        dx = np.minimum(np.abs(np.arange(s)[None, :] - joint_x), s - np.abs(np.arange(s)[None, :] - joint_x))
        seam_mask[y0:y1] = np.maximum(seam_mask[y0:y1], np.clip(1.0 - dx / 2.5, 0.0, 1.0))

    # Warm honey-walnut Pixar oak palette
    r = np.clip(0.54 + (grain - 0.5) * 0.16 + tint_map - seam_mask * 0.24, 0.12, 0.82)
    g = np.clip(0.36 + (grain - 0.5) * 0.12 + tint_map * 0.85 - seam_mask * 0.18, 0.08, 0.66)
    b = np.clip(0.21 + (grain - 0.5) * 0.08 + tint_map * 0.65 - seam_mask * 0.12, 0.05, 0.45)
    albedo = np.stack([r, g, b], axis=-1)

    height = 0.55 + (grain - 0.5) * 0.14 - seam_mask * 0.35
    metallic = np.zeros((s, s), dtype=np.float32)
    smoothness = np.clip(0.42 + (grain - 0.5) * 0.14 - seam_mask * 0.28, 0.10, 0.62)

    write_png(os.path.join(OUT_DIR, "T_WorkshopWood_A.png"), (albedo * 255).astype(np.uint8))
    write_png(os.path.join(OUT_DIR, "T_WorkshopWood_N.png"), height_to_normal(height, 2.8))
    write_png(os.path.join(OUT_DIR, "T_WorkshopWood_MS.png"), pack_ms(metallic, smoothness))


# ===========================================================================
# 3. SELF-HEALING ESD CUTTING MAT (T_CuttingMat_A/N.png) - Crisp 2:1 desk mat (2048x1024)!
# ===========================================================================
def gen_cutting_mat():
    h, w = 1024, 2048
    y = np.arange(h)[:, None]
    x = np.arange(w)[None, :]
    g1 = fbm_tileable(1024, [32, 96, 256], seed=303)
    grain = np.concatenate([g1, np.fliplr(g1)], axis=1)

    albedo = np.zeros((h, w, 3), dtype=np.float32)
    albedo[..., 0] = 0.09 + (grain - 0.5) * 0.025
    albedo[..., 1] = 0.36 + (grain - 0.5) * 0.035
    albedo[..., 2] = 0.40 + (grain - 0.5) * 0.035

    margin = 56
    in_grid = (x >= margin) & (x <= w - margin) & (y >= margin) & (y <= h - margin)
    gx = (x - margin) % 32
    gy = (y - margin) % 32
    gx_maj = (x - margin) % 128
    gy_maj = (y - margin) % 128

    minor = ((gx <= 1) | (gy <= 1)) & in_grid
    major = ((gx_maj <= 2) | (gy_maj <= 2)) & in_grid
    border = (
        (((x >= margin - 3) & (x <= margin + 2)) | ((x >= w - margin - 2) & (x <= w - margin + 3)))
        & (y >= margin - 3) & (y <= h - margin + 3)
    ) | (
        (((y >= margin - 3) & (y <= margin + 2)) | ((y >= h - margin - 2) & (y <= h - margin + 3)))
        & (x >= margin - 3) & (x <= w - margin + 3)
    )

    # Perfect circular center protractor & 45-degree alignment diagonals!
    cx, cy = w // 2, h // 2
    dist = np.sqrt((x - cx) ** 2 + (y - cy) ** 2)
    circle = ((np.abs(dist - 224) <= 2.0) | (np.abs(dist - 144) <= 1.5)) & in_grid
    diag = ((np.abs((x - cx) - (y - cy)) <= 1.5) | (np.abs((x - cx) + (y - cy)) <= 1.5)) & (dist <= 260) & (dist >= 48)

    line_alpha = np.zeros((h, w), dtype=np.float32)
    line_alpha = np.where(minor, 0.28, line_alpha)
    line_alpha = np.where(major, 0.64, line_alpha)
    line_alpha = np.where(circle | diag, 0.55, line_alpha)
    line_alpha = np.where(border, 0.88, line_alpha)

    ink = np.array([0.88, 0.96, 0.94], dtype=np.float32)
    for c in range(3):
        albedo[..., c] = albedo[..., c] * (1.0 - line_alpha) + ink[c] * line_alpha

    height = 0.50 + (grain - 0.5) * 0.16 + line_alpha * 0.03
    write_png(os.path.join(OUT_DIR, "T_CuttingMat_A.png"), (np.clip(albedo, 0, 1) * 255).astype(np.uint8))
    write_png(os.path.join(OUT_DIR, "T_CuttingMat_N.png"), height_to_normal(height, 1.8))


# ===========================================================================
# 4. COZY WORKSHOP STUDIO WALL (T_WorkshopWall_A/N/MS.png)
# ===========================================================================
def gen_workshop_wall():
    s = SIZE
    x = np.arange(s)[None, :]
    y = np.arange(s)[:, None]
    plaster = fbm_tileable(s, [8, 24, 64, 192], seed=404)

    # Subtle architectural vertical beadboard / acoustic panel grooves every 128px
    dx = np.minimum(x % 128, 128 - (x % 128))
    groove = np.clip(1.0 - dx / 4.0, 0.0, 1.0)
    # Warm inviting cozy cream-blue-grey studio plaster (not gloomy pitch-black!)
    r = np.clip(0.30 + (plaster - 0.5) * 0.055 - groove * 0.06, 0.12, 0.65)
    g = np.clip(0.35 + (plaster - 0.5) * 0.055 - groove * 0.06, 0.15, 0.68)
    b = np.clip(0.42 + (plaster - 0.5) * 0.060 - groove * 0.05, 0.20, 0.72)
    albedo = np.stack([r, g, b], axis=-1)

    height = 0.55 + (plaster - 0.5) * 0.18 - groove * 0.22
    metallic = np.zeros((s, s), dtype=np.float32)
    smoothness = np.clip(0.18 + (plaster - 0.5) * 0.08 - groove * 0.10, 0.05, 0.35)

    write_png(os.path.join(OUT_DIR, "T_WorkshopWall_A.png"), (albedo * 255).astype(np.uint8))
    write_png(os.path.join(OUT_DIR, "T_WorkshopWall_N.png"), height_to_normal(height, 2.2))
    write_png(os.path.join(OUT_DIR, "T_WorkshopWall_MS.png"), pack_ms(metallic, smoothness))


# ===========================================================================
# 5. WORKSHOP ARCHITECTURAL SLATE TILE FLOOR (T_WorkshopFloor_A/N/MS.png)
# ===========================================================================
def gen_workshop_floor():
    s = SIZE
    x = np.arange(s)[None, :]
    y = np.arange(s)[:, None]
    stone = fbm_tileable(s, [12, 32, 96, 192], seed=505)

    # 2x2 large stylized workshop ceramic/slate tiles with subtle per-tile tone variation
    tx = x // 512
    ty = y // 512
    tile_tone = ((tx + ty * 2) % 4) * 0.014 - 0.021
    gx = np.minimum(x % 512, 512 - (x % 512))
    gy = np.minimum(y % 512, 512 - (y % 512))
    grout = np.clip(1.0 - np.minimum(gx, gy) / 6.5, 0.0, 1.0)

    r = np.clip(0.24 + tile_tone + (stone - 0.5) * 0.065 - grout * 0.11, 0.08, 0.55)
    g = np.clip(0.27 + tile_tone + (stone - 0.5) * 0.065 - grout * 0.11, 0.09, 0.58)
    b = np.clip(0.32 + tile_tone + (stone - 0.5) * 0.070 - grout * 0.10, 0.11, 0.62)
    albedo = np.stack([r, g, b], axis=-1)

    height = 0.58 + (stone - 0.5) * 0.12 - grout * 0.36
    metallic = np.zeros((s, s), dtype=np.float32)
    smoothness = np.clip(0.38 + (stone - 0.5) * 0.12 - grout * 0.30, 0.05, 0.55)

    write_png(os.path.join(OUT_DIR, "T_WorkshopFloor_A.png"), (albedo * 255).astype(np.uint8))
    write_png(os.path.join(OUT_DIR, "T_WorkshopFloor_N.png"), height_to_normal(height, 2.6))
    write_png(os.path.join(OUT_DIR, "T_WorkshopFloor_MS.png"), pack_ms(metallic, smoothness))


# ===========================================================================
# 6. EMERALD GREEN DAUGHTERBOARD PCB (T_DaughterboardPCB_A/N/MS.png) for Upper L-Board walkways!
# ===========================================================================
def gen_daughterboard_pcb():
    s = SIZE
    y = np.arange(s)[:, None]
    x = np.arange(s)[None, :]
    grain = fbm_tileable(s, [16, 64, 192], seed=606)

    # Classic rich emerald solder-mask green base
    albedo = np.zeros((s, s, 3), dtype=np.float32)
    albedo[..., 0] = 0.08 + (grain - 0.5) * 0.02
    albedo[..., 1] = 0.30 + (grain - 0.5) * 0.03
    albedo[..., 2] = 0.18 + (grain - 0.5) * 0.02

    # Crisp parallel emerald-copper trace buses (horizontal + vertical + 45-deg bends)
    trace = np.zeros((s, s), dtype=np.float32)
    for base_p in (96, 384, 672, 928):
        for k in range(5):
            off = base_p + k * 14
            dx = np.minimum(np.abs(x - off), s - np.abs(x - off))
            dy = np.minimum(np.abs(y - off), s - np.abs(y - off))
            trace = np.maximum(trace, (dx <= 2.2).astype(np.float32) * 0.85)
            trace = np.maximum(trace, (dy <= 2.2).astype(np.float32) * 0.85)

    # Gold via rings grid (every 128px, offset by 48)
    via_gold = np.zeros((s, s), dtype=np.float32)
    via_hole = np.zeros((s, s), dtype=np.float32)
    gx = (x - 48) % 128
    gy = (y - 48) % 128
    gx = np.minimum(gx, 128 - gx)
    gy = np.minimum(gy, 128 - gy)
    d_via = np.sqrt(gx * gx + gy * gy)
    via_gold = ((d_via >= 3.5) & (d_via <= 8.5)).astype(np.float32)
    via_hole = (d_via < 3.5).astype(np.float32)

    # White silkscreen component outlines
    silk = np.zeros((s, s), dtype=np.float32)
    for bx, by, bw, bh in ((190, 210, 140, 90), (690, 520, 130, 110)):
        in_x = (x >= bx) & (x <= bx + bw)
        in_y = (y >= by) & (y <= by + bh)
        edge = (((np.abs(x - bx) <= 2) | (np.abs(x - (bx + bw)) <= 2)) & in_y) | \
               (((np.abs(y - by) <= 2) | (np.abs(y - (by + bh)) <= 2)) & in_x)
        silk = np.maximum(silk, edge.astype(np.float32))

    # Composite traces (lighter emerald copper under mask), gold vias, holes, silkscreen
    albedo[..., 0] = np.clip(albedo[..., 0] + trace * 0.08, 0, 1)
    albedo[..., 1] = np.clip(albedo[..., 1] + trace * 0.16, 0, 1)
    albedo[..., 2] = np.clip(albedo[..., 2] + trace * 0.07, 0, 1)

    albedo = np.where(via_gold[..., None] > 0.5, np.array([0.88, 0.70, 0.24], dtype=np.float32), albedo)
    albedo = np.where(via_hole[..., None] > 0.5, np.array([0.03, 0.05, 0.04], dtype=np.float32), albedo)
    albedo = np.where(silk[..., None] > 0.5, np.array([0.86, 0.90, 0.88], dtype=np.float32), albedo)

    height = 0.50 + (grain - 0.5) * 0.06 + trace * 0.18 + via_gold * 0.22 - via_hole * 0.35 + silk * 0.08
    metallic = np.clip(0.08 + trace * 0.18 + via_gold * 0.88 - via_hole * 0.08, 0.0, 0.96)
    smoothness = np.clip(0.56 + trace * 0.14 + via_gold * 0.26 - via_hole * 0.45 - silk * 0.30, 0.10, 0.86)

    write_png(os.path.join(OUT_DIR, "T_DaughterboardPCB_A.png"), (np.clip(albedo, 0, 1) * 255).astype(np.uint8))
    write_png(os.path.join(OUT_DIR, "T_DaughterboardPCB_N.png"), height_to_normal(height, 2.8))
    write_png(os.path.join(OUT_DIR, "T_DaughterboardPCB_MS.png"), pack_ms(metallic, smoothness))


# ===========================================================================
# 7. BRAIDED NYLON TECHFLEX SLEEVED CABLE (T_BraidedCable_A/N/MS.png)
# ===========================================================================
def gen_braided_cable():
    s = 512
    y = np.arange(s)[:, None].astype(np.float32)
    x = np.arange(s)[None, :].astype(np.float32)
    freq = 2.0 * np.pi * 16.0 / s
    # Criss-cross diamond basketweave braid (Techflex nylon sleeve!)
    u = (x + y) * freq
    v = (x - y) * freq
    w1 = 0.5 + 0.5 * np.sin(u)
    w2 = 0.5 + 0.5 * np.sin(v)
    over = ((np.floor((x + y) / (s / 32.0)) + np.floor((x - y) / (s / 32.0))) % 2 == 0).astype(np.float32)
    weave = over * w1 + (1.0 - over) * w2
    micro = tileable_noise(s, 64, seed=707) * 0.12

    height = 0.35 + weave * 0.55 + micro
    # Dark charcoal-graphite braided nylon with subtle cobalt/copper accent weave thread!
    accent = (np.sin(u * 0.25) > 0.92).astype(np.float32) * over
    r = np.clip(0.11 + weave * 0.12 + accent * 0.28, 0.04, 0.7)
    g = np.clip(0.13 + weave * 0.13 + accent * 0.12, 0.05, 0.7)
    b = np.clip(0.17 + weave * 0.15 + accent * 0.04, 0.07, 0.7)
    albedo = np.stack([r, g, b], axis=-1)

    metallic = np.clip(0.08 + accent * 0.35, 0.0, 0.6)
    smoothness = np.clip(0.28 + weave * 0.26, 0.1, 0.65)

    write_png(os.path.join(OUT_DIR, "T_BraidedCable_A.png"), (albedo * 255).astype(np.uint8))
    write_png(os.path.join(OUT_DIR, "T_BraidedCable_N.png"), height_to_normal(height, 3.6))
    write_png(os.path.join(OUT_DIR, "T_BraidedCable_MS.png"), pack_ms(metallic, smoothness))


# ===========================================================================
# 8. INDUSTRIAL PSU DIAMOND-TREAD & HAZARD FLOOR/TRIM (T_PsuHazardSteel_A/N/MS.png)
# ===========================================================================
def gen_psu_hazard_steel():
    s = 512
    y = np.arange(s)[:, None].astype(np.float32)
    x = np.arange(s)[None, :].astype(np.float32)
    grain = fbm_tileable(s, [16, 48, 128], seed=808)

    # Diagonal high-visibility safety yellow / industrial charcoal hazard stripes with brushed wear
    stripe = (((x + y) % 128.0) < 64.0).astype(np.float32)
    edge = np.minimum(((x + y) % 64.0), 64.0 - ((x + y) % 64.0))
    seam = np.clip(1.0 - edge / 2.2, 0.0, 1.0)

    r = np.where(stripe > 0.5, 0.86, 0.15) + (grain - 0.5) * 0.08 - seam * 0.08
    g = np.where(stripe > 0.5, 0.64, 0.17) + (grain - 0.5) * 0.07 - seam * 0.08
    b = np.where(stripe > 0.5, 0.10, 0.21) + (grain - 0.5) * 0.06 - seam * 0.06
    albedo = np.clip(np.stack([r, g, b], axis=-1), 0.04, 0.95)

    height = 0.50 + (grain - 0.5) * 0.20 + stripe * 0.04 - seam * 0.15
    metallic = np.where(stripe > 0.5, 0.12, 0.65)
    smoothness = np.clip(0.42 + (grain - 0.5) * 0.18, 0.15, 0.68)

    write_png(os.path.join(OUT_DIR, "T_PsuHazardSteel_A.png"), (albedo * 255).astype(np.uint8))
    write_png(os.path.join(OUT_DIR, "T_PsuHazardSteel_N.png"), height_to_normal(height, 2.4))
    write_png(os.path.join(OUT_DIR, "T_PsuHazardSteel_MS.png"), pack_ms(metallic, smoothness))


if __name__ == "__main__":
    gen_chassis_steel()
    gen_workshop_wood()
    gen_cutting_mat()
    gen_workshop_wall()
    gen_workshop_floor()
    gen_daughterboard_pcb()
    gen_braided_cable()
    gen_psu_hazard_steel()
    print("GENERATED_ENV_TEXTURES:", sorted(os.listdir(OUT_DIR)))
