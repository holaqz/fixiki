"""
Generate a crisp 2048x2048 Stylized PBR Motherboard PCB Texture Set (Albedo, Normal, MetallicSmoothness)
for Fixiki's giant 40m x 50m Motherboard_PCB floor!
Features:
  - Deep midnight-violet/indigo solder mask matching Fixiki's signature motherboard palette
  - Subtle fiberglass FR-4 woven texture
  - Crisp 45-degree & 90-degree copper bus trace highways under solder mask (subtle normal bump + metallic sheen!)
  - Gleaming gold plated via arrays, fiducial markers, and SMD solder pad rows
  - Clean white technical silkscreen grid lines, zone dividers, and component outlines
"""
import os
import struct
import zlib
import numpy as np

OUT_DIR = r"D:\fixiki-visuals\Assets\Textures\Motherboard"
os.makedirs(OUT_DIR, exist_ok=True)
SIZE = 1024  # Tiled 2x2 or 3x3 across Motherboard_PCB -> razor sharp at Fixik eye level with small footprint!


def write_png_rgba(path, rgba_u8):
    h, w, _ = rgba_u8.shape
    raw = b"".join(b"\x00" + rgba_u8[y].tobytes() for y in range(h))
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)
    ihdr = struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b"")
    with open(path, "wb") as f:
        f.write(png)


