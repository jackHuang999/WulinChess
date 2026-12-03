"""封面圖去背：把與邊緣相連的近白色背景挖空，輸出透明 webp。
用法：python remove_bg.py [來源.jpg] [輸出.webp]
"""
import sys
import numpy as np
from PIL import Image
from scipy import ndimage

src = sys.argv[1] if len(sys.argv) > 1 else 'cover-source.jpg'
dst = sys.argv[2] if len(sys.argv) > 2 else '../../frontend/src/assets/wuxia/cover.webp'
SIZE = 512          # 輸出邊長（首頁只顯示小圖，512 足夠且檔案小）
THRESH = 232        # 三個色板都高於此值視為近白

im = Image.open(src).convert('RGB')
a = np.asarray(im).astype(np.int16)
near_white = (a.min(axis=2) >= THRESH)

# 只挖與圖片邊緣相連的白色（人物內部被外框圍住的白色，如衣領，不會被挖掉）
lab, n = ndimage.label(near_white)
edge = set(np.unique(np.concatenate([lab[0], lab[-1], lab[:, 0], lab[:, -1]]))) - {0}
bg = np.isin(lab, list(edge))

# 手動指定的殘留白底位置（原圖 1024×1024 座標）：外框內被圍住、不與邊緣相連的白色縫隙。
# 只挖這些位置附近的白色區塊，不會動到眼白、衣領等人物本身的白色。
POCKET_SPOTS = [(640, 192), (230, 568), (270, 693), (228, 713),
                (958, 598), (842, 683), (739, 812), (860, 905)]
POCKET_RADIUS = 40
yy, xx = np.mgrid[0:near_white.shape[0], 0:near_white.shape[1]]
for (px, py) in POCKET_SPOTS:
    near = (xx - px) ** 2 + (yy - py) ** 2 <= POCKET_RADIUS ** 2
    ids = set(np.unique(lab[near & near_white])) - {0}
    bg |= np.isin(lab, list(ids))

# 邊緣柔化：背景遮罩稍微擴張 1px 吃掉白邊，再模糊出半透明過渡
bg = ndimage.binary_dilation(bg, iterations=1)
alpha = ndimage.gaussian_filter((~bg).astype(np.float32), 0.8)
alpha = np.clip(alpha * 1.15 - 0.075, 0, 1)

rgba = np.dstack([a.astype(np.uint8), (alpha * 255).astype(np.uint8)])
out = Image.fromarray(rgba, 'RGBA').resize((SIZE, SIZE), Image.LANCZOS)
out.save(dst, 'WEBP', quality=90, method=6)
print('saved', dst, out.size)

# 預覽：墊深色背景檢查去背品質
prev = Image.new('RGBA', out.size, (26, 10, 0, 255))
prev.alpha_composite(out)
prev.convert('RGB').save('preview-dark.png')
