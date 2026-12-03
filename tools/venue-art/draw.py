"""依小說設定，以程式繪製 12 個場地的水墨剪影風背景（1600x900 SVG）。

用法：python draw.py <輸出目錄>
"""
import math
import random
import sys
from pathlib import Path

W, H = 1600, 900
FONT = "Noto Serif TC, DFKai-SB, 標楷體, PMingLiU, serif"


def f(v):
    return f"{v:.1f}"


def mix(c1, c2, t):
    a = [int(c1[i:i + 2], 16) for i in (1, 3, 5)]
    b = [int(c2[i:i + 2], 16) for i in (1, 3, 5)]
    return "#" + "".join(f"{round(x + (y - x) * t):02x}" for x, y in zip(a, b))


class Scene:
    def __init__(self, seed):
        self.rng = random.Random(seed)
        self.defs, self.body, self.n, self.blurs = [], [], 0, {}

    def _id(self, p):
        self.n += 1
        return f"{p}{self.n}"

    @staticmethod
    def _stops(stops):
        out = []
        for st in stops:
            a = st[2] if len(st) > 2 else 1
            out.append(f'<stop offset="{st[0]}" stop-color="{st[1]}" stop-opacity="{a}"/>')
        return "".join(out)

    def lin(self, stops, x1=0, y1=0, x2=0, y2=1):
        gid = self._id("l")
        self.defs.append(f'<linearGradient id="{gid}" x1="{x1}" y1="{y1}" x2="{x2}" y2="{y2}">{self._stops(stops)}</linearGradient>')
        return f"url(#{gid})"

    def rad(self, stops, cx=0.5, cy=0.5, r=0.5):
        gid = self._id("r")
        self.defs.append(f'<radialGradient id="{gid}" cx="{cx}" cy="{cy}" r="{r}">{self._stops(stops)}</radialGradient>')
        return f"url(#{gid})"

    def blur(self, sd):
        if sd not in self.blurs:
            bid = self._id("b")
            self.defs.append(f'<filter id="{bid}" x="-50%" y="-50%" width="200%" height="200%"><feGaussianBlur stdDeviation="{sd}"/></filter>')
            self.blurs[sd] = bid
        return f"url(#{self.blurs[sd]})"

    def add(self, s):
        self.body.append(s)

    def svg(self):
        return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {W} {H}" width="{W}" height="{H}" '
                f'preserveAspectRatio="xMidYMid slice"><defs>{"".join(self.defs)}</defs>{"".join(self.body)}</svg>')


# ───────────────────────── 基本圖形 ─────────────────────────

def rect(sc, x, y, w, h, fill, op=1, rx=0):
    sc.add(f'<rect x="{f(x)}" y="{f(y)}" width="{f(w)}" height="{f(h)}" rx="{rx}" fill="{fill}" opacity="{op}"/>')


def ellipse(sc, x, y, rx, ry, fill, op=1, rot=0):
    t = f' transform="rotate({f(rot)} {f(x)} {f(y)})"' if rot else ""
    sc.add(f'<ellipse cx="{f(x)}" cy="{f(y)}" rx="{f(rx)}" ry="{f(ry)}" fill="{fill}" opacity="{op}"{t}/>')


def line(sc, x1, y1, x2, y2, color, w=2, op=1):
    sc.add(f'<line x1="{f(x1)}" y1="{f(y1)}" x2="{f(x2)}" y2="{f(y2)}" stroke="{color}" stroke-width="{f(w)}" opacity="{op}" stroke-linecap="round"/>')


def poly(sc, pts, fill, op=1):
    d = "M" + " L".join(f"{f(x)},{f(y)}" for x, y in pts) + " Z"
    sc.add(f'<path d="{d}" fill="{fill}" opacity="{op}"/>')


def text(sc, x, y, s, size, color, vertical=False, weight=900, spacing=0):
    if vertical:
        for i, ch in enumerate(s):
            sc.add(f'<text x="{f(x)}" y="{f(y + i * size * 1.05)}" font-family="{FONT}" font-size="{f(size)}" '
                   f'font-weight="{weight}" fill="{color}" text-anchor="middle">{ch}</text>')
    else:
        sc.add(f'<text x="{f(x)}" y="{f(y)}" font-family="{FONT}" font-size="{f(size)}" font-weight="{weight}" '
               f'letter-spacing="{spacing}" fill="{color}" text-anchor="middle">{s}</text>')


def sky(sc, stops):
    rect(sc, 0, 0, W, H, sc.lin(stops))


def glow(sc, x, y, r, color, op=0.8):
    sc.add(f'<circle cx="{f(x)}" cy="{f(y)}" r="{f(r)}" fill="{sc.rad([(0, color, op), (1, color, 0)])}"/>')


def disc(sc, x, y, r, inner, outer):
    sc.add(f'<circle cx="{f(x)}" cy="{f(y)}" r="{f(r)}" fill="{sc.rad([(0, inner), (1, outer)], cx=0.42, cy=0.4, r=0.65)}"/>')


def stars(sc, n, ymax, color="#ffffff"):
    for _ in range(n):
        sc.add(f'<circle cx="{f(sc.rng.uniform(0, W))}" cy="{f(sc.rng.uniform(0, ymax))}" '
               f'r="{f(sc.rng.uniform(0.6, 1.9))}" fill="{color}" opacity="{f(sc.rng.uniform(0.3, 0.95))}"/>')


def ridge(sc, base, peaks, rough, step):
    ph = [sc.rng.uniform(0, 6.3) for _ in range(5)]
    pts = []
    for x in range(-40, W + 41, step):
        h = 0.0
        for px, ph_, pw, sharp in peaks:
            d = abs(x - px) / pw
            if d < 1:
                h = max(h, ph_ * (1 - d) ** sharp)
        n = sum(math.sin(x * 0.006 * 2 ** k + ph[k]) / (k + 1) for k in range(5))
        pts.append((x, base - h - n * rough - sc.rng.uniform(0, rough * 0.3)))
    return pts


def mountain(sc, base, peaks, fill, rough=10, step=6, op=1.0):
    pts = ridge(sc, base, peaks, rough, step)
    d = f"M-40,{H} " + " ".join(f"L{x},{f(y)}" for x, y in pts) + f" L{W + 40},{H} Z"
    sc.add(f'<path d="{d}" fill="{fill}" opacity="{op}"/>')
    return pts


def streaks(sc, pts, color, n, length, op=0.35, xmin=0, xmax=W):
    """山壁上的皴紋（沿稜線往下的細線）。"""
    cand = [p for p in pts if xmin <= p[0] <= xmax]
    for _ in range(n):
        x, y = sc.rng.choice(cand)
        l = sc.rng.uniform(length * 0.4, length)
        dx = sc.rng.uniform(-0.25, 0.25) * l
        sc.add(f'<path d="M{f(x)},{f(y + 4)} q{f(dx * 0.5)},{f(l * 0.5)} {f(dx)},{f(l)}" stroke="{color}" '
               f'stroke-width="{f(sc.rng.uniform(1, 2.6))}" fill="none" opacity="{op}" stroke-linecap="round"/>')


def mist(sc, y, h, color="#ffffff", op=0.7):
    rect(sc, 0, y, W, h, sc.lin([(0, color, 0), (0.5, color, op), (1, color, 0)]))


def fade_bottom(sc, y, color, op):
    rect(sc, 0, y, W, H - y, sc.lin([(0, color, 0), (1, color, op)]))