def height_to_normal(height, strength=2.6):
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nx, ny, nz = -dx, dy, np.ones_like(height)
    inv_l = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    r = np.clip((nx * inv_l * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    g = np.clip((ny * inv_l * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    b = np.clip((nz * inv_l * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    return np.stack([r, g, b, np.full_like(r, 255)], axis=-1)


def draw_segment(mask, x0, y0, x1, y1, width):
    # Vectorized rasterization of line segment with wrap-safe clipping
    steps = max(abs(x1 - x0), abs(y1 - y0), 1) * 2
    xs = np.round(np.linspace(x0, x1, steps)).astype(int)
    ys = np.round(np.linspace(y0, y1, steps)).astype(int)
    hw = max(1, width // 2)
    for ox in range(-hw, hw + 1):
        for oy in range(-hw, hw + 1):
            mask[(ys + oy) % SIZE, (xs + ox) % SIZE] = 1.0


def draw_circle(mask, cx, cy, r_out, r_in=0):
    y_idx, x_idx = np.ogrid[-r_out:r_out+1, -r_out:r_out+1]
    d2 = x_idx * x_idx + y_idx * y_idx
    ring = (d2 <= r_out * r_out) & (d2 >= r_in * r_in)
    ys, xs = np.where(ring)
    mask[(cy + ys - r_out) % SIZE, (cx + xs - r_out) % SIZE] = 1.0


print("Generating Stylized PBR Motherboard PCB texture set (1024x1024 tileable)...")
u = np.linspace(0, 1, SIZE, endpoint=False)[None, :]
v = np.linspace(0, 1, SIZE, endpoint=False)[:, None]

# 1. Subtle FR-4 fiberglass weave substrate
weave = 0.5 + 0.25 * np.sin(2.0 * np.pi * u * 128.0) + 0.25 * np.sin(2.0 * np.pi * v * 128.0)

# 2. Copper trace highways under solder mask (horizontal, vertical & 45-degree bus runs!)
trace_mask = np.zeros((SIZE, SIZE), dtype=np.float32)
via_gold   = np.zeros((SIZE, SIZE), dtype=np.float32)
via_hole   = np.zeros((SIZE, SIZE), dtype=np.float32)
silk_mask  = np.zeros((SIZE, SIZE), dtype=np.float32)
smd_pad    = np.zeros((SIZE, SIZE), dtype=np.float32)

# Parallel high-speed differential bus lanes (wrap seamlessly across tile edges!)
for base_y in (96, 352, 640, 896):
    for lane in range(7):
        y = base_y + lane * 14
        # Horizontal -> 45 deg jog -> horizontal (classic PCB routing!)
        draw_segment(trace_mask, 0, y, 280 + lane * 8, y, 4)
        draw_segment(trace_mask, 280 + lane * 8, y, 360 + lane * 8, y + 80, 4)
        draw_segment(trace_mask, 360 + lane * 8, y + 80, 740 - lane * 8, y + 80, 4)
        draw_segment(trace_mask, 740 - lane * 8, y + 80, 820 - lane * 8, y, 4)
        draw_segment(trace_mask, 820 - lane * 8, y, SIZE - 1, y, 4)
        # Gold vias at bus transitions
        if lane % 2 == 0:
            draw_circle(via_gold, 280 + lane * 8, y, 7, 3)
            draw_circle(via_hole, 280 + lane * 8, y, 3, 0)
            draw_circle(via_gold, 820 - lane * 8, y, 7, 3)
            draw_circle(via_hole, 820 - lane * 8, y, 3, 0)

# Vertical power/clock bus lanes
for base_x in (140, 520, 860):
    for lane in range(5):
        x = base_x + lane * 16
        draw_segment(trace_mask, x, 0, x, 240 + lane * 10, 4)
        draw_segment(trace_mask, x, 240 + lane * 10, x + 48, 288 + lane * 10, 4)
        draw_segment(trace_mask, x + 48, 288 + lane * 10, x + 48, 690 - lane * 10, 4)
        draw_segment(trace_mask, x + 48, 690 - lane * 10, x, 738 - lane * 10, 4)
        draw_segment(trace_mask, x, 738 - lane * 10, x, SIZE - 1, 4)

# IC footprint SMD pad arrays + clean silkscreen perimeter boxes
for (ix, iy, bw, bh) in [(210, 500, 128, 128), (640, 210, 112, 84), (660, 780, 140, 96)]:
    # White silkscreen rectangle outline
    draw_segment(silk_mask, ix, iy, ix + bw, iy, 3)
    draw_segment(silk_mask, ix, iy + bh, ix + bw, iy + bh, 3)
    draw_segment(silk_mask, ix, iy, ix, iy + bh, 3)
    draw_segment(silk_mask, ix + bw, iy, ix + bw, iy + bh, 3)
    # Pin-1 dot indicator in silkscreen
    draw_circle(silk_mask, ix + 14, iy + 14, 5, 0)
    # SMD gold pad rows along left & right edges
    for py in range(iy + 16, iy + bh - 12, 14):
        smd_pad[py-3:py+4, ix-10:ix+4] = 1.0
        smd_pad[py-3:py+4, ix+bw-4:ix+bw+10] = 1.0

# Subtle corner alignment fiducials (no hard tile-edge cross lines -> 100% seamless!)
for (fx, fy) in [(128, 128), (512, 512), (896, 896), (128, 896), (896, 128)]:
    draw_circle(silk_mask, fx, fy, 12, 9)
    draw_circle(via_gold, fx, fy, 5, 0)

# Ground-plane stitch via grids in empty quadrants
for gx in range(40, SIZE, 64):
    for gy in range(40, SIZE, 64):
        if trace_mask[gy, gx] < 0.5 and smd_pad[gy, gx] < 0.5:
            draw_circle(via_gold, gx, gy, 5, 2)
            draw_circle(via_hole, gx, gy, 2, 0)

# Compose Albedo (Fixiki deep slate-violet PCB solder mask -> bright raised plum-violet copper traces -> gold pads -> crisp silkscreen!)
base_r = np.full((SIZE, SIZE), 0.165, dtype=np.float32) + 0.014 * weave
base_g = np.full((SIZE, SIZE), 0.125, dtype=np.float32) + 0.011 * weave
base_b = np.full((SIZE, SIZE), 0.215, dtype=np.float32) + 0.018 * weave

# Copper traces glowing subtly beneath translucent dark-violet solder mask
tr = np.clip(trace_mask, 0.0, 1.0)
base_r = base_r * (1.0 - tr) + 0.30 * tr
base_g = base_g * (1.0 - tr) + 0.22 * tr
base_b = base_b * (1.0 - tr) + 0.36 * tr

# Exposed gold vias & SMD pads
gold = np.clip(via_gold + smd_pad, 0.0, 1.0)
base_r = base_r * (1.0 - gold) + 0.90 * gold
base_g = base_g * (1.0 - gold) + 0.72 * gold
base_b = base_b * (1.0 - gold) + 0.26 * gold

# Dark drilled via holes
hole = np.clip(via_hole, 0.0, 1.0)
base_r = base_r * (1.0 - hole) + 0.03 * hole
base_g = base_g * (1.0 - hole) + 0.03 * hole
base_b = base_b * (1.0 - hole) + 0.04 * hole

# White technical silkscreen markings
silk = np.clip(silk_mask * (1.0 - gold) * (1.0 - hole), 0.0, 1.0)
base_r = base_r * (1.0 - silk) + 0.86 * silk
base_g = base_g * (1.0 - silk) + 0.89 * silk
base_b = base_b * (1.0 - silk) + 0.94 * silk

albedo = np.stack([
    np.clip(base_r * 255.0, 0, 255).astype(np.uint8),
    np.clip(base_g * 255.0, 0, 255).astype(np.uint8),
    np.clip(base_b * 255.0, 0, 255).astype(np.uint8),
    np.full((SIZE, SIZE), 255, dtype=np.uint8),
], axis=-1)
write_png_rgba(os.path.join(OUT_DIR, "T_Motherboard_PCB_A.png"), albedo)

# Compose Height -> Normal map (raised copper traces, raised gold pads, recessed via holes, subtle fiberglass weave)
height = 0.25 * weave + 0.55 * tr + 0.72 * gold + 0.32 * silk - 0.60 * hole
write_png_rgba(os.path.join(OUT_DIR, "T_Motherboard_PCB_N.png"), height_to_normal(height, strength=2.8))

# Compose URP MetallicSmoothness (R = Metallic, A = Smoothness)
# Solder mask: dielectric glossy lacquer (M=0.06, S=0.58); traces slightly shinier (M=0.22, S=0.68); gold pads bright metal (M=0.95, S=0.80); silkscreen matte (M=0.0, S=0.24)
metallic = np.clip(0.06 + 0.18 * tr + 0.89 * gold - 0.06 * silk - 0.06 * hole, 0.0, 1.0)
smooth   = np.clip(0.54 + 0.14 * tr + 0.26 * gold - 0.30 * silk - 0.42 * hole, 0.08, 0.92)
ms = np.stack([
    (metallic * 255.0).astype(np.uint8),
    np.zeros((SIZE, SIZE), dtype=np.uint8),
    np.zeros((SIZE, SIZE), dtype=np.uint8),
    (smooth * 255.0).astype(np.uint8),
], axis=-1)
write_png_rgba(os.path.join(OUT_DIR, "T_Motherboard_PCB_MS.png"), ms)

print("MOTHERBOARD PCB TEXTURES GENERATED:", sorted(os.listdir(OUT_DIR)))
