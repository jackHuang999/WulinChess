"""從 4x3 的場地合成圖（每格左上角印有場地名稱）裁出 12 張場地背景。

步驟：偵測格線 → 裁掉圓角外框 → 以周圍畫面柔和填補左上角的名稱標籤 → 放大 2 倍輸出 WebP。

用法：python extract_from_sheet.py <合成圖> <輸出目錄>
需要：pip install opencv-python numpy pillow
"""
import sys
import cv2
import numpy as np
from PIL import Image

# 圖上由左到右、由上到下的場地 id，與名稱字數（決定標籤寬度）
VENUES = [
    ("wudang", 3), ("shaolin", 3), ("huashan", 4), ("taohuadao", 3),
    ("guangmingding", 3), ("gumu", 4), ("heimuya", 3), ("xiangyang", 4),
    ("zijin", 4), ("zuixianlou", 3), ("zhongnan", 6), ("juxianzhuang", 3),
]
COLS, ROWS, INSET = 4, 3, 7


def split(profile, n, total):
    """在每條預期分隔線附近，找邊框（偏亮、偏白）最明顯的位置。"""
    cuts = [0]
    for k in range(1, n):
        lo, hi = int(total * (k / n - 0.04)), int(total * (k / n + 0.04))
        cuts.append(lo + int(np.argmax(profile[lo:hi])))
    return cuts + [total]


def fill_label(tile, lw, lh):
    """標籤在左上角，上方與左側沒有畫面可參考；以正規化模糊從各方向的有效像素填出柔和漸層。"""
    h, w = tile.shape[:2]
    mask = np.zeros((h, w), np.uint8)
    cv2.rectangle(mask, (0, 0), (lw, lh), 255, -1)
    valid = (mask == 0).astype(np.float32)
    src = tile.astype(np.float32)
    fills = []
    for sigma in (12, 30, 70):
        num = cv2.GaussianBlur(src * valid[..., None], (0, 0), sigma)
        den = cv2.GaussianBlur(valid, (0, 0), sigma)[..., None]
        fills.append((num / np.maximum(den, 1e-4), den))
    fill = fills[2][0]
    for f_, den in (fills[1], fills[0]):
        wgt = np.clip((den - 0.05) / 0.25, 0, 1)
        fill = f_ * wgt + fill * (1 - wgt)
    feather = np.clip(cv2.GaussianBlur(mask.astype(np.float32) / 255, (0, 0), 8)[..., None] * 1.5, 0, 1)
    return (fill * feather + src * (1 - feather)).clip(0, 255).astype(np.uint8)


def main(src_path, out_dir):
    img = cv2.imread(src_path)
    a = img.astype(np.float32)
    border = a.mean(axis=2) - (a.max(axis=2) - a.min(axis=2)) * 0.8
    H, W = border.shape
    xs, ys = split(border.mean(axis=0), COLS, W), split(border.mean(axis=1), ROWS, H)

    for i, (vid, chars) in enumerate(VENUES):
        r, c = divmod(i, COLS)
        tile = img[ys[r] + INSET:ys[r + 1] - INSET, xs[c] + INSET:xs[c + 1] - INSET]
        h, w = tile.shape[:2]
        out = fill_label(tile, min(w - 10, 30 + chars * 40), 74)
        big = cv2.resize(out, (w * 2, h * 2), interpolation=cv2.INTER_LANCZOS4)
        Image.fromarray(cv2.cvtColor(big, cv2.COLOR_BGR2RGB)).save(f"{out_dir}/{vid}.webp", "WEBP", quality=88, method=6)
        print(f"{vid}: {w}x{h} -> {w * 2}x{h * 2}")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
