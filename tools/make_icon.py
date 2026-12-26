"""Generate the DSH Mover application icon.

This is a development-time helper. It requires Pillow (PIL).
Usage: python tools/make_icon.py
"""

from pathlib import Path

from PIL import Image, ImageDraw


def rounded_mask(size: int, radius: int) -> Image.Image:
    mask = Image.new("L", (size, size), 0)
    draw = ImageDraw.Draw(mask)
    draw.rounded_rectangle((12, 12, size - 13, size - 13), radius=radius, fill=255)
    return mask


def main() -> None:
    size = 256
    top = (59, 130, 246)
    bottom = (29, 78, 216)

    gradient = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    pixels = gradient.load()
    for y in range(size):
        ratio = y / (size - 1)
        color = tuple(round(top[i] + (bottom[i] - top[i]) * ratio) for i in range(3))
        for x in range(size):
            pixels[x, y] = color + (255,)

    base = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    base.paste(gradient, (0, 0), rounded_mask(size, 52))
    draw = ImageDraw.Draw(base)

    # Move arrow.
    draw.rounded_rectangle((64, 78, 168, 98), radius=10, fill=(255, 255, 255, 255))
    draw.polygon([(160, 58), (206, 88), (160, 118)], fill=(255, 255, 255, 255))

    # A simple drive, the thing the data is moving away from.
    draw.rounded_rectangle((48, 138, 208, 202), radius=18, fill=(255, 255, 255, 255))
    draw.rounded_rectangle((64, 151, 192, 161), radius=5, fill=(30, 64, 175, 255))
    draw.ellipse((178, 176, 192, 190), fill=(245, 158, 11, 255))

    output = Path(__file__).resolve().parent.parent / "assets" / "icon.ico"
    output.parent.mkdir(parents=True, exist_ok=True)
    base.save(output, format="ICO", sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
    print(f"wrote {output}")


if __name__ == "__main__":
    main()
