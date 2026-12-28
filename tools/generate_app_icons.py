from PIL import Image, ImageDraw
import os

# Draw at 4x resolution, then downsample each ICO frame independently.
SCALE = 4
BASE = 256
SIZES = [(256, 256), (128, 128), (64, 64), (48, 48), (40, 40), (32, 32), (24, 24), (16, 16)]

def rounded(draw, box, radius, fill):
    draw.rounded_rectangle(tuple(v * SCALE for v in box), radius=radius * SCALE, fill=fill)

def make_icon(kind, output):
    n = BASE * SCALE
    image = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    d = ImageDraw.Draw(image)

    # Opaque, edge-to-edge tile: no transparent inset that makes the glyph
    # look tiny in the Windows 10 taskbar.
    if kind == "SHELL":
        rounded(d, (5, 5, 251, 251), 48, (48, 37, 142, 255))
        rounded(d, (9, 9, 247, 247), 43, (111, 77, 245, 255))
        # Oversized PowerShell chevron and prompt bar.
        d.line([(48, 64), (139, 128), (48, 192)], fill=(255,255,255,255),
               width=31, joint="curve")
        rounded(d, (137, 164, 222, 198), 13, (255,255,255,255))
        # Small cyan accent makes the silhouette distinct at 16/24 px.
        rounded(d, (198, 35, 225, 48), 6, (107, 235, 255, 255))
    else:
        rounded(d, (5, 5, 251, 251), 48, (0, 76, 166, 255))
        rounded(d, (9, 9, 247, 247), 43, (0, 174, 215, 255))
        # Large terminal panel with a bold prompt; minimize fine details.
        rounded(d, (22, 27, 234, 229), 29, (8, 29, 57, 255))
        d.line([(59, 83), (119, 128), (59, 174)], fill=(255,255,255,255),
               width=24, joint="curve")
        rounded(d, (130, 165, 203, 190), 10, (255,255,255,255))
        # A thick top bar, not tiny traffic-light dots.
        rounded(d, (43, 43, 213, 59), 7, (110, 221, 255, 255))

    # Render all sizes from the high-resolution master, preserving alpha.
    frames = {}
    for size, _ in SIZES:
        frames[size] = image.resize((size, size), Image.Resampling.LANCZOS)
    frames[256].save(output, format="ICO", sizes=SIZES)

os.makedirs("PowerShellEnhancedManager/src/Assets", exist_ok=True)
os.makedirs("CMDEnhancedManager/CMDEnhancedManager/Assets", exist_ok=True)
make_icon("SHELL", "PowerShellEnhancedManager/src/Assets/SHELL.ico")
make_icon("CMD", "CMDEnhancedManager/CMDEnhancedManager/Assets/CMD.ico")
