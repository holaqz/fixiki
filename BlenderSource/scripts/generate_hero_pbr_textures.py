"""
Generate crisp 1024x1024 seamless Stylized PBR micro-detail texture maps for Fixiki Hero Tools
using Blender's bundled numpy + image API (or standalone Python/numpy/zlib PNG writer).
Outputs Unity URP/Lit-ready maps:
  - *_N.png  : Tangent-space Normal map (OpenGL +Y up, Unity standard!)
  - *_MS.png : URP MetallicGlossMap (R = Metallic, G/B = unused, A = Smoothness!)
  - *_A.png  : Albedo texture where surface variation adds real tactile warmth (e.g. Kraft cardboard)
"""
import os
import struct
import zlib
import numpy as np

OUT_DIR = r"D:\fixiki-visuals\Assets\Textures\HeroTools"
os.makedirs(OUT_DIR, exist_ok=True)
SIZE = 512  # Crisp tileable micro-detail (4x tiled on 25cm tools = sub-millimeter precision, tiny VRAM!)


def write_png_rgba(path, rgba_u8):
    h, w, ch = rgba_u8.shape
    assert ch == 4
    raw = b"".join(b"\x00" + rgba_u8[y].tobytes() for y in range(h))

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    ihdr = struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b"")
    with open(path, "wb") as f:
        f.write(png)


