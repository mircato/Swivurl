"""Builds the README pictures in docs/images from app captures.

    python build/readme_images.py <captures-dir>

<captures-dir> holds picker-Dark.png, picker-Light.png, picker-ar.png and settings-Dark/, settings-Light/
as written by the app's capture mode (SWIVURL_CAPTURE, SWIVURL_CAPTURE_SETTINGS) from a sandbox with
sample rules and history, so no real data ends up in the pictures.
"""
import math
import sys
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "docs" / "images"
LOGO = ROOT / "assets" / "logo" / "swivurl-1024.png"
FONTS = Path("C:/Windows/Fonts")

CREAM = (232, 217, 181)
CREAM_DARK = (221, 203, 160)
INK = (30, 30, 30)
TEAL = (0, 166, 166)


def font(name: str, size: int) -> ImageFont.FreeTypeFont:
    return ImageFont.truetype(str(FONTS / name), size)


def rounded(img: Image.Image, radius: int) -> Image.Image:
    mask = Image.new("L", img.size, 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, img.width - 1, img.height - 1), radius, fill=255)
    out = img.convert("RGBA")
    out.putalpha(ImageChops.multiply(out.getchannel("A"), mask))
    return out


def shadowed(img: Image.Image, blur: int = 28, offset: int = 14, opacity: int = 90) -> Image.Image:
    """Puts the picture on a transparent canvas with a soft drop shadow."""
    pad = blur * 2
    canvas = Image.new("RGBA", (img.width + pad * 2, img.height + pad * 2), (0, 0, 0, 0))
    shadow = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    alpha = img.getchannel("A").point(lambda a: a * opacity // 255)
    shadow.paste((0, 0, 0, 255), (pad, pad + offset), alpha)
    shadow = shadow.filter(ImageFilter.GaussianBlur(blur))
    canvas.alpha_composite(shadow)
    canvas.alpha_composite(img, (pad, pad))
    return canvas


def bordered(img: Image.Image, radius: int, dark: bool) -> Image.Image:
    img = rounded(img, radius)
    ImageDraw.Draw(img).rounded_rectangle((0, 0, img.width - 1, img.height - 1), radius,
                                          outline=(70, 70, 70, 255) if dark else (210, 210, 210, 255), width=2)
    return img


def crop_settings(path: Path) -> Image.Image:
    """Cuts the empty space under a settings page (capture mode makes the window very tall)."""
    img = Image.open(path).convert("RGB")
    bg = img.getpixel((img.width - 60, img.height - 40))
    bottom = 0
    for y in range(img.height - 1, 0, -1):
        row = [img.getpixel((x, y)) for x in range(340, img.width - 50, 6)]
        if any(sum(abs(a - b) for a, b in zip(p, bg)) > 30 for p in row):
            bottom = y
            break
    return img.crop((0, 0, img.width, min(img.height, max(bottom + 36, 480))))


# ---------------- banner ----------------

def banner(path: Path) -> None:
    s = 2  # drawn at twice the size, then scaled down for smooth edges
    W, H = 1600 * s, 440 * s
    img = Image.new("RGB", (W, H), CREAM)
    d = ImageDraw.Draw(img)

    # Faint stripes that part around the logo, in the logo's own Op Art manner.
    cx, cy, R = 300 * s, H // 2, 190 * s
    pitch, thick = 34 * s, 14 * s
    def shift(y0: float, x: float) -> float:
        g = math.exp(-((x - cx) / (330 * s)) ** 2)
        dist = y0 - cy
        k = max(0.0, 1 - abs(dist) / (420 * s))
        return y0 + math.copysign(R * g * k, dist)
    xs = list(range(0, W + 8 * s, 8 * s))
    y0 = cy + pitch / 2 - pitch * 12
    while y0 < H + pitch * 12:
        top = [(x, shift(y0, x)) for x in xs]
        bot = [(x, shift(y0 + thick, x)) for x in reversed(xs)]
        if not (y0 < cy < y0 + thick):
            d.polygon(top + bot, fill=CREAM_DARK)
        y0 += pitch

    logo = Image.open(LOGO).convert("RGBA").resize((300 * s, 300 * s), Image.LANCZOS)
    img_rgba = img.convert("RGBA")
    img_rgba.alpha_composite(shadowed(logo, blur=24 * s // 2, offset=10 * s, opacity=70), (cx - 150 * s - 24 * s, cy - 150 * s - 24 * s))
    d = ImageDraw.Draw(img_rgba)

    tx = 560 * s
    d.text((tx, 108 * s), "Swivurl", font=font("seguibl.ttf", 124 * s), fill=INK)
    d.rounded_rectangle((tx + 6 * s, 262 * s, tx + 96 * s, 270 * s), 4 * s, fill=TEAL)
    d.text((tx, 290 * s), "Every link, in the right browser.", font=font("segoeuisl.ttf", 44 * s), fill=INK)
    d.text((tx, 352 * s), "A link router for Windows  ·  rules or a quick picker", font=font("segoeui.ttf", 28 * s), fill=(90, 80, 60))

    out = rounded(img_rgba.resize((W // s, H // s), Image.LANCZOS), 28)
    out.save(path, optimize=True)


# ---------------- screenshots ----------------

def hero(caps: Path, theme: str, path: Path) -> None:
    """The Rules page with the picker in front of it."""
    dark = theme == "Dark"
    settings = bordered(crop_settings(caps / f"settings-{theme}" / "settings-rules.png"), 14, dark)
    picker = bordered(Image.open(caps / f"picker-{theme}.png"), 14, dark)
    sw = 1100
    settings = settings.resize((sw, round(settings.height * sw / settings.width)), Image.LANCZOS)
    pw = 430
    picker = picker.resize((pw, round(picker.height * pw / picker.width)), Image.LANCZOS)

    W = sw + pw // 2 + 40
    H = max(settings.height + 60, picker.height + 140)
    canvas = Image.new("RGBA", (W + 120, H + 120), (0, 0, 0, 0))
    s1 = shadowed(settings)
    canvas.alpha_composite(s1, (0, 0))
    s2 = shadowed(picker, blur=30, offset=18, opacity=120)
    canvas.alpha_composite(s2, (W - pw - 40, H - picker.height - 40))
    bbox = canvas.getbbox()
    canvas.crop(bbox).save(path, optimize=True)


def single(src: Path, path: Path, dark: bool, width: int | None = None, crop: bool = False) -> None:
    img = crop_settings(src) if crop else Image.open(src).convert("RGB")
    if width:
        img = img.resize((width, round(img.height * width / img.width)), Image.LANCZOS)
    shadowed(bordered(img, 12, dark), blur=22, offset=10, opacity=80).save(path, optimize=True)


def main() -> None:
    caps = Path(sys.argv[1])
    OUT.mkdir(parents=True, exist_ok=True)
    banner(OUT / "banner.png")
    for theme in ("Dark", "Light"):
        t = theme.lower()
        dark = theme == "Dark"
        hero(caps, theme, OUT / f"hero-{t}.png")
        single(caps / f"picker-{theme}.png", OUT / f"picker-{t}.png", dark, width=420)
        for page in ("rules", "browsers", "links", "history"):
            single(caps / f"settings-{theme}" / f"settings-{page}.png", OUT / f"{page}-{t}.png", dark, width=900, crop=True)
    single(caps / "picker-ar.png", OUT / "picker-ar.png", True, width=420)
    flow_svg(OUT / "flow.svg")
    for f in sorted(OUT.glob("*.png")):
        print(f"{f.name:24} {Image.open(f).size}  {f.stat().st_size // 1024} KB")



# ---------------- animated flow diagram ----------------

def flow_svg(path: Path) -> None:
    """An SVG (plays on GitHub, no script) of three links finding their browser."""
    import base64, io
    buf = io.BytesIO()
    Image.open(LOGO).convert("RGBA").resize((176, 176), Image.LANCZOS).save(buf, "PNG", optimize=True)
    logo = base64.b64encode(buf.getvalue()).decode()

    W, H, CYC = 920, 360, 10.5
    ys = [90, 180, 270]
    hx, hy = W // 2, 180
    sources = ["Slack", "Microsoft Teams", "WhatsApp"]
    browsers = ["Google Chrome", "Microsoft Edge", "Brave"]
    trips = [  # source, link, browser, what decided, start
        (0, "github.com/mircato/Swivurl/pulls", 0, "rule: GitHub in Chrome", 0.02),
        (1, "acme.atlassian.net/browse/APP-142", 1, "rule: Work tools in Edge (workdays)", 3.5),
        (2, "news.ycombinator.com", 2, "no rule: the picker asks, you press 1", 7.0),
    ]
    font = "font-family=\"Segoe UI Variable, Segoe UI, system-ui, -apple-system, sans-serif\""
    o = []
    o.append(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {W} {H}" width="{W}" height="{H}" {font}>')
    o.append(f'<rect width="{W}" height="{H}" rx="22" fill="#E8D9B5"/>')
    # faint stripes, like the banner, clipped to the card so none pokes past its rounded corners
    o.append(f'<clipPath id="card"><rect width="{W}" height="{H}" rx="22"/></clipPath><g clip-path="url(#card)">')
    for i in range(14):
        y = 14 + i * 26
        o.append(f'<path d="M0 {y} C{W*0.3:.0f} {y} {W*0.4:.0f} {y + (12 if y > hy else -12)} {W/2:.0f} {y + (12 if y > hy else -12)} '
                 f'S{W*0.7:.0f} {y} {W} {y}" stroke="#DDCBA0" stroke-width="9" fill="none"/>')
    o.append('</g>')
    o.append(f'<text x="40" y="44" font-size="15" font-weight="600" fill="#5a5040" letter-spacing="1">A LINK IS CLICKED IN…</text>')
    o.append(f'<text x="{W-40}" y="44" font-size="15" font-weight="600" fill="#5a5040" letter-spacing="1" text-anchor="end">…AND OPENS IN</text>')

    def route(s, b):
        y1, y2 = ys[s], ys[b]
        return f"M232 {y1} C330 {y1} 330 {hy} {hx-70} {hy} L{hx+70} {hy} C{W-330} {hy} {W-330} {y2} {W-232} {y2}"
    for s in range(3):
        for b in range(3):
            o.append(f'<path d="{route(s, b)}" stroke="#1E1E1E" stroke-opacity="0.12" stroke-width="2" fill="none"/>')

    def chip(x, y, label, anchor_left):
        w = 192
        x0 = x if anchor_left else x - w
        o.append(f'<rect x="{x0}" y="{y-24}" width="{w}" height="48" rx="12" fill="#1E1E1E"/>')
        o.append(f'<text x="{x0 + w/2}" y="{y+6}" font-size="17" fill="#E8D9B5" text-anchor="middle">{label}</text>')
    for i, name in enumerate(sources):
        chip(40, ys[i], name, True)
    for i, name in enumerate(browsers):
        chip(W - 40, ys[i], name, False)

    for s, link, b, why, start in trips:
        t0, t1 = start / CYC, (start + 2.6) / CYC
        times = f"0;{t0:.4f};{t1:.4f};1"
        # the moving link
        e = 0.004  # opacity steps sharply, so a link is invisible until its turn
        o.append(f'<g opacity="0"><animate attributeName="opacity" values="0;0;1;1;0;0" '
                 f'keyTimes="0;{t0:.4f};{(t0+e):.4f};{(t1-e):.4f};{t1:.4f};1" dur="{CYC}s" repeatCount="indefinite"/>'
                 f'<circle r="9" fill="#00A6A6" stroke="#1E1E1E" stroke-width="2.5">'
                 f'<animateMotion dur="{CYC}s" repeatCount="indefinite" path="{route(s, b)}" keyPoints="0;0;1;1" keyTimes="{times}" calcMode="linear"/></circle></g>')
        # the browser chip lights up when it arrives
        ta, tb = (start + 2.5) / CYC, (start + 3.3) / CYC
        o.append(f'<rect x="{W-40-192}" y="{ys[b]-24}" width="192" height="48" rx="12" fill="none" stroke="#00A6A6" stroke-width="4" opacity="0">'
                 f'<animate attributeName="opacity" values="0;0;1;0;0" keyTimes="0;{ta:.4f};{(ta+0.01):.4f};{tb:.4f};1" dur="{CYC}s" repeatCount="indefinite"/></rect>')
        # captions under the hub
        c0, c1 = start / CYC, (start + 3.3) / CYC
        o.append(f'<g opacity="0"><animate attributeName="opacity" values="0;0;1;1;0;0" '
                 f'keyTimes="0;{c0:.4f};{(c0+0.02):.4f};{(c1-0.02):.4f};{c1:.4f};1" dur="{CYC}s" repeatCount="indefinite"/>'
                 f'<text x="{hx}" y="{hy+112}" font-size="16" fill="#1E1E1E" text-anchor="middle" font-family="Cascadia Mono, Consolas, monospace">{link}</text>'
                 f'<text x="{hx}" y="{hy+138}" font-size="16" fill="#00807F" font-weight="600" text-anchor="middle">{why}</text></g>')

    # the hub, drawn last so links pass behind it
    o.append(f'<rect x="{hx-62}" y="{hy-62}" width="124" height="124" rx="28" fill="#1E1E1E" opacity="0.18" transform="translate(0 6)"/>')
    o.append(f'<image x="{hx-62}" y="{hy-62}" width="124" height="124" href="data:image/png;base64,{logo}"/>')
    o.append(f'<text x="{hx}" y="{hy-78}" font-size="17" font-weight="700" fill="#1E1E1E" text-anchor="middle">Swivurl</text>')
    o.append('</svg>')
    path.write_text("\n".join(o), encoding="utf-8")
    print(f"{path.name:24} {path.stat().st_size // 1024} KB")


if __name__ == "__main__":
    if sys.argv[1:] == ["--flow-only"]:
        OUT.mkdir(parents=True, exist_ok=True)
        flow_svg(OUT / "flow.svg")
    else:
        main()