def clouds(sc, cx, cy, w, h, color="#ffffff", op=0.85, n=9, sd=8):
    parts = []
    for _ in range(n):
        x = cx + sc.rng.uniform(-w / 2, w / 2)
        y = cy + sc.rng.uniform(-h / 4, h / 4)
        parts.append(f'<ellipse cx="{f(x)}" cy="{f(y)}" rx="{f(sc.rng.uniform(w * 0.12, w * 0.28))}" '
                     f'ry="{f(sc.rng.uniform(h * 0.3, h * 0.6))}"/>')
    sc.add(f'<g fill="{color}" opacity="{f(op)}" filter="{sc.blur(sd)}">{"".join(parts)}</g>')


def cloud_sea(sc, y, color, op=0.9, rows=3, x0=-100, x1=W + 200):
    for i in range(rows):
        for x in range(x0, x1, 210):
            clouds(sc, x + sc.rng.uniform(-60, 60), y + i * 34 + sc.rng.uniform(-14, 14), 360, 80,
                   color, op * (0.7 + 0.3 * sc.rng.random()), n=6, sd=10)


def plateau(sc, x0, x1, y, depth, fill, slope=60):
    j = sc.rng.uniform
    pts = [(x0 - slope, y + depth), (x0 + j(-8, 8), y + j(4, 14)), (x0 + 15, y), (x1 - 15, y),
           (x1 + j(-8, 8), y + j(4, 14)), (x1 + slope, y + depth)]
    poly(sc, pts, fill)


def crag(sc, x0, x1, top, bottom, fill, spread=140, streak="#000000", streak_op=0.3):
    """頂部平坦、兩側為不規則岩壁的山崖（供山巔建築站立）。"""
    j = sc.rng.uniform
    left, right = [], []
    for i in range(9):
        t = i / 8
        y = top + (bottom - top) * t
        left.append((x0 - spread * t ** 0.8 + j(-22, 22) * (0.3 + t), y))
        right.append((x1 + spread * t ** 0.8 + j(-22, 22) * (0.3 + t), y))
    pts = left[::-1] + [(x0 + 10, top - 4), (x1 - 10, top - 4)] + right
    poly(sc, pts, fill)
    for _ in range(36):
        x = j(x0 - spread * 0.5, x1 + spread * 0.5)
        y = j(top + 10, bottom - 60)
        l = j(40, 160)
        sc.add(f'<path d="M{f(x)},{f(y)} q{f(j(-14, 14))},{f(l / 2)} {f(j(-24, 24))},{f(l)}" stroke="{streak}" '
               f'stroke-width="{f(j(1, 2.6))}" fill="none" opacity="{streak_op}"/>')


def rock(sc, x, ground, w, h, fill, edge=None):
    j = sc.rng.uniform
    pts = [(x - w / 2, ground), (x - w * 0.45, ground - h * j(0.4, 0.7)), (x - w * 0.25, ground - h * j(0.85, 1)),
           (x + w * 0.05, ground - h), (x + w * 0.3, ground - h * j(0.75, 0.95)), (x + w * 0.48, ground - h * j(0.3, 0.6)),
           (x + w / 2, ground)]
    poly(sc, pts, fill)
    if edge:
        d = "M" + " L".join(f"{f(px)},{f(py)}" for px, py in pts[1:-1])
        sc.add(f'<path d="{d}" stroke="{edge}" stroke-width="2.5" fill="none" opacity="0.6"/>')


# ───────────────────────── 建築 ─────────────────────────

def roof(sc, x, y, w, h, color, trim=None, pointed=False):
    o = w * 0.09
    if pointed:
        d = (f"M{f(x - o)},{f(y - h * 0.32)} Q{f(x + w * 0.12)},{f(y + h * 0.04)} {f(x + w * 0.25)},{f(y)} "
             f"L{f(x + w * 0.75)},{f(y)} Q{f(x + w * 0.88)},{f(y + h * 0.04)} {f(x + w + o)},{f(y - h * 0.32)} "
             f"Q{f(x + w * 0.66)},{f(y - h * 0.42)} {f(x + w / 2)},{f(y - h)} Q{f(x + w * 0.34)},{f(y - h * 0.42)} "
             f"{f(x - o)},{f(y - h * 0.32)} Z")
    else:
        d = (f"M{f(x - o)},{f(y - h * 0.32)} Q{f(x + w * 0.1)},{f(y + h * 0.04)} {f(x + w * 0.22)},{f(y)} "
             f"L{f(x + w * 0.78)},{f(y)} Q{f(x + w * 0.9)},{f(y + h * 0.04)} {f(x + w + o)},{f(y - h * 0.32)} "
             f"Q{f(x + w * 0.86)},{f(y - h * 0.5)} {f(x + w * 0.8)},{f(y - h)} L{f(x + w * 0.2)},{f(y - h)} "
             f"Q{f(x + w * 0.14)},{f(y - h * 0.5)} {f(x - o)},{f(y - h * 0.32)} Z")
    sc.add(f'<path d="{d}" fill="{color}"/>')
    if trim:
        sc.add(f'<path d="M{f(x - o)},{f(y - h * 0.32)} Q{f(x + w * 0.1)},{f(y + h * 0.04)} {f(x + w * 0.22)},{f(y)} '
               f'L{f(x + w * 0.78)},{f(y)} Q{f(x + w * 0.9)},{f(y + h * 0.04)} {f(x + w + o)},{f(y - h * 0.32)}" '
               f'fill="none" stroke="{trim}" stroke-width="{f(max(1.2, w * 0.012))}"/>')
        if pointed:
            line(sc, x + w / 2, y - h, x + w / 2, y - h * 1.4, trim, max(1.5, w * 0.025))
        else:
            line(sc, x + w * 0.17, y - h, x + w * 0.83, y - h, trim, max(1.5, w * 0.02))


def hall(sc, x, ground, w, body_h, roof_h, wall, roof_c, trim="#d8b25a", base_c="#b5ab98",
         tiers=1, lit=None, lanterns=False):
    base_h = body_h * 0.28
    rect(sc, x - w * 0.05, ground - base_h, w * 1.1, base_h, base_c)
    top = ground - base_h - body_h
    rect(sc, x, top, w, body_h, wall)
    ncol = max(3, int(w / 38))
    for i in range(ncol):
        cx0 = x + w * i / ncol
        win = lit or mix(wall, "#000000", 0.35)
        rect(sc, cx0 + w / ncol * 0.18, top + body_h * 0.18, w / ncol * 0.64, body_h * 0.55, win, 0.85)
        rect(sc, cx0 - w * 0.006, top, w * 0.012, body_h, mix(wall, "#000000", 0.45))
    rect(sc, x + w * 0.42, top + body_h * 0.25, w * 0.16, body_h * 0.75, mix(wall, "#000000", 0.6))
    if tiers >= 2:
        w2 = w * 0.66
        x2 = x + (w - w2) / 2
        b2 = body_h * 0.42
        top2 = top - roof_h * 0.62 - b2
        rect(sc, x2, top2, w2, b2 + roof_h * 0.3, wall)
        for i in range(max(2, int(w2 / 40))):
            rect(sc, x2 + w2 * (i + 0.2) / max(2, int(w2 / 40)), top2 + b2 * 0.2, w2 / max(2, int(w2 / 40)) * 0.6,
                 b2 * 0.6, lit or mix(wall, "#000000", 0.35), 0.85)
    roof(sc, x - w * 0.04, top, w * 1.08, roof_h, roof_c, trim)
    if tiers >= 2:
        roof(sc, x2 - w2 * 0.05, top2, w2 * 1.1, roof_h * 0.85, roof_c, trim)
    if lanterns:
        for lx in (x + w * 0.12, x + w * 0.88):
            lantern(sc, lx, top + body_h * 0.18, max(6, w * 0.035))
    return top


