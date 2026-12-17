#!/usr/bin/env python3
"""앱 아이콘(assets/app.ico)을 그린다. 어두운 둥근 네모 위에 흰 줄 · 파란 줄이 엇갈린 모양 (소드 x 스태프의 x).

    python3 tools/make-icon.py        # Pillow 가 있어야 해요
    python3 tools/make-icon.py --mac  # Mac 앱 아이콘 (mac/App/AppIcon.png · 1024 · Mac 아이콘 틀 여백)
"""
import sys
from pathlib import Path
from PIL import Image, ImageDraw

S = 1024                                  # 크게 그린 뒤 줄인다
OUT = Path(__file__).resolve().parent.parent / "assets" / "app.ico"


def draw(pad: int = 56, radius: int = 230, smooth: bool = False) -> Image.Image:
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))

    # 바탕: 위가 살짝 밝은 어두운 판
    grad = Image.new("RGBA", (S, S))
    gd = ImageDraw.Draw(grad)
    top, bottom = (0x2E, 0x2E, 0x34), (0x18, 0x18, 0x1B)
    for y in range(S):
        t = y / (S - 1)
        gd.line([(0, y), (S, y)], fill=tuple(round(a + (b - a) * t) for a, b in zip(top, bottom)) + (255,))
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle([pad, pad, S - pad, S - pad], radius=radius, fill=255)
    img.paste(grad, (0, 0), mask)

    d = ImageDraw.Draw(img)
    d.rounded_rectangle([pad, pad, S - pad, S - pad], radius=radius, outline=(255, 255, 255, 34), width=8)

    def stroke(a, b, color, width):
        if smooth:
            # 굵은 선을 네 귀퉁이 다각형으로 (선 끝이 둥근 머리 밖으로 삐져나오지 않게)
            (ax, ay), (bx, by) = a, b
            length = ((bx - ax) ** 2 + (by - ay) ** 2) ** 0.5
            nx, ny = -(by - ay) / length * width / 2, (bx - ax) / length * width / 2
            d.polygon([(ax + nx, ay + ny), (bx + nx, by + ny), (bx - nx, by - ny), (ax - nx, ay - ny)], fill=color)
        else:
            d.line([a, b], fill=color, width=width)
        r = width // 2
        for x, y in (a, b):
            d.ellipse([x - r, y - r, x + r, y + r], fill=color)

    # 판이 작아지면 x 도 같은 비율로
    k = (S - 2 * pad) / (S - 2 * 56)
    lo, hi, w = round(S / 2 - (S / 2 - 318) * k), round(S / 2 + (S / 2 - 318) * k), round(112 * k)
    stroke((lo, hi), (hi, lo), (0x0A, 0x84, 0xFF, 255), w)          # 파란 줄 (아래 왼쪽 → 위 오른쪽)
    stroke((lo, lo), (hi, hi), (0xF5, 0xF5, 0xF7, 255), w)          # 흰 줄이 위로 지나간다
    return img


def main() -> None:
    if "--mac" in sys.argv:
        # Mac 아이콘 틀: 1024 안에 824 판 (여백 100) · 둥근 모서리 185
        out = OUT.parent.parent / "mac" / "App" / "AppIcon.png"
        draw(pad=100, radius=185, smooth=True).save(out)
        print(f"wrote {out} ({out.stat().st_size} bytes)")
        return
    big = draw()
    OUT.parent.mkdir(parents=True, exist_ok=True)
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    big.save(OUT, format="ICO", sizes=[(s, s) for s in sizes])
    big.resize((256, 256), Image.LANCZOS).save(OUT.with_suffix(".png"))
    print(f"wrote {OUT} ({OUT.stat().st_size} bytes)")


if __name__ == "__main__":
    main()
