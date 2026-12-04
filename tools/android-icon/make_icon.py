"""由封面人物產生 Android 自適應圖示（前景、背景兩層），輸出到 WulinChess.Android/Resources。

用法：python tools/android-icon/make_icon.py [預覽圖輸出路徑]
"""
import sys
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
COVER = ROOT / "frontend/src/assets/wuxia/cover.webp"
OUT = ROOT / "backend/WulinChess.Android/Resources/mipmap-xxxhdpi"

SIZE = 432      # 108dp（xxxhdpi）
VISIBLE = 288   # 遮罩內看得到的 72dp
WIDTH = 258     # 人物寬度


def background() -> Image.Image:
    """深褐底加金色光暈，與大廳配色一致。"""
    inner, outer = (150, 98, 24), (36, 18, 2)
    image = Image.new("RGB", (SIZE, SIZE), outer)
    draw = ImageDraw.Draw(image)
    cx, cy, reach = SIZE // 2, int(SIZE * 0.44), int(SIZE * 0.46)
    for r in range(reach, 0, -2):
        t = (1 - r / reach) ** 0.9
        color = tuple(round(o + (i - o) * t) for i, o in zip(inner, outer))
        draw.ellipse((cx - r, cy - r, cx + r, cy + r), fill=color)
    return image.convert("RGBA")


def foreground() -> Image.Image:
    art = Image.open(COVER).convert("RGBA")
    art = art.crop(art.getbbox())
    art = art.resize((WIDTH, round(art.height * WIDTH / art.width)), Image.LANCZOS)
    layer = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    # 半身像的下緣是切齊的：貼到可見範圍底部以下，才不會露出切口
    bottom = (SIZE + VISIBLE) // 2 + 6
    layer.alpha_composite(art, ((SIZE - art.width) // 2 - 3, bottom - art.height))
    return layer


def preview(back: Image.Image, front: Image.Image, path: str) -> None:
    """模擬圓形與圓角方形遮罩。"""
    full = Image.alpha_composite(back, front)
    edge = (SIZE - VISIBLE) // 2
    view = full.crop((edge, edge, edge + VISIBLE, edge + VISIBLE))
    sheet = Image.new("RGBA", (VISIBLE * 2 + 60, VISIBLE + 40), (225, 225, 225, 255))
    for i, radius in enumerate((VISIBLE // 2, VISIBLE // 4)):
        mask = Image.new("L", (VISIBLE, VISIBLE), 0)
        ImageDraw.Draw(mask).rounded_rectangle((0, 0, VISIBLE - 1, VISIBLE - 1), radius, fill=255)
        sheet.paste(view, (20 + i * (VISIBLE + 20), 20), mask)
    sheet.save(path)


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    back, front = background(), foreground()
    back.save(OUT / "ic_launcher_background.png")
    front.save(OUT / "ic_launcher_foreground.png")
    if len(sys.argv) > 1:
        preview(back, front, sys.argv[1])
    print(f"已輸出到 {OUT}")