def pagoda(sc, cx, ground, w, h, tiers, wall, roof_c, trim):
    th = h / (tiers + 0.7)
    top = ground
    for i in range(tiers):
        tw = w * (1 - i * 0.085)
        yb = ground - i * th
        rect(sc, cx - tw * 0.33, yb - th * 0.78, tw * 0.66, th * 0.78, wall)
        rect(sc, cx - tw * 0.06, yb - th * 0.62, tw * 0.12, th * 0.38, mix(wall, "#000000", 0.55))
        roof(sc, cx - tw / 2, yb - th * 0.74, tw, th * 0.36, roof_c, trim)
        top = yb - th * 0.74 - th * 0.36
    line(sc, cx, top + 2, cx, top - th * 0.9, trim, max(2, w * 0.03))
    for k in range(3):
        ellipse(sc, cx, top - th * (0.2 + k * 0.2), w * 0.06, w * 0.025, trim)


def pavilion(sc, x, ground, w, h, roof_c, col_c, trim, base_c):
    bh = h * 0.12
    rect(sc, x - w * 0.06, ground - bh, w * 1.12, bh, base_c)
    for i in range(4):
        rect(sc, x + w * (0.05 + i * 0.3), ground - bh - h * 0.5, w * 0.05, h * 0.5, col_c)
    line(sc, x, ground - bh - h * 0.16, x + w, ground - bh - h * 0.16, col_c, max(1.5, w * 0.025))
    roof(sc, x - w * 0.1, ground - bh - h * 0.5, w * 1.2, h * 0.55, roof_c, trim, pointed=True)


def city_wall(sc, x0, x1, top, bottom, color, merlon=26):
    rect(sc, x0, top, x1 - x0, bottom - top, sc.lin([(0, mix(color, "#ffffff", 0.12)), (1, mix(color, "#000000", 0.25))]))
    for x in range(int(x0), int(x1), merlon * 2):
        rect(sc, x, top - merlon * 0.6, merlon, merlon * 0.6, color)
    for y in range(int(top) + 14, int(bottom), 16):
        line(sc, x0, y, x1, y, mix(color, "#000000", 0.35), 1, 0.35)


def gate_arch(sc, cx, bottom, w, h, color="#1a1410"):
    r = w / 2
    sc.add(f'<path d="M{f(cx - r)},{f(bottom)} L{f(cx - r)},{f(bottom - h + r)} A{f(r)},{f(r)} 0 0 1 {f(cx + r)},'
           f'{f(bottom - h + r)} L{f(cx + r)},{f(bottom)} Z" fill="{color}"/>')


def plaque(sc, cx, y, w, h, s, bg="#1e1a14", fg="#e6c46a", border="#c9a04a"):
    rect(sc, cx - w / 2, y, w, h, bg)
    sc.add(f'<rect x="{f(cx - w / 2)}" y="{f(y)}" width="{f(w)}" height="{f(h)}" fill="none" stroke="{border}" '
           f'stroke-width="{f(max(1.5, h * 0.08))}"/>')
    text(sc, cx, y + h * 0.78, s, h * 0.66, fg)


def flag(sc, x, ground, pole_h, fw, fh, color, s=None, fg="#ffffff", wave=1.0, pole="#3a2a1e"):
    top = ground - pole_h
    line(sc, x, ground, x, top - 6, pole, max(2.5, fw * 0.05))
    d = (f"M{f(x)},{f(top)} C{f(x + fw * 0.35)},{f(top - fh * 0.18 * wave)} {f(x + fw * 0.65)},{f(top + fh * 0.18 * wave)} "
         f"{f(x + fw)},{f(top + fh * 0.04)} L{f(x + fw)},{f(top + fh * 1.04)} C{f(x + fw * 0.65)},{f(top + fh * 1.2 * wave)} "
         f"{f(x + fw * 0.35)},{f(top + fh * 0.82)} {f(x)},{f(top + fh)} Z")
    sc.add(f'<path d="{d}" fill="{color}"/>')
    if s:
        text(sc, x + fw * 0.5, top + fh * 0.7, s, fh * 0.58, fg)


def lantern(sc, x, y, r, color="#d8332a", glow_c="#ffb050"):
    glow(sc, x, y, r * 3.4, glow_c, 0.5)
    line(sc, x, y - r * 1.6, x, y - r, "#2a1a10", max(1, r * 0.12))
    ellipse(sc, x, y, r * 0.85, r, sc.rad([(0, "#ffb070"), (1, color)]))
    rect(sc, x - r * 0.45, y - r * 1.08, r * 0.9, r * 0.22, "#d9a640")
    rect(sc, x - r * 0.45, y + r * 0.86, r * 0.9, r * 0.22, "#d9a640")
    line(sc, x, y + r * 1.1, x, y + r * 1.7, color, max(1, r * 0.15))


def fire(sc, x, y, s):
    glow(sc, x, y - s * 0.4, s * 3, "#ff9a30", 0.55)
    sc.add(f'<path d="M{f(x - s * 0.4)},{f(y)} Q{f(x - s * 0.5)},{f(y - s * 0.7)} {f(x)},{f(y - s * 1.4)} '
           f'Q{f(x + s * 0.5)},{f(y - s * 0.7)} {f(x + s * 0.4)},{f(y)} Z" fill="#ff7a20"/>')
    sc.add(f'<path d="M{f(x - s * 0.2)},{f(y)} Q{f(x - s * 0.25)},{f(y - s * 0.45)} {f(x)},{f(y - s * 0.85)} '
           f'Q{f(x + s * 0.25)},{f(y - s * 0.45)} {f(x + s * 0.2)},{f(y)} Z" fill="#ffe070"/>')


def smoke(sc, x, y, h, color="#6a6660"):
    parts = []
    for i in range(14):
        t = i / 13
        parts.append(f'<ellipse cx="{f(x + math.sin(t * 3) * h * 0.12 + t * h * 0.25)}" cy="{f(y - t * h)}" '
                     f'rx="{f(10 + t * 46)}" ry="{f(8 + t * 30)}" opacity="{f(0.55 * (1 - t) + 0.1)}"/>')
    sc.add(f'<g fill="{color}" filter="{sc.blur(9)}">{"".join(parts)}</g>')


# ───────────────────────── 植物與其他 ─────────────────────────

def pine(sc, x, ground, s, foliage="#1f3a2a", trunk="#3a2a1e", lean=0.0):
    tx = x + lean * s
    tw = s * 0.045
    sc.add(f'<path d="M{f(x - tw)},{f(ground)} Q{f(x + lean * s * 0.3 - tw * 0.6)},{f(ground - s * 0.5)} '
           f'{f(tx - tw * 0.3)},{f(ground - s)} L{f(tx + tw * 0.3)},{f(ground - s)} '
           f'Q{f(x + lean * s * 0.3 + tw * 0.6)},{f(ground - s * 0.5)} {f(x + tw)},{f(ground)} Z" fill="{trunk}"/>')
    light = mix(foliage, "#ffffff", 0.18)
    for i in range(5):
        t = 0.38 + i * 0.155
        cy = ground - s * t
        cx = x + lean * s * t + (1 if i % 2 else -1) * s * sc.rng.uniform(0.04, 0.16)
        rx, ry = s * (0.33 - i * 0.04), s * 0.07
        for j, col in enumerate((foliage, foliage, light)):
            ellipse(sc, cx + sc.rng.uniform(-rx * 0.3, rx * 0.3), cy - j * ry * 0.35, rx * sc.rng.uniform(0.6, 1.0),
                    ry * sc.rng.uniform(0.8, 1.15), col, 0.95 if j < 2 else 0.55)


