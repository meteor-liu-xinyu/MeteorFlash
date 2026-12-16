"""重新生成 app.ico：深色圆角块 + 细描边 + 白色「文A」，与划词助手工具条按钮同款。
用法：python tools/make-icon.py [preview.png]
"""
import sys
from PIL import Image, ImageDraw, ImageFont

OUT = r"D:\Programs\MeteorFlash\src\MeteorFlash.App\Assets\app.ico"
SIZES = [16, 24, 32, 48, 64, 128, 256]
SS = 8  # 超采样倍数

BG = (0x2B, 0x2B, 0x2B, 255)
BORDER = (0x4B, 0x4B, 0x4B, 255)
FG = (0xF2, 0xF2, 0xF2, 255)

FONT_ZH = r"C:\Windows\Fonts\msyhbd.ttc"
FONT_EN = r"C:\Windows\Fonts\segoeuib.ttf"


def render(size: int) -> Image.Image:
    s = size * SS
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    m = round(0.035 * s)
    box = (m, m, s - m, s - m)
    rad = round(0.24 * (s - 2 * m))
    bw = max(SS, round(0.04 * (s - 2 * m)))
    d.rounded_rectangle(box, radius=rad, fill=BG, outline=BORDER, width=bw)

    fz = ImageFont.truetype(FONT_ZH, round(0.44 * s))
    fe = ImageFont.truetype(FONT_EN, round(0.43 * s))
    d.text((0.385 * s, 0.385 * s), "文", font=fz, fill=FG, anchor="mm")
    d.text((0.625 * s, 0.63 * s), "A", font=fe, fill=FG, anchor="mm")
    return img.resize((size, size), Image.LANCZOS)


imgs = [render(sz) for sz in SIZES]
big = imgs[-1]
big.save(OUT, format="ICO", sizes=[(sz, sz) for sz in SIZES], append_images=imgs[:-1])
big.save(r"D:\Programs\MeteorFlash\spikes\app-render\ico-new.png")
# 16/32 放大预览
strip = Image.new("RGBA", (16 * 8 + 32 * 8 + 48 * 8 + 40, 48 * 8), (0x20, 0x20, 0x20, 255))
x = 8
for idx in (0, 2, 3):
    im = imgs[idx].resize((SIZES[idx] * 8, SIZES[idx] * 8), Image.NEAREST)
    strip.alpha_composite(im, (x, 32 * 8 - im.height // 2 if im.height < 48 * 8 else 0))
    x += im.width + 8
strip.save(r"D:\Programs\MeteorFlash\spikes\app-render\ico-new-sizes.png")
if len(sys.argv) > 1:
    big.save(sys.argv[1])
print("ok", OUT)
