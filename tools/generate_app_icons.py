from PIL import Image, ImageDraw\nimport os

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
        draw.line([(72, 78), (126, 128), (72, 178)], fill="white", width=24, joint="curve")
        draw.rounded_rectangle((139, 163, 201, 185), radius=10, fill="white")
    else:
        draw.rounded_rectangle((44, 52, 212, 204), radius=23, fill=(240, 247, 255, 255))
        draw.ellipse((62, 69, 82, 89), fill=(255, 70, 90, 255))
        draw.ellipse((94, 69, 114, 89), fill=(255, 190, 40, 255))
        draw.ellipse((126, 69, 146, 89), fill=(35, 205, 110, 255))
        draw.rounded_rectangle((60, 105, 196, 187), radius=11, fill=(9, 28, 58, 255))
        draw.line([(82, 124), (105, 146), (82, 168)], fill="white", width=13, joint="curve")
        draw.rounded_rectangle((119, 162, 165, 175), radius=6, fill="white")
    image.save(output, format="ICO", sizes=[(256,256), (128,128), (64,64), (48,48), (32,32), (16,16)])

os.makedirs("PowerShellEnhancedManager/src/Assets", exist_ok=True)\nos.makedirs("CMDEnhancedManager/CMDEnhancedManager/Assets", exist_ok=True)\n\nmake_icon("SHELL", "PowerShellEnhancedManager/src/Assets/SHELL.ico")
make_icon("CMD", "CMDEnhancedManager/CMDEnhancedManager/Assets/CMD.ico")