def height_to_normal(height, strength=2.2):
    # Seamless wraparound central differences (Unity OpenGL tangent-space +X right, +Y up)
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nx = -dx
    ny = dy  # +Y up for Unity OpenGL normal maps
    nz = np.ones_like(height)
    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    r = np.clip((nx * inv_len * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    g = np.clip((ny * inv_len * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    b = np.clip((nz * inv_len * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    a = np.full_like(r, 255)
    return np.stack([r, g, b, a], axis=-1)


def pack_metallic_smoothness(metallic_01, smoothness_01):
    r = np.clip(metallic_01 * 255.0, 0, 255).astype(np.uint8)
    a = np.clip(smoothness_01 * 255.0, 0, 255).astype(np.uint8)
    z = np.zeros_like(r)
    return np.stack([r, z, z, a], axis=-1)


def tileable_noise(size, seed, freq_x=16, freq_y=16):
    rng = np.random.default_rng(seed)
    grid = rng.random((freq_y, freq_x), dtype=np.float32)
    # Bilinear periodic upsampling
    y = np.linspace(0, freq_y, size, endpoint=False)
    x = np.linspace(0, freq_x, size, endpoint=False)
    y0 = np.floor(y).astype(int) % freq_y
    x0 = np.floor(x).astype(int) % freq_x
    y1 = (y0 + 1) % freq_y
    x1 = (x0 + 1) % freq_x
    fy = (y - np.floor(y))[:, None]
    fx = (x - np.floor(x))[None, :]
    # Smoothstep for organic feel
    fy = fy * fy * (3.0 - 2.0 * fy)
    fx = fx * fx * (3.0 - 2.0 * fx)
    v00 = grid[y0[:, None], x0[None, :]]
    v10 = grid[y0[:, None], x1[None, :]]
    v01 = grid[y1[:, None], x0[None, :]]
    v11 = grid[y1[:, None], x1[None, :]]
    top = v00 * (1.0 - fx) + v10 * fx
    bot = v01 * (1.0 - fx) + v11 * fx
    return top * (1.0 - fy) + bot * fy


# 1. Brushed Metal (anisotropic fine streaks for steel, copper, brass)
print("Generating BrushedMetal PBR maps...")
streak_fine = tileable_noise(SIZE, 101, freq_x=6, freq_y=180)
streak_med  = tileable_noise(SIZE, 102, freq_x=4, freq_y=72)
micro_grain = tileable_noise(SIZE, 103, freq_x=96, freq_y=96)
h_metal = 0.58 * streak_fine + 0.30 * streak_med + 0.12 * micro_grain
write_png_rgba(os.path.join(OUT_DIR, "T_BrushedMetal_N.png"), height_to_normal(h_metal, strength=1.4))
# Metallic ~0.92, Smoothness varies softly 0.62..0.80 along brush lines!
ms_metal = pack_metallic_smoothness(
    np.full((SIZE, SIZE), 0.92, dtype=np.float32),
    0.64 + 0.16 * h_metal
)
write_png_rgba(os.path.join(OUT_DIR, "T_BrushedMetal_MS.png"), ms_metal)

# 2. Knurled Soft-Touch Rubber Grip (crisp diamond tactile grip pattern)
print("Generating KnurledRubber PBR maps...")
u = np.linspace(0, 1, SIZE, endpoint=False)[None, :]
v = np.linspace(0, 1, SIZE, endpoint=False)[:, None]
k_freq = 24.0
d1 = np.abs(((u + v) * k_freq) % 1.0 - 0.5) * 2.0
d2 = np.abs(((u - v) * k_freq) % 1.0 - 0.5) * 2.0
pyramid = np.minimum(d1, d2)
pyramid = np.clip(pyramid * 1.35, 0.0, 1.0)  # flat-topped Pixar rubber diamonds
rubber_grain = tileable_noise(SIZE, 201, freq_x=128, freq_y=128)
h_rubber = 0.85 * pyramid + 0.15 * rubber_grain
write_png_rgba(os.path.join(OUT_DIR, "T_KnurledRubber_N.png"), height_to_normal(h_rubber, strength=3.4))
# Matte rubber: Metallic 0.0, Smoothness 0.16 in grooves -> 0.30 on raised tips
ms_rubber = pack_metallic_smoothness(
    np.zeros((SIZE, SIZE), dtype=np.float32),
    0.14 + 0.18 * pyramid
)
write_png_rgba(os.path.join(OUT_DIR, "T_KnurledRubber_MS.png"), ms_rubber)

# 3. Pixar Satin Soft-Touch Ceramic / Polymer Shell (subtle micro-stipple so surfaces feel tactile, not raw CG)
print("Generating SoftTouchPlastic PBR maps...")
n1 = tileable_noise(SIZE, 301, freq_x=128, freq_y=128)
n2 = tileable_noise(SIZE, 302, freq_x=48, freq_y=48)
n3 = tileable_noise(SIZE, 303, freq_x=16, freq_y=16)
h_plastic = 0.50 * n1 + 0.30 * n2 + 0.20 * n3
write_png_rgba(os.path.join(OUT_DIR, "T_SoftTouchPlastic_N.png"), height_to_normal(h_plastic, strength=0.65))
ms_plastic = pack_metallic_smoothness(
    np.full((SIZE, SIZE), 0.05, dtype=np.float32),
    0.58 + 0.12 * n3 - 0.06 * n1
)
write_png_rgba(os.path.join(OUT_DIR, "T_SoftTouchPlastic_MS.png"), ms_plastic)

# 4. Woven Ripstop Nylon (for Beacon Flag Banner)
print("Generating WovenNylon PBR maps...")
w_freq = 48.0
weave_x = 0.5 + 0.5 * np.sin(2.0 * np.pi * u * w_freq)
weave_y = 0.5 + 0.5 * np.sin(2.0 * np.pi * v * w_freq)
rip_x = (np.abs((u * 8.0) % 1.0 - 0.5) < 0.05).astype(np.float32)
rip_y = (np.abs((v * 8.0) % 1.0 - 0.5) < 0.05).astype(np.float32)
h_nylon = 0.38 * weave_x + 0.38 * weave_y + 0.24 * np.maximum(rip_x, rip_y)
write_png_rgba(os.path.join(OUT_DIR, "T_WovenNylon_N.png"), height_to_normal(h_nylon, strength=1.5))

# 5. Kraft Cardboard (for Electrical Tape Core)
print("Generating KraftCardboard PBR maps...")
f1 = tileable_noise(SIZE, 401, freq_x=96, freq_y=32)
f2 = tileable_noise(SIZE, 402, freq_x=24, freq_y=96)
f3 = tileable_noise(SIZE, 403, freq_x=12, freq_y=12)
h_kraft = 0.45 * f1 + 0.35 * f2 + 0.20 * f3
write_png_rgba(os.path.join(OUT_DIR, "T_KraftCardboard_N.png"), height_to_normal(h_kraft, strength=1.8))
# Warm fibrous kraft albedo
r = np.clip((0.70 + 0.12 * (h_kraft - 0.5)) * 255.0, 0, 255).astype(np.uint8)
g = np.clip((0.54 + 0.10 * (h_kraft - 0.5)) * 255.0, 0, 255).astype(np.uint8)
b = np.clip((0.36 + 0.08 * (h_kraft - 0.5)) * 255.0, 0, 255).astype(np.uint8)
a = np.full_like(r, 255)
write_png_rgba(os.path.join(OUT_DIR, "T_KraftCardboard_A.png"), np.stack([r, g, b, a], axis=-1))

print("ALL HERO PBR TEXTURES GENERATED:", sorted(os.listdir(OUT_DIR)))