def tree(sc, x, ground, s, colors, trunk="#4a3424"):
    tw = s * 0.05
    poly(sc, [(x - tw, ground), (x - tw * 0.5, ground - s * 0.6), (x + tw * 0.5, ground - s * 0.6), (x + tw, ground)], trunk)
    for _ in range(18):
        ellipse(sc, x + sc.rng.uniform(-s * 0.32, s * 0.32), ground - s * sc.rng.uniform(0.55, 0.95),
                s * sc.rng.uniform(0.12, 0.22), s * sc.rng.uniform(0.1, 0.18), sc.rng.choice(colors), 0.92)


def blossom_branch(sc, x0, y0, x1, y1, width, bend=0.25, density=40, size=12,
                   colors=("#f7a8c8", "#f48fb1", "#fcd3e3", "#ffffff", "#ec7aa6")):
    mx, my = (x0 + x1) / 2 + (y1 - y0) * bend, (y0 + y1) / 2 - (x1 - x0) * bend
    sc.add(f'<path d="M{f(x0)},{f(y0)} Q{f(mx)},{f(my)} {f(x1)},{f(y1)}" stroke="#4a2e24" stroke-width="{f(width)}" '
           f'fill="none" stroke-linecap="round"/>')
    for _ in range(density):
        t = sc.rng.uniform(0.25, 1.0)
        bx = (1 - t) ** 2 * x0 + 2 * (1 - t) * t * mx + t * t * x1
        by = (1 - t) ** 2 * y0 + 2 * (1 - t) * t * my + t * t * y1
        ellipse(sc, bx + sc.rng.uniform(-size * 3, size * 3), by + sc.rng.uniform(-size * 2.5, size * 2.5),
                size * sc.rng.uniform(0.5, 1.2), size * sc.rng.uniform(0.5, 1.1), sc.rng.choice(colors),
                sc.rng.uniform(0.7, 0.95))


def petals(sc, n, colors, x0=0, x1=W, y0=0, y1=H, size=6):
    for _ in range(n):
        ellipse(sc, sc.rng.uniform(x0, x1), sc.rng.uniform(y0, y1), size * sc.rng.uniform(0.6, 1.2),
                size * 0.45, sc.rng.choice(colors), sc.rng.uniform(0.55, 0.95), rot=sc.rng.uniform(0, 180))


def bamboo(sc, x, ground, h, color="#3f7a3a"):
    seg = h / 7
    for i in range(7):
        rect(sc, x - 4, ground - (i + 1) * seg + 2, 8, seg - 3, color)
    for _ in range(9):
        ly = ground - h * sc.rng.uniform(0.45, 1.0)
        side = sc.rng.choice([-1, 1])
        ellipse(sc, x + side * 22, ly, 24, 4.5, mix(color, "#ffffff", 0.1), 0.9, rot=side * sc.rng.uniform(15, 35))


def willow(sc, x, ground, s, color="#4f7a3a"):
    poly(sc, [(x - s * 0.05, ground), (x - s * 0.02, ground - s * 0.75), (x + s * 0.03, ground - s * 0.75), (x + s * 0.06, ground)], "#3a2a1e")
    for _ in range(26):
        sx = x + sc.rng.uniform(-s * 0.45, s * 0.45)
        sy = ground - s * sc.rng.uniform(0.7, 0.95)
        ln = s * sc.rng.uniform(0.35, 0.7)
        sc.add(f'<path d="M{f(sx)},{f(sy)} q{f(sc.rng.uniform(-12, 12))},{f(ln * 0.5)} {f(sc.rng.uniform(-20, 20))},{f(ln)}" '
               f'stroke="{color}" stroke-width="{f(sc.rng.uniform(2, 4))}" fill="none" opacity="0.85"/>')


def stairs(sc, xb, yb, wb, xt, yt, wt, n, color, edge):
    poly(sc, [(xb - wb / 2, yb), (xt - wt / 2, yt), (xt + wt / 2, yt), (xb + wb / 2, yb)], color)
    for i in range(1, n):
        t = i / n
        t2 = t ** 0.8
        cx, cy, w = xb + (xt - xb) * t2, yb + (yt - yb) * t2, wb + (wt - wb) * t2
        line(sc, cx - w / 2, cy, cx + w / 2, cy, edge, 1.2, 0.6)


def water(sc, top, stops, wave="#ffffff", n=70, bottom=H):
    rect(sc, 0, top, W, bottom - top, sc.lin(stops))
    for _ in range(n):
        y = sc.rng.uniform(top + 6, bottom)
        t = (y - top) / (bottom - top)
        x = sc.rng.uniform(0, W)
        l = 12 + t * 40
        sc.add(f'<path d="M{f(x)},{f(y)} q{f(l / 2)},{f(-3 - t * 4)} {f(l)},0" stroke="{wave}" stroke-width="{f(1 + t * 1.6)}" '
               f'fill="none" opacity="{f(0.25 + t * 0.35)}"/>')


def waterfall(sc, x, top, bottom, w):
    rect(sc, x, top, w, bottom - top, sc.lin([(0, "#cdeff0", 0.9), (1, "#e9fbfb", 0.95)]))
    for _ in range(14):
        lx = x + sc.rng.uniform(2, w - 2)
        line(sc, lx, top + sc.rng.uniform(0, 40), lx, bottom, "#ffffff", sc.rng.uniform(1, 3), sc.rng.uniform(0.3, 0.7))
    clouds(sc, x + w / 2, bottom, w * 3, 50, "#e9fbfb", 0.75, n=8, sd=8)


def rays(sc, x, y, spread, length, color, op=0.12, n=5):
    for i in range(n):
        a = -spread / 2 + spread * i / max(1, n - 1)
        x2 = x + math.sin(a) * length
        y2 = y + math.cos(a) * length
        w = 30 + i % 2 * 25
        poly(sc, [(x - 6, y), (x + 6, y), (x2 + w, y2), (x2 - w, y2)], sc.lin([(0, color, op * 2), (1, color, 0)]))


def birds(sc, n, x0, x1, y0, y1, color="#1a1010", size=10):
    for _ in range(n):
        x, y, s = sc.rng.uniform(x0, x1), sc.rng.uniform(y0, y1), size * sc.rng.uniform(0.6, 1.3)
        sc.add(f'<path d="M{f(x - s)},{f(y)} q{f(s / 2)},{f(-s * 0.6)} {f(s)},0 q{f(s / 2)},{f(-s * 0.6)} {f(s)},0" '
               f'stroke="{color}" stroke-width="{f(max(1.5, s * 0.22))}" fill="none"/>')


def stele(sc, x, ground, w, h, color, engraved=None):
    sc.add(f'<path d="M{f(x - w / 2)},{f(ground)} L{f(x - w / 2)},{f(ground - h + w * 0.25)} Q{f(x)},{f(ground - h - w * 0.15)} '
           f'{f(x + w / 2)},{f(ground - h + w * 0.25)} L{f(x + w / 2)},{f(ground)} Z" fill="{color}"/>')
    dark = mix(color, "#000000", 0.45)
    if engraved:
        text(sc, x, ground - h + w * 0.75, engraved, w * 0.42, dark, vertical=True)
    else:
        line(sc, x, ground - h * 0.82, x, ground - h * 0.12, dark, max(2, w * 0.06))
        line(sc, x - w * 0.22, ground - h * 0.3, x + w * 0.22, ground - h * 0.3, dark, max(2, w * 0.06))


