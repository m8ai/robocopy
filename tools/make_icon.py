"""Erzeugt das backupz-Logo (ICO + PNG). Aufruf: python tools/make_icon.py <Zielordner>"""
import sys
from pathlib import Path
from PIL import Image, ImageDraw

S = 1024  # Zeichengröße, wird danach herunterskaliert


def lerp(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3))


def draw_logo() -> Image.Image:
    # Hintergrund: abgerundete Kachel mit Verlauf
    top, bottom = (56, 140, 255), (24, 58, 170)
    gradient = Image.new("RGB", (S, S))
    gd = ImageDraw.Draw(gradient)
    for y in range(S):
        gd.line([(0, y), (S, y)], fill=lerp(top, bottom, y / (S - 1)))
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, S - 1, S - 1], radius=int(S * 0.22), fill=255)
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    img.paste(gradient, (0, 0), mask)

    d = ImageDraw.Draw(img)
    white = (255, 255, 255, 255)

    # Pfeil nach unten (Daten -> Festplatte)
    cx = S // 2
    shaft_w = int(S * 0.13)
    d.rectangle([cx - shaft_w // 2, int(S * 0.13), cx + shaft_w // 2, int(S * 0.40)], fill=white)
    head_w = int(S * 0.40)
    d.polygon([(cx - head_w // 2, int(S * 0.36)), (cx + head_w // 2, int(S * 0.36)), (cx, int(S * 0.56))], fill=white)

    # Externe Festplatte
    x0, x1 = int(S * 0.15), int(S * 0.85)
    y0, y1 = int(S * 0.62), int(S * 0.86)
    d.rounded_rectangle([x0, y0, x1, y1], radius=int(S * 0.06), fill=white)
    # LED und Lüftungsschlitz
    led_r = int(S * 0.035)
    led_c = (int(S * 0.74), (y0 + y1) // 2)
    d.ellipse([led_c[0] - led_r, led_c[1] - led_r, led_c[0] + led_r, led_c[1] + led_r], fill=(46, 204, 113, 255))
    slot_h = int(S * 0.03)
    d.rounded_rectangle([int(S * 0.24), led_c[1] - slot_h // 2, int(S * 0.58), led_c[1] + slot_h // 2],
                        radius=slot_h // 2, fill=(40, 90, 200, 255))
    return img


def main(out_dir: Path) -> None:
    out_dir.mkdir(parents=True, exist_ok=True)
    logo = draw_logo()
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    logo.resize((256, 256), Image.LANCZOS).save(out_dir / "backupz.ico", sizes=[(s, s) for s in sizes])
    logo.resize((256, 256), Image.LANCZOS).save(out_dir / "backupz.png")


if __name__ == "__main__":
    main(Path(sys.argv[1] if len(sys.argv) > 1 else "."))
