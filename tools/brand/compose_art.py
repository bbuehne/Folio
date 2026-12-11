"""Composes the README banner and the Velopack installer splash from the generated plates and the real icon (ADR 0730).

Run from the repo root (build-time only):

    uv run --no-project --with resvg-py==0.5.0 --with pillow==13.0.0 python -I tools/brand/compose_art.py
"""

import io
import pathlib

import resvg_py
from PIL import Image, ImageFilter

BRAND = pathlib.Path("assets/brand").resolve()


def icon(size: int) -> Image.Image:
    svg = (BRAND / "folio-app.svg").read_text(encoding="utf-8")
    return Image.open(io.BytesIO(bytes(resvg_py.svg_to_bytes(svg_string=svg, width=size, height=size)))).convert("RGBA")


def with_shadow(base: Image.Image, art: Image.Image, at: tuple[int, int], blur: int, offset: int) -> None:
    alpha = art.getchannel("A")
    shadow = Image.new("RGBA", art.size, (0, 0, 0, 0))
    shadow.putalpha(alpha.point(lambda a: a * 90 // 255))
    pad = blur * 3
    canvas = Image.new("RGBA", (art.width + 2 * pad, art.height + 2 * pad), (0, 0, 0, 0))
    canvas.alpha_composite(shadow, (pad, pad))
    canvas = canvas.filter(ImageFilter.GaussianBlur(blur))
    base.alpha_composite(canvas, (at[0] - pad, at[1] - pad + offset))
    base.alpha_composite(art, at)


def banner() -> None:
    plate = Image.open(BRAND / "plates" / "banner-plate.png").convert("RGBA")
    plate = plate.crop((0, 56, 1536, 456)).resize((1280, 333), Image.LANCZOS)  # 1536x400 band, then README width
    art = icon(208)
    with_shadow(plate, art, ((plate.width - art.width) // 2, (plate.height - art.height) // 2), 14, 8)
    plate.convert("RGB").save(BRAND / "readme-banner.png", optimize=True)


def splash() -> None:
    plate = Image.open(BRAND / "plates" / "splash-plate.png").convert("RGBA").resize((600, 400), Image.LANCZOS)
    art = icon(176)
    with_shadow(plate, art, ((plate.width - art.width) // 2, (plate.height - art.height) // 2 - 16), 12, 6)
    plate.convert("RGB").save(BRAND / "installer-splash.png", optimize=True)


if __name__ == "__main__":
    banner()
    splash()
    print("readme-banner.png, installer-splash.png")