def swordsman(sc, x, y, s, robe="#f4f2ea", flip=1):
    """屋脊上的白衣劍客剪影。"""
    ellipse(sc, x, y - s * 0.92, s * 0.1, s * 0.12, "#2a2228")
    sc.add(f'<path d="M{f(x - s * 0.08)},{f(y - s * 0.8)} L{f(x - s * 0.3 * flip)},{f(y)} L{f(x + s * 0.28 * flip)},{f(y)} '
           f'L{f(x + s * 0.1)},{f(y - s * 0.8)} Z" fill="{robe}"/>')
    sc.add(f'<path d="M{f(x)},{f(y - s * 0.72)} q{f(-s * 0.5 * flip)},{f(s * 0.1)} {f(-s * 0.75 * flip)},{f(s * 0.32)}" '
           f'stroke="{robe}" stroke-width="{f(s * 0.08)}" fill="none" stroke-linecap="round"/>')
    line(sc, x + s * 0.05 * flip, y - s * 0.65, x + s * 0.75 * flip, y - s * 0.95, "#dfe8ff", max(1.5, s * 0.035))


def ground(sc, y, stops):
    rect(sc, 0, y, W, H - y, sc.lin(stops))


# ───────────────────────── 場景 ─────────────────────────

def wudang(sc):
    sky(sc, [(0, "#6f9fc8"), (0.45, "#b9d3df"), (0.75, "#e3ece6"), (1, "#f2f4ec")])
    glow(sc, 360, 160, 280, "#fff6dc", 0.7)
    mountain(sc, 520, [(180, 250, 320, 1.2), (640, 190, 300, 1.1), (1480, 230, 300, 1.3)],
             sc.lin([(0, "#8fb0bd"), (1, "#d3e2e3")]), rough=8)
    pts = mountain(sc, 610, [(70, 260, 240, 1.4), (460, 170, 260, 1.2), (980, 150, 260, 1.1)],
                   sc.lin([(0, "#5f8580"), (1, "#b7cfca", 0.6)]), rough=10)
    streaks(sc, pts, "#3f6460", 40, 60, 0.25, 0, 700)
    cloud_sea(sc, 560, "#ffffff", 0.85)
    # 主峰與紫霄宮（右側）
    pts = mountain(sc, 860, [(1250, 600, 330, 1.0), (1520, 430, 220, 1.2)],
                   sc.lin([(0, "#3c5a4c"), (0.55, "#5f7d66"), (1, "#8ea592", 0.3)]), rough=14, step=5)
    streaks(sc, pts, "#26382f", 60, 90, 0.35, 1000, 1600)
    crag(sc, 1080, 1420, 300, 760, sc.lin([(0, "#4a6a58"), (0.6, "#3c5a4c"), (1, "#5f7d66", 0.4)]), spread=170,
         streak="#1e3028")
    rect(sc, 1060, 296, 380, 18, "#9c9888")
    stairs(sc, 1180, 640, 120, 1240, 314, 44, 26, "#b8b2a2", "#7a7466")
    hall(sc, 1290, 300, 120, 44, 34, "#9b3a2c", "#2f3d3a", tiers=1)
    hall(sc, 1095, 300, 110, 42, 32, "#9b3a2c", "#2f3d3a", tiers=1)
    hall(sc, 1175, 290, 150, 60, 44, "#a33c2c", "#2a3634", tiers=2)
    for x, y, s, ln in ((1040, 420, 120, -0.4), (1460, 400, 110, 0.4), (1400, 560, 140, 0.2)):
        pine(sc, x, y, s, "#1c3a2c", lean=ln)
    clouds(sc, 1240, 700, 700, 120, "#ffffff", 0.9, n=14, sd=14)
    # 左前景松石
    rock(sc, 170, 900, 420, 230, sc.lin([(0, "#4a5a50"), (1, "#26302a")]), edge="#7a8a80")
    pine(sc, 130, 700, 260, "#18342a", lean=0.35)
    pine(sc, 300, 720, 190, "#1f3c2e", lean=-0.3)
    fade_bottom(sc, 780, "#eef2ea", 0.7)


def shaolin(sc):
    sky(sc, [(0, "#7fb2de"), (0.5, "#d2e2e8"), (1, "#f3e6c4")])
    mountain(sc, 470, [(250, 200, 380, 0.9), (900, 150, 420, 0.8), (1400, 220, 360, 1.0)],
             sc.lin([(0, "#9aa58e"), (1, "#dcdcc6")]), rough=7)
    mountain(sc, 540, [(100, 140, 300, 0.8), (1250, 160, 320, 0.9)], sc.lin([(0, "#6f7f5e"), (1, "#c8c7a5")]), rough=8)
    mist(sc, 470, 120, "#f6ecd2", 0.6)
    ground(sc, 640, [(0, "#c3ae86"), (1, "#8a7558")])
    for i in range(12):
        x = -200 + i * 180
        line(sc, 800 + (x - 800) * 0.25, 640, x, 900, "#7a6648", 1.2, 0.35)
    # 紅牆
    rect(sc, -20, 520, W + 40, 125, sc.lin([(0, "#b23a2e"), (1, "#8a2a22")]))
    rect(sc, -20, 508, W + 40, 16, "#4d5560")
    line(sc, -20, 508, W + 20, 508, "#7a8590", 3)
    # 山門大殿（左）與塔林（右）
    hall(sc, 190, 650, 380, 110, 86, "#a3302a", "#3e4650", tiers=2, base_c="#a99c84")
    plaque(sc, 380, 472, 110, 34, "少林寺")
    stairs(sc, 380, 900, 300, 380, 650, 150, 14, "#b8a684", "#8a785a")
    pagoda(sc, 1390, 640, 160, 440, 7, "#d9cdb4", "#5a4e44", "#c9a050")
    pagoda(sc, 1230, 640, 80, 200, 4, "#cfc2a6", "#5a4e44", "#c9a050")
    pagoda(sc, 1540, 640, 70, 170, 3, "#cfc2a6", "#5a4e44", "#c9a050")
    gold = ["#e8b030", "#f2c84a", "#d99a20", "#f7d870"]
    tree(sc, 40, 820, 380, gold)
    tree(sc, 1590, 860, 340, gold)
    tree(sc, 660, 700, 200, gold)
    petals(sc, 60, gold, size=7)


def huashan(sc):
    sky(sc, [(0, "#1d4b7a"), (0.5, "#5f8fbf"), (1, "#c9dbe8")])
    pts = mountain(sc, 600, [(140, 330, 140, 1.4), (390, 250, 120, 1.5), (1470, 300, 150, 1.4), (1260, 210, 130, 1.5)],
                   sc.lin([(0, "#e6eef5"), (0.25, "#a9bccd"), (1, "#dbe6ee")]), rough=6, step=4)
    streaks(sc, pts, "#6d8399", 80, 70, 0.35)
    cloud_sea(sc, 560, "#f4f8fb", 0.9)
    # 主峰（右）
    pts = mountain(sc, 900, [(1170, 780, 190, 1.15), (1390, 560, 150, 1.3)],
                   sc.lin([(0, "#7d8e9e"), (0.4, "#5a6b7a"), (1, "#3e4b58")]), rough=12, step=4)
    streaks(sc, pts, "#ffffff", 70, 140, 0.5, 980, 1560)
    streaks(sc, pts, "#2a3440", 50, 160, 0.4, 980, 1560)
    pavilion(sc, 1140, 132, 60, 80, "#2a2f38", "#8a2a22", "#c9a050", "#8a8f94")
    # 長空棧道
    for i in range(18):
        x = 980 + i * 18
        y = 520 - i * 3
        rect(sc, x, y, 17, 5, "#6a4a2a")
        line(sc, x, y, x, y - 22, "#4a3420", 2)
    sc.add('<path d="M980,498 q90,12 180,-6 q90,-14 145,-10" stroke="#2a2a2a" stroke-width="1.5" fill="none"/>')
    pine(sc, 1050, 430, 110, "#1c3226", lean=-0.6)
    # 論劍石台（左前景）
    plateau(sc, -40, 520, 700, 260, sc.lin([(0, "#7c8794"), (1, "#3c4652")]), slope=80)
    rect(sc, -40, 694, 560, 12, "#a3adb8")
    for x in range(10, 520, 60):
        rect(sc, x, 662, 8, 34, "#5a646e")
    sc.add('<path d="M10,668 q30,10 60,0 q30,10 60,0 q30,10 60,0 q30,10 60,0 q30,10 60,0 q30,10 60,0 q30,10 60,0 q30,10 60,0" '
           'stroke="#2a2f35" stroke-width="2" fill="none"/>')
    stele(sc, 300, 700, 70, 150, "#8a9098", "華山論劍")
    pine(sc, 90, 700, 230, "#1a3024", lean=0.4)
    fade_bottom(sc, 800, "#c9dbe8", 0.5)


