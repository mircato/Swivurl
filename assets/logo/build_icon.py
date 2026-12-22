"""Render the logo SVGs and pack them into Swivurl.ico.

Sizes up to 32 px use the small design (swivurl-small.svg: thicker strokes, larger arrowhead);
larger sizes use the full one (swivurl.svg). The logo has no background of its own.
tile/ holds the same logo on a cream tile, for places with a coloured background.
Earlier logos are kept in stripes/ and bird/; nothing is built from them.
Draws with Pillow, so it understands only what the logo uses: rect, circle, rotated
ellipse, paths with absolute M/L/H/V/C/Z, stroked paths, and one clipPath per group.
Shapes are drawn at 1024 px and scaled down, which smooths the edges.
Run: python assets/logo/build_icon.py
"""
import io
import math
import re
import struct
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
RENDER = 1024
SMALL = [16, 20, 24, 32]
LARGE = [40, 48, 64, 96, 128, 256]
TARGETS = [ROOT / "src/Swivurl.App/Assets/Swivurl.ico", ROOT / "src/Swivurl.Launcher/Swivurl.ico"]


NS = "{http://www.w3.org/2000/svg}"


def _num(e, k, d=0.0):
    return float(e.get(k, d))


def _path_points(d: str, k: float) -> list[list[tuple[float, float]]]:
    """Absolute M/L/H/V/C/Z only: the subset the logo uses. Curves are sampled."""
    toks = re.findall(r"[MLHVCZ]|-?\d*\.?\d+", d)
    subs, cur, x, y, i, cmd = [], [], 0.0, 0.0, 0, None
    while i < len(toks):
        if toks[i].isalpha():
            cmd = toks[i]; i += 1
            if cmd == "Z":
                if cur: subs.append(cur); cur = []
                continue
        n = lambda j: float(toks[i + j])
        if cmd == "M":
            if cur: subs.append(cur)
            x, y = n(0), n(1); cur = [(x, y)]; i += 2; cmd = "L"
        elif cmd == "L":
            x, y = n(0), n(1); cur.append((x, y)); i += 2
        elif cmd == "H":
            x = n(0); cur.append((x, y)); i += 1
        elif cmd == "V":
            y = n(0); cur.append((x, y)); i += 1
        elif cmd == "C":
            x1, y1, x2, y2, x3, y3 = (n(j) for j in range(6))
            for s in range(1, 33):
                t = s / 32; u = 1 - t
                cur.append((u**3 * x + 3 * u * u * t * x1 + 3 * u * t * t * x2 + t**3 * x3,
                            u**3 * y + 3 * u * u * t * y1 + 3 * u * t * t * y2 + t**3 * y3))
            x, y = x3, y3; i += 6
    if cur: subs.append(cur)
    return [[(px * k, py * k) for px, py in s] for s in subs]


def _shape_mask(e, k: float) -> Image.Image:
    m = Image.new("L", (RENDER, RENDER), 0)
    dr = ImageDraw.Draw(m)
    tag = e.tag.replace(NS, "")
    if tag == "rect":
        x, y, w, h = (_num(e, a) * k for a in ("x", "y", "width", "height"))
        dr.rounded_rectangle((x, y, x + w, y + h), radius=_num(e, "rx") * k, fill=255)
    elif tag == "circle":
        cx, cy, r = (_num(e, a) * k for a in ("cx", "cy", "r"))
        dr.ellipse((cx - r, cy - r, cx + r, cy + r), fill=255)
    elif tag == "ellipse":
        cx, cy, rx, ry = (_num(e, a) for a in ("cx", "cy", "rx", "ry"))
        rot = re.match(r"rotate\((-?[\d.]+)", e.get("transform", "rotate(0"))
        a = math.radians(float(rot.group(1)))
        pts = []
        for s in range(360):
            t = math.radians(s)
            px, py = rx * math.cos(t), ry * math.sin(t)
            pts.append(((cx + px * math.cos(a) - py * math.sin(a)) * k, (cy + px * math.sin(a) + py * math.cos(a)) * k))
        dr.polygon(pts, fill=255)
    elif tag == "path" and e.get("fill", "#000") != "none" and not e.get("stroke"):
        for sub in _path_points(e.get("d"), k):
            if len(sub) > 2:
                dr.polygon(sub, fill=255)
    return m


