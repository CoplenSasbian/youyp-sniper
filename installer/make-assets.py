# -*- coding: utf-8 -*-
import os
from PIL import Image, ImageDraw

base = os.path.join(os.path.dirname(os.path.abspath(__file__)), "staging")
os.makedirs(base, exist_ok=True)

# 图标：深色圆角方块 + 强调色准星
sizes = [16, 24, 32, 48, 64, 128, 256]
img = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
d.rounded_rectangle([8, 8, 248, 248], radius=44, fill=(30, 30, 30, 255))
d.ellipse([60, 60, 196, 196], outline=(15, 108, 216, 255), width=14)
d.line([128, 34, 128, 74], fill=(255, 255, 255, 255), width=12)
d.line([128, 182, 128, 222], fill=(255, 255, 255, 255), width=12)
d.line([34, 128, 74, 128], fill=(255, 255, 255, 255), width=12)
d.line([182, 128, 222, 128], fill=(255, 255, 255, 255), width=12)
d.ellipse([112, 112, 144, 144], fill=(255, 107, 91, 255))
img.save(os.path.join(base, "app.ico"), sizes=[(s, s) for s in sizes])

rtf = r"""{\rtf1\ansi\ansicpg936\deff0{\fonttbl{\f0\fnil\fcharset134 \'cb\'ce\'cc\'e5;}}
\viewkind4\uc1\pard\f0\fs20
\b \'d3\'c6\'d3\'c6\'d3\'d0\'c6\'b7\'c3\'e2\'b7\'d1\'d7\'e2\'be\'d1\'bb\'f7\'d6\'fa\'ca\'d6\b0\par
\b0\par
1. \'b1\'be\'c8\'ed\'bc\'fe\'bd\'f6\'b9\'a9\'b8\'f6\'c8\'cb\'d1\'a7\'cf\'b0\'d3\'c3\'cd\'be\'a3\'ac\'c7\'eb\'d7\'f1\'ca\'d8\'c6\'bd\'cc\'a8\'d0\'ad\'d2\'e9\'a1\'a3\par
2. \'b2\'bb\'b0\'fc\'ba\'ac\'c8\'ce\'ba\'ce\'d3\'eb\'b1\'be\'c8\'ed\'bc\'fe\'b4\'f2\'b0\'fc\'b5\'c4\'b5\'da\'c8\'fd\'b7\'bd\'d7\'e9\'bc\'fe\'a1\'a3\par
3. \'ca\'b9\'d3\'c3\'b1\'be\'c8\'ed\'bc\'fe\'cb\'f9\'b2\'fa\'c9\'fa\'b5\'c4\'ba\'f3\'b9\'fb\'d3\'c9\'ca\'b9\'d3\'c3\'d5\'df\'d7\'d4\'d0\'d0\'b3\'d0\'b5\'a3\'a1\'a3\par
\par
\'b0\'b2\'d7\'b0\'d0\'e8\'d2\'aa .NET 10 \'d7\'c0\'c3\'e6\'d4\'cb\'d0\'d0\'ca\'b1\'a1\'a3\par
}"""
open(os.path.join(base, "license.rtf"), "w", encoding="ascii", errors="ignore").write(rtf)
print("assets ok", os.listdir(base))