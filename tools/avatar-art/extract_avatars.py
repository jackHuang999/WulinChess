"""從 avatars-sheet.webp（5×4 圓形頭像合成圖）裁出 20 張人物頭像。

合成圖的圓框略呈橢圓（約 220×200），裁切時去掉外圈金框、拉回正圓，
縮成 192×192，圓外透明，輸出到 frontend/src/assets/wuxia/avatars/<id>.webp。

用法：python tools/avatar-art/extract_avatars.py
"""
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
SHEET = Path(__file__).with_name("avatars-sheet.webp")
OUT = ROOT / "frontend/src/assets/wuxia/avatars"

# 依合成圖排列順序（由左到右、由上到下）
IDS = [
    "zhangsanfeng", "saodiseng", "guojing", "huangrong", "yangguo",
    "xiaolongnu", "xiaofeng", "duanyu", "xuzhu", "linghuchong",
    "fengqingyang", "zhangwuji", "weixiaobao", "zhoubotong", "huangyaoshi",
    "chenjinnan", "aobai", "dongfangbubai", "ouyangfeng", "jinlunfawang",
]

# 每欄／每列金框外緣（以金色像素量測）
COLS = [(10, 230), (276, 492), (532, 752), (791, 1009), (1055, 1275)]
ROWS = [(16, 216), (229, 426), (442, 641), (656, 858)]
RIM = 8          # 金框厚度（含內側陰影），裁掉
SIZE = 192
SUPER = 4        # 遮罩超取樣，讓圓邊平滑


def main() -> None:
    sheet = Image.open(SHEET).convert("RGB")
    mask_big = Image.new("L", (SIZE * SUPER, SIZE * SUPER), 0)
    ImageDraw.Draw(mask_big).ellipse((0, 0, SIZE * SUPER - 1, SIZE * SUPER - 1), fill=255)
    mask = mask_big.resize((SIZE, SIZE), Image.LANCZOS)

    for i, cid in enumerate(IDS):
        x0, x1 = COLS[i % 5]
        y0, y1 = ROWS[i // 5]
        box = (x0 + RIM, y0 + RIM, x1 - RIM + 1, y1 - RIM + 1)
        img = sheet.crop(box).resize((SIZE, SIZE), Image.LANCZOS).convert("RGBA")
        img.putalpha(mask)
        img.save(OUT / f"{cid}.webp", quality=90)
        print("wrote", cid)


if __name__ == "__main__":
    main()