def _stroke_mask(e, k: float) -> Image.Image:
    m = Image.new("L", (RENDER, RENDER), 0)
    dr = ImageDraw.Draw(m)
    w = _num(e, "stroke-width", 1) * k
    # Pillow's thick lines leave cracks on curves, so a round pen is moved along the path instead.
    # That also gives the round caps and joins.
    for sub in _path_points(e.get("d"), k):
        for (x0, y0), (x1, y1) in zip(sub, sub[1:]):
            steps = max(1, math.ceil(math.hypot(x1 - x0, y1 - y0)))
            for i in range(steps + 1):
                px, py = x0 + (x1 - x0) * i / steps, y0 + (y1 - y0) * i / steps
                dr.ellipse((px - w / 2, py - w / 2, px + w / 2, py + w / 2), fill=255)
    return m


def render(svg: Path, out: Path) -> Image.Image:
    root = ET.parse(svg).getroot()
    k = RENDER / float(root.get("viewBox").split()[2])
    clips = {}
    for cp in root.iter(NS + "clipPath"):
        m = Image.new("L", (RENDER, RENDER), 0)
        for child in cp:
            m = ImageChops.lighter(m, _shape_mask(child, k))
        clips[cp.get("id")] = m

    img = Image.new("RGBA", (RENDER, RENDER), (0, 0, 0, 0))

    def draw(e, clip=None):
        tag = e.tag.replace(NS, "")
        if tag == "g":
            ref = re.search(r"#([\w-]+)", e.get("clip-path", ""))
            for child in e:
                draw(child, clips[ref.group(1)] if ref else clip)
            return
        if tag not in ("rect", "circle", "ellipse", "path"):
            return
        if e.get("stroke"):
            mask, color = _stroke_mask(e, k), e.get("stroke")
        else:
            mask, color = _shape_mask(e, k), e.get("fill", "#000000")
        if clip is not None:
            mask = ImageChops.multiply(mask, clip)
        img.paste(Image.new("RGBA", img.size, color), (0, 0), mask)

    for e in root:
        if e.tag != NS + "defs":
            draw(e)
    img.save(out)
    return img


def ico(images: dict[int, Image.Image]) -> bytes:
    sizes = sorted(images)
    blobs = []
    for s in sizes:
        buf = io.BytesIO()
        images[s].save(buf, "PNG", optimize=True)
        blobs.append(buf.getvalue())
    head = struct.pack("<HHH", 0, 1, len(sizes))
    offset = 6 + 16 * len(sizes)
    entries = b""
    for s, blob in zip(sizes, blobs):
        entries += struct.pack("<BBBBHHII", s % 256, s % 256, 0, 0, 1, 32, len(blob), offset)
        offset += len(blob)
    return head + entries + b"".join(blobs)


def main() -> None:
    full = render(HERE / "swivurl.svg", HERE / "swivurl-1024.png")
    small = render(HERE / "swivurl-small.svg", HERE / "swivurl-small-1024.png")
    images = {s: small.resize((s, s), Image.LANCZOS) for s in SMALL}
    images |= {s: full.resize((s, s), Image.LANCZOS) for s in LARGE}
    data = ico(images)
    for t in TARGETS:
        t.write_bytes(data)
        print(f"wrote {t} ({len(data)} bytes)")
    # The setup window shows the logo large; an .ico tops out at 256 px and draws blurry when scaled.
    logo = ROOT / "src/Swivurl.App/Assets/Logo.png"
    full.resize((256, 256), Image.LANCZOS).save(logo, optimize=True)
    print(f"wrote {logo}")
    # Preview strip of every size on light and dark, for checking by eye.
    strip = Image.new("RGBA", (sum(SMALL + LARGE) + 10 * 11, 266 * 2), (243, 243, 243, 255))
    strip.paste((32, 32, 32, 255), (0, 266, strip.width, 266 * 2))
    x = 10
    for s in SMALL + LARGE:
        for bottom in (266, 266 * 2):
            strip.alpha_composite(images[s], (x, bottom - s - 5))
        x += s + 10
    strip.save(HERE / "preview-sizes.png")


if __name__ == "__main__":
    sys.exit(main())