def taohuadao(sc):
    sky(sc, [(0, "#5fb4e8"), (0.55, "#b8dff2"), (0.82, "#f6dde8"), (1, "#fbe9ef")])
    glow(sc, 320, 140, 260, "#fffbe8", 0.6)
    for cx, cy in ((420, 230), (900, 170), (1250, 260)):
        clouds(sc, cx, cy, 320, 70, "#ffffff", 0.85, n=8, sd=7)
    mountain(sc, 565, [(260, 90, 200, 0.9), (600, 60, 160, 0.8), (880, 40, 120, 0.8)], "#8fb3c4", rough=4)
    water(sc, 560, [(0, "#8adbe6"), (0.35, "#2fb0c6"), (1, "#13708e")], "#ffffff", n=90)
    # 海島懸崖與亭子（右）
    poly(sc, [(1000, 900), (1050, 640), (1120, 520), (1180, 420), (1330, 390), (1480, 420), (1560, 470), (1640, 520), (1640, 900)],
         sc.lin([(0, "#7a6a5a"), (1, "#4a3e34")]))
    for x, y, s in ((1150, 470, 90), (1260, 420, 80), (1520, 470, 100)):
        tree(sc, x, y, s, ["#3f8a4a", "#5aa05a", "#2f6e3a"])
    pavilion(sc, 1320, 400, 90, 110, "#3a2f38", "#a3302a", "#d9b45a", "#9a8a78")
    sc.add('<path d="M1000,900 Q1080,860 1180,880 T1400,900" stroke="#ffffff" stroke-width="5" fill="none" opacity="0.6"/>')
    # 沙灘與桃花
    sc.add(f'<path d="M-20,700 Q260,690 520,780 T820,920 L-20,920 Z" fill="{sc.lin([(0, "#f4e3bc"), (1, "#e0c896")])}"/>')
    sc.add('<path d="M-20,702 Q260,692 520,782 T820,922" stroke="#ffffff" stroke-width="4" fill="none" opacity="0.7"/>')
    for x in (40, 75, 110):
        bamboo(sc, x, 760, 420)
    blossom_branch(sc, 220, 900, 160, 520, 26, density=60, size=14)
    blossom_branch(sc, 210, 760, 470, 560, 14, bend=-0.2, density=40, size=12)
    blossom_branch(sc, 1640, -20, 1300, 150, 22, bend=0.2, density=70, size=14)
    blossom_branch(sc, 1640, 120, 1430, 260, 14, density=40, size=12)
    petals(sc, 90, ["#f7a8c8", "#fcd3e3", "#ffffff", "#f48fb1"], size=7)


def guangmingding(sc):
    sky(sc, [(0, "#2a1c4a"), (0.35, "#7a3a5a"), (0.6, "#e06a40"), (0.76, "#ffb25e"), (1, "#ffd9a0")])
    glow(sc, 380, 560, 440, "#ffcf70", 0.85)
    disc(sc, 380, 560, 72, "#fff3c0", "#ffb84d")
    mountain(sc, 620, [(120, 220, 240, 1.2), (700, 160, 260, 1.1), (1500, 250, 260, 1.2)],
             sc.lin([(0, "#f4dcd2"), (0.15, "#9a5a6a"), (1, "#c8705a")]), rough=8)
    cloud_sea(sc, 620, "#ffc89a", 0.55)
    mountain(sc, 720, [(250, 120, 300, 0.9), (900, 90, 260, 0.9)], sc.lin([(0, "#4a2a40"), (1, "#8a4a4a")]), rough=8)
    # 光明頂石台與聖火旗（右）
    crag(sc, 1000, 1560, 400, 920, sc.lin([(0, "#5a3a3a"), (1, "#1e1418")]), spread=130, streak="#ff8a4a",
         streak_op=0.22)
    city_wall(sc, 1040, 1520, 330, 404, "#6a5048", merlon=20)
    gate_arch(sc, 1280, 404, 60, 58, "#1a1010")
    flag(sc, 1280, 330, 230, 120, 80, "#c8281e", wave=1.3)
    sc.add('<path d="M1340,118 q-22,26 -6,46 q-18,-6 -18,22 q14,-10 24,4 q10,-14 24,-4 q0,-28 -18,-22 q16,-20 -6,-46 '
           'q4,22 -6,30 q-10,-8 6,-30 Z" fill="#ffcf40"/>')
    for x in (1080, 1180, 1380, 1480):
        fire(sc, x, 318, 14)
    rock(sc, 120, 900, 380, 200, "#1c1216", edge="#ff8a4a")
    rock(sc, 520, 900, 260, 120, "#24181c", edge="#ff9a5a")


def gumu(sc):
    sky(sc, [(0, "#2a5a58"), (1, "#06161a")])
    rays(sc, 800, -40, 1.0, 900, "#b8f0e0", 0.05, n=6)
    rect(sc, 0, 0, W, H, sc.lin([(0, "#123b3c", 0.6), (1, "#0a2224", 0.9)]))
    # 兩側山壁
    poly(sc, [(-20, -20), (360, -20), (300, 180), (380, 420), (300, 700), (360, 920), (-20, 920)],
         sc.lin([(0, "#0f2a26"), (1, "#081a18")], x2=1, y2=0))
    poly(sc, [(1640, -20), (1260, -20), (1330, 220), (1240, 460), (1320, 720), (1260, 920), (1640, 920)],
         sc.lin([(0, "#081a18"), (1, "#0f2a26")], x2=1, y2=0))
    # 古墓石門（左中）
    rect(sc, 420, 300, 380, 360, sc.lin([(0, "#5a6a64"), (1, "#3a4844")]))
    rect(sc, 400, 280, 420, 36, "#6a7a74")
    gate_arch(sc, 610, 660, 200, 270, sc.lin([(0, "#020606"), (1, "#0c1c1c")]))
    for x in (460, 760):
        rect(sc, x - 16, 316, 32, 344, "#4a5854")
    text(sc, 610, 308, "古墓", 26, "#2a3632")
    stairs(sc, 610, 760, 320, 610, 660, 230, 6, "#4a5a56", "#2a3632")
    # 瀑布與寒潭
    waterfall(sc, 1110, 90, 690, 70)
    water(sc, 690, [(0, "#3fc3b4"), (1, "#0b4a52")], "#c8fff4", n=60)
    mist(sc, 640, 120, "#c8f0ea", 0.35)
    # 垂藤與石
    for x in range(20, 1600, 70):
        if 380 < x < 1240:
            continue
        ln = sc.rng.uniform(120, 420)
        sc.add(f'<path d="M{x},-10 q{f(sc.rng.uniform(-30, 30))},{f(ln / 2)} {f(sc.rng.uniform(-20, 20))},{f(ln)}" '
               f'stroke="#2f6e4a" stroke-width="3" fill="none" opacity="0.8"/>')
        for k in range(5):
            ellipse(sc, x + sc.rng.uniform(-14, 14), ln * (k + 1) / 6, 9, 4, "#3f8a5a", 0.85, rot=sc.rng.uniform(-40, 40))
    rock(sc, 980, 820, 220, 90, "#1c3432", edge="#4a7a72")
    rock(sc, 1420, 900, 360, 180, "#0c2220")
    rock(sc, 160, 900, 380, 160, "#0c2220")


