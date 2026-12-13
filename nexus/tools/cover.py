"""Nexus cover for DoW4 Scheme Picker: the lobby screenshot on a dark 1920x1080 canvas, everything outside the SCHEME
column and its open list dimmed, a small title above.

  py -I cover.py <screenshot.png> <out.png>
"""
import sys
from PIL import Image, ImageDraw, ImageFilter, ImageFont

W, H = 1920, 1080
SRC, OUT = sys.argv[1], sys.argv[2]

shot = Image.open(SRC).convert("RGB")
sw, sh = shot.size  # 1645 x 681

# Spotlight in screenshot pixels (measured: list 427..800 x 191..650, Scheme cell 431..623).
column = (420, 26, 632, 192)
dropdown = (420, 186, 807, 657)

mask = Image.new("L", (sw, sh), 0)
md = ImageDraw.Draw(mask)
md.rectangle(column, fill=255)
md.rectangle(dropdown, fill=255)
mask = mask.filter(ImageFilter.GaussianBlur(5))
dim = Image.eval(shot, lambda v: int(v * 0.42))
lit = Image.composite(shot, dim, mask)

# Scale to 1800 wide.
scale = 1800 / sw
tw, th = round(sw * scale), round(sh * scale)
lit = lit.resize((tw, th), Image.LANCZOS)

# Background: dark vertical gradient.
bg = Image.new("RGB", (W, H))
top, bottom = (22, 24, 28), (7, 8, 10)
bd = ImageDraw.Draw(bg)
for y in range(H):
  t = y / (H - 1)
  bd.line([(0, y), (W, y)], fill=tuple(round(top[i] + (bottom[i] - top[i]) * t) for i in range(3)))

x0 = (W - tw) // 2
y0 = 214

# Soft shadow under the screenshot.
shadow = Image.new("L", (W, H), 0)
ImageDraw.Draw(shadow).rectangle((x0 + 6, y0 + 10, x0 + tw + 6, y0 + th + 10), fill=170)
shadow = shadow.filter(ImageFilter.GaussianBlur(14))
bg = Image.composite(Image.new("RGB", (W, H), (0, 0, 0)), bg, shadow)
bg.paste(lit, (x0, y0))

d = ImageDraw.Draw(bg)
gold = (150, 124, 70)
d.rectangle((x0 - 1, y0 - 1, x0 + tw, y0 + th), outline=(52, 50, 46))

# Gold frame around the open list, in canvas pixels.
fx0, fy0 = x0 + round(dropdown[0] * scale) + 2, y0 + round(dropdown[1] * scale) + 2
fx1, fy1 = x0 + round(dropdown[2] * scale) - 2, y0 + round(dropdown[3] * scale) - 2
d.rectangle((fx0, fy0, fx1, fy1), outline=gold, width=2)

# Title.
font = ImageFont.truetype("C:/Windows/Fonts/bahnschrift.ttf", 56)
try:
  font.set_variation_by_name("SemiBold")
except Exception:
  pass
title = "DoW4 Scheme Picker"
d.text((x0, 96), title, font=font, fill=(232, 226, 212))
tb = d.textbbox((x0, 96), title, font=font)
d.rectangle((x0, tb[3] + 16, x0 + 96, tb[3] + 19), fill=gold)

bg.save(OUT, optimize=True)
print(OUT, bg.size, "shot at", (x0, y0, x0 + tw, y0 + th), "scale", round(scale, 4))
