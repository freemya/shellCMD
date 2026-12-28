from PIL import Image, ImageDraw
import os

def make_icon(kind, output):
    size = 256
    image = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    px = image.load()
    radius = 48
    for y in range(size):
        for x in range(size):
            cx = min(max(x, radius), size - radius - 1)
            cy = min(max(y, radius), size - radius - 1)
            if (x-cx)**2 + (y-cy)**2 <= radius**2:
                t = (x + y) / (2 * (size - 1))
                if kind == "SHELL":
                    a, b = (120, 75, 255), (35, 28, 160)
                else:
                    a, b = (0, 205, 235), (0, 75, 190)
                px[x, y] = tuple(round(a[i]*(1-t) + b[i]*t) for i in range(3)) + (255,)
    draw = ImageDraw.Draw(image)
    if kind == "SHELL":
        # Enlarge the command glyph so it remains legible at taskbar icon sizes.
        draw.line([(54, 66), (142, 128), (54, 190)], fill="white", width=32, joint="curve")
        draw.rounded_rectangle((142, 166, 222, 198), radius=14, fill="white")
    else:
        # Use nearly the full icon canvas; keep the terminal prompt bold at 16-32 px.
        draw.rounded_rectangle((20, 24, 236, 232), radius=28, fill=(240, 247, 255, 255))
        draw.ellipse((40, 43, 64, 67), fill=(255, 70, 90, 255))
        draw.ellipse((78, 43, 102, 67), fill=(255, 190, 40, 255))
        draw.ellipse((116, 43, 140, 67), fill=(35, 205, 110, 255))
        draw.rounded_rectangle((36, 82, 220, 216), radius=14, fill=(9, 28, 58, 255))
        draw.line([(62, 111), (108, 149), (62, 187)], fill="white", width=20, joint="curve")
        draw.rounded_rectangle((124, 178, 190, 198), radius=9, fill="white")
    image.save(output, format="ICO", sizes=[(256,256), (128,128), (64,64), (48,48), (32,32), (16,16)])

os.makedirs("PowerShellEnhancedManager/src/Assets", exist_ok=True)
os.makedirs("CMDEnhancedManager/CMDEnhancedManager/Assets", exist_ok=True)

make_icon("SHELL", "PowerShellEnhancedManager/src/Assets/SHELL.ico")
make_icon("CMD", "CMDEnhancedManager/CMDEnhancedManager/Assets/CMD.ico")