def heimuya(sc):
    sky(sc, [(0, "#1a0408"), (0.4, "#5a0a14"), (0.75, "#a8222a"), (1, "#d8503e")])
    glow(sc, 1180, 230, 340, "#ff5a4a", 0.55)
    disc(sc, 1180, 230, 150, "#ff9a7a", "#c0242a")
    birds(sc, 9, 900, 1500, 120, 360, "#1a0408", 11)
    mountain(sc, 640, [(150, 230, 120, 1.6), (380, 280, 110, 1.7), (980, 200, 120, 1.6), (1420, 260, 120, 1.7)],
             "#3a0a12", rough=10, step=4)
    mountain(sc, 740, [(200, 160, 200, 1.3), (1250, 190, 220, 1.3)], "#24060c", rough=10)
    # 黑木崖（左）
    poly(sc, [(150, 920), (210, 600), (250, 420), (300, 300), (620, 290), (660, 420), (690, 640), (760, 920)],
         sc.lin([(0, "#2a0e14"), (1, "#0a0204")]))
    for _ in range(26):
        x = sc.rng.uniform(250, 660)
        line(sc, x, sc.rng.uniform(320, 500), x + sc.rng.uniform(-30, 30), sc.rng.uniform(600, 900), "#4a1a22", 2, 0.5)
    hall(sc, 360, 300, 200, 64, 52, "#3a0a10", "#140608", trim="#8a2a2a", base_c="#2a1014", tiers=2, lanterns=True)
    hall(sc, 280, 300, 70, 34, 26, "#3a0a10", "#140608", trim="#8a2a2a", base_c="#2a1014")
    hall(sc, 580, 300, 70, 34, 26, "#3a0a10", "#140608", trim="#8a2a2a", base_c="#2a1014")
    # 通往崖頂的長梯
    sc.add('<path d="M1600,900 L1200,700 L760,430" stroke="#3a1a1a" stroke-width="10" fill="none"/>')
    for i in range(40):
        t = i / 39
        x, y = (1600 + (1200 - 1600) * t * 2, 900 + (700 - 900) * t * 2) if t < 0.5 else \
               (1200 + (760 - 1200) * (t - 0.5) * 2, 700 + (430 - 700) * (t - 0.5) * 2)
        line(sc, x, y - 6, x, y - 22, "#2a0a0a", 2)
    fade_bottom(sc, 700, "#5a0a14", 0.7)


def xiangyang(sc):
    sky(sc, [(0, "#4f8fcf"), (0.6, "#bcd6ea"), (1, "#eef3f2")])
    for cx, cy in ((300, 160), (820, 120), (1350, 190)):
        clouds(sc, cx, cy, 360, 70, "#ffffff", 0.85, n=8, sd=7)
    mountain(sc, 470, [(250, 120, 380, 0.8), (1000, 90, 400, 0.8), (1500, 130, 300, 0.9)],
             sc.lin([(0, "#93a9b4"), (1, "#cbd7da")]), rough=6)
    smoke(sc, 240, 330, 300)
    # 城牆、城門樓
    city_wall(sc, -20, W + 20, 400, 640, "#8e8a80")
    gate_arch(sc, 1150, 640, 120, 150, "#2a2620")
    hall(sc, 1020, 400, 260, 70, 62, "#8c2f26", "#3a3e46", tiers=2, base_c="#8e8a80")
    for x in (360, 720, 1480):
        hall(sc, x - 50, 400, 100, 40, 34, "#8c2f26", "#3a3e46", base_c="#8e8a80")
    fire(sc, 240, 386, 16)
    for x, c, s in ((140, "#c0281e", "宋"), (520, "#c0281e", "宋"), (880, "#1e2a3a", "郭"), (1400, "#c0281e", "宋"),
                    (1560, "#1e2a3a", "郭")):
        flag(sc, x, 392, 120, 56, 40, c, s, wave=sc.rng.uniform(0.8, 1.3))
    # 漢水與前景
    sc.add(f'<path d="M-20,640 L600,640 Q420,760 160,920 L-20,920 Z" fill="{sc.lin([(0, "#5fa0c8"), (1, "#2a6a90")])}"/>')
    ground(sc, 640, [(0, "#8ea86a", 0), (0.01, "#8ea86a"), (1, "#5a7a42")])
    sc.add(f'<path d="M-20,640 L600,640 Q420,760 160,920 L-20,920 Z" fill="{sc.lin([(0, "#6aaad0"), (1, "#2a6a90")])}"/>')
    stairs(sc, 1150, 900, 340, 1150, 640, 130, 10, "#b8ad94", "#8a7f68")
    for x, s in ((1420, 220), (1560, 260), (760, 160)):
        tree(sc, x, 900 if s > 200 else 760, s, ["#3f7a3a", "#5a9a4a", "#2f5e2e"])


def zijin(sc):
    sky(sc, [(0, "#07061a"), (0.5, "#1e1a4a"), (0.85, "#4a3d7c"), (1, "#6a5a96")])
    stars(sc, 160, 520)
    glow(sc, 1180, 220, 330, "#e8e2ff", 0.45)
    disc(sc, 1180, 220, 118, "#fffdf5", "#d9d2f0")
    clouds(sc, 1150, 260, 520, 40, "#b9b0e0", 0.3, n=10, sd=6)
    # 遠處宮殿屋頂
    for x in range(-60, W + 60, 170):
        hall(sc, x, 600, 140, 30, 34, "#2a1a3a", "#3a2a50", trim="#7a6aa0", base_c="#2a2440")
    # 太和殿（左）於三層漢白玉台基
    for i, (x0, x1, y) in enumerate(((60, 860, 760), (110, 810, 712), (160, 760, 664))):
        rect(sc, x0, y, x1 - x0, 48, sc.lin([(0, "#d9d2e6"), (1, "#8a82a0")]))
        for x in range(int(x0) + 10, int(x1), 26):
            line(sc, x, y - 14, x, y, "#c9c2d8", 3)
        line(sc, x0, y - 14, x1, y - 14, "#c9c2d8", 3)
    top = hall(sc, 210, 664, 500, 120, 90, "#5a1a26", sc.lin([(0, "#e6c46a"), (1, "#8a6a2a")]), trim="#ffe9a0",
               base_c="#b9b2c8", tiers=2)
    ridge_y = top - 90 * 0.62 - 120 * 0.42 - 90 * 0.85
    swordsman(sc, 330, ridge_y + 4, 60, flip=1)
    swordsman(sc, 590, ridge_y + 4, 60, flip=-1)
    hall(sc, 1260, 700, 280, 80, 64, "#4a1622", sc.lin([(0, "#d9b45a"), (1, "#7a5a26")]), trim="#ffe9a0",
         base_c="#a9a2b8")
    ground(sc, 800, [(0, "#3a3456"), (1, "#14122a")])
    glow(sc, 1180, 860, 300, "#cfc8f0", 0.15)


