"""Renders Folio's icons from the SVG sources in assets/brand to multi-size .ico files (ADR 0730).

Run from the repo root (build-time only; nothing here ships):

    uv run --no-project --with resvg-py==0.5.0 --with pillow==13.0.0 python -I tools/brand/render_icons.py

Sizes 16-32 come from the *-small.svg variant (simplified for legibility), 40-256 from the full drawing.
The output is committed (src/Folio.App.Wpf/Assets/*.ico) so builds do not need Python.
"""

import io
import pathlib
import sys

import resvg_py
from PIL import Image

ROOT = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 else ".").resolve()
BRAND = ROOT / "assets" / "brand"
OUT = ROOT / "src" / "Folio.App.Wpf" / "Assets"
SMALL = [16, 20, 24, 32]
LARGE = [40, 48, 64, 256]
ICONS = {"Folio.ico": "folio-app", "Markdown.ico": "folio-markdown", "Html.ico": "folio-html", "Latex.ico": "folio-latex", "Text.ico": "folio-text"}


def render(svg_path: pathlib.Path, size: int) -> Image.Image:
    svg = svg_path.read_text(encoding="utf-8")
    png = bytes(resvg_py.svg_to_bytes(svg_string=svg, width=size, height=size))
    return Image.open(io.BytesIO(png)).convert("RGBA")


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    for ico_name, stem in ICONS.items():
        images = [render(BRAND / f"{stem}-small.svg", s) for s in SMALL]
        images += [render(BRAND / f"{stem}.svg", s) for s in LARGE]
        largest = images[-1]
        # Pillow writes one entry per size; append_images supplies the hand-picked image for each size
        # instead of a downscale of the largest.
        largest.save(OUT / ico_name, format="ICO", sizes=[(s, s) for s in SMALL + LARGE], append_images=images[:-1])
        render(BRAND / f"{stem}.svg", 256).save(BRAND / f"{stem}-256.png")
        print(f"{ico_name}: {', '.join(str(s) for s in SMALL + LARGE)}")


if __name__ == "__main__":
    main()
