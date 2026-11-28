"""Undoes the extra sRGB encoding in UTM's screen captures: shot-fix.py <png>...

A GDI window filled with #070512 captures as #2E264B and #1C1C1C as #5D5D5D, which is the
sRGB curve applied to values that were already sRGB. Decoding once gives the real colors.
"""
import sys

from PIL import Image


def decode(value: int) -> int:
    c = value / 255
    linear = c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    return round(linear * 255)


TABLE = [decode(v) for v in range(256)]

for path in sys.argv[1:]:
    image = Image.open(path).convert("RGB")
    image.point(TABLE * 3).save(path)