def zuixianlou(sc):
    sky(sc, [(0, "#14102a"), (0.45, "#3a1f3a"), (0.78, "#a24a2a"), (1, "#e08a40")])
    stars(sc, 50, 300)
    for x in range(-40, W + 40, 120):
        hall(sc, x, 620, 100, 34, 32, "#2a1a22", "#1e1218", trim="#5a3a3a", base_c="#2a1a22",
             lit="#ffb85a" if sc.rng.random() < 0.4 else None)
    # 醉仙樓（左）三層木樓
    wall, roof_c = "#6a3a22", "#2a1a1a"
    hall(sc, 120, 780, 520, 130, 70, wall, roof_c, trim="#d9a640", base_c="#5a4a3a", lit="#ffcf70", lanterns=True)
    hall(sc, 150, 780 - 36 - 130 - 50, 460, 105, 62, wall, roof_c, trim="#d9a640", base_c="#7a4a2a", lit="#ffcf70",
         lanterns=True)
    hall(sc, 190, 780 - 36 - 130 - 50 - 29 - 105 - 46, 380, 90, 58, wall, roof_c, trim="#d9a640", base_c="#7a4a2a",
         lit="#ffcf70", lanterns=True)
    plaque(sc, 380, 470, 150, 40, "醉仙樓", bg="#1a0e08")
    flag(sc, 720, 790, 330, 90, 150, "#f2e6c8", "酒", fg="#a3241e", wave=1.4, pole="#2a1a10")
    sc.add('<path d="M600,260 Q1000,360 1500,250" stroke="#2a1a10" stroke-width="2" fill="none"/>')
    for i in range(9):
        t = (i + 1) / 10
        x = 600 + 900 * t
        y = (1 - t) ** 2 * 260 + 2 * (1 - t) * t * 360 + t * t * 250
        lantern(sc, x, y + 22, 13)
    willow(sc, 1420, 800, 420, "#4f6a2a")
    ground(sc, 780, [(0, "#5a3a24"), (1, "#24140c")])
    glow(sc, 380, 800, 420, "#ffb060", 0.3)


def zhongnan(sc):
    sky(sc, [(0, "#8fb4c8"), (0.5, "#cfe0e2"), (1, "#eef2ea")])
    pts = mountain(sc, 540, [(1300, 330, 260, 1.2), (1520, 250, 200, 1.3), (950, 180, 300, 1.0)],
                   sc.lin([(0, "#7f9aa6"), (1, "#c9d8da")]), rough=8)
    streaks(sc, pts, "#5f7a86", 40, 70, 0.3)
    cloud_sea(sc, 520, "#ffffff", 0.85)
    pts = mountain(sc, 680, [(180, 240, 360, 0.9), (1350, 270, 330, 1.0)],
                   sc.lin([(0, "#4f6e5e"), (1, "#9ab4a2", 0.5)]), rough=10)
    streaks(sc, pts, "#2f4a3e", 50, 90, 0.3)
    # 重陽宮（右）
    crag(sc, 1080, 1560, 500, 760, sc.lin([(0, "#5f7a68"), (1, "#56705e", 0.6)]), spread=110, streak="#2f4a3e",
         streak_op=0.25)
    rect(sc, 1060, 494, 520, 14, "#a8a494")
    hall(sc, 1100, 500, 110, 40, 32, "#9a3428", "#3a4248")
    hall(sc, 1430, 500, 110, 40, 32, "#9a3428", "#3a4248")
    hall(sc, 1220, 500, 200, 64, 50, "#9a3428", "#3a4248", tiers=2)
    stairs(sc, 1320, 900, 220, 1320, 508, 70, 24, "#b5b0a0", "#7a7566")
    # 劍碑林（左前景）
    for x, h in ((70, 200), (160, 160), (250, 230), (350, 170), (440, 210)):
        stele(sc, x, 870, 64, h, "#7d8580")
    stele(sc, 250, 870, 64, 230, "#858d88", "劍碑")
    pine(sc, 560, 880, 300, "#1c3a2c", lean=0.3)
    pine(sc, 1560, 900, 260, "#1c3a2c", lean=-0.35)
    clouds(sc, 800, 780, 900, 120, "#ffffff", 0.7, n=14, sd=14)
    fade_bottom(sc, 800, "#eef2ea", 0.5)


def juxianzhuang(sc):
    sky(sc, [(0, "#0e0a14"), (0.6, "#2a1420"), (1, "#4a2018")])
    stars(sc, 70, 300)
    for x in range(-60, W + 60, 90):
        tree(sc, x, 520, sc.rng.uniform(160, 240), ["#140c10", "#1c1014", "#100a0c"], trunk="#0c0608")
    # 院牆與燈籠
    rect(sc, -20, 470, W + 40, 140, sc.lin([(0, "#4a3428"), (1, "#2a1c16")]))
    rect(sc, -20, 460, W + 40, 14, "#1e1414")
    for x in range(60, W, 160):
        lantern(sc, x, 500, 12)
    # 正廳（左）
    hall(sc, 140, 640, 500, 130, 96, "#6a2a1e", "#1e1414", trim="#d9a640", base_c="#6a5a4a", tiers=2,
         lit="#ffc060", lanterns=True)
    plaque(sc, 390, 410, 150, 40, "聚賢莊", bg="#1a0e08")
    lantern(sc, 230, 470, 22)
    lantern(sc, 550, 470, 22)
    stairs(sc, 390, 900, 380, 390, 640, 230, 10, "#7a6a58", "#4a3e32")
    # 側廂（右）
    hall(sc, 1120, 640, 380, 100, 70, "#5a2418", "#1e1414", trim="#c99640", base_c="#5a4a3a", lit="#ffb050", lanterns=True)
    ground(sc, 640, [(0, "#4a3426"), (1, "#1a100a")])
    glow(sc, 800, 820, 520, "#ffb060", 0.22)
    for x in (760, 980):
        line(sc, x, 900, x, 700, "#2a1a10", 6)
        fire(sc, x, 700, 18)
    # 漫天英雄帖
    for _ in range(26):
        x, y = sc.rng.uniform(80, 1520), sc.rng.uniform(60, 420)
        rot = sc.rng.uniform(-40, 40)
        sc.add(f'<g transform="rotate({f(rot)} {f(x)} {f(y)})"><rect x="{f(x - 10)}" y="{f(y - 14)}" width="20" '
               f'height="28" fill="#b8202a" stroke="#e6c46a" stroke-width="1.5"/>'
               f'<line x1="{f(x)}" y1="{f(y - 9)}" x2="{f(x)}" y2="{f(y + 9)}" stroke="#e6c46a" stroke-width="1.5"/></g>')


SCENES = {
    "wudang": wudang, "shaolin": shaolin, "huashan": huashan, "taohuadao": taohuadao,
    "guangmingding": guangmingding, "gumu": gumu, "heimuya": heimuya, "xiangyang": xiangyang,
    "zijin": zijin, "zuixianlou": zuixianlou, "zhongnan": zhongnan, "juxianzhuang": juxianzhuang,
}

if __name__ == "__main__":
    out = Path(sys.argv[1])
    out.mkdir(parents=True, exist_ok=True)
    only = sys.argv[2:] or list(SCENES)
    for i, (vid, fn) in enumerate(SCENES.items()):
        if vid not in only:
            continue
        sc = Scene(seed=1000 + i)
        fn(sc)
        data = sc.svg()
        (out / f"{vid}.svg").write_text(data, encoding="utf-8")
        print(f"{vid}: {len(data) // 1024} KB")
