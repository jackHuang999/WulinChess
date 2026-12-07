"""以程式合成遊戲音效並輸出 MP3。需要 numpy、scipy、lameenc。

用法：python tools/sfx-art/generate.py  （輸出到 frontend/src/assets/wuxia/sfx/，改完需重新打包）
"""
from pathlib import Path

import lameenc
import numpy as np
from scipy.signal import butter, fftconvolve, sosfilt

SR = 44100
OUT = Path(__file__).resolve().parents[2] / "frontend/src/assets/wuxia/sfx"
rng = np.random.default_rng(11)


def times(dur):
    return np.arange(int(round(dur * SR))) / SR


def band(x, lo, hi, order=2):
    return sosfilt(butter(order, [lo, hi], "bandpass", fs=SR, output="sos"), x)


def lowpass(x, f, order=2):
    return sosfilt(butter(order, f, "lowpass", fs=SR, output="sos"), x)


def highpass(x, f, order=2):
    return sosfilt(butter(order, f, "highpass", fs=SR, output="sos"), x)


def noise(n):
    return rng.standard_normal(n)


def unit(x):
    return x / (np.abs(x).max() + 1e-12)


def place(buf, at, sig, gain=1.0):
    i = int(at * SR)
    m = min(len(sig), len(buf) - i)
    buf[i:i + m] += sig[:m] * gain


def reverb(x, decay, wet):
    t = times(decay)
    ir = lowpass(noise(len(t)) * np.exp(-t * 6.9 / decay), 6000)
    ir[: int(0.012 * SR)] = 0
    ir /= np.sqrt((ir ** 2).sum())
    return x + wet * fftconvolve(x, ir)[: len(x)]


def modes(t, table):
    """衰減正弦疊加：模擬敲擊物體的共鳴。table = [(頻率, 音量, 衰減率)]"""
    return sum(g * np.sin(2 * np.pi * f * t) * np.exp(-t * d) for f, g, d in table)


def wood_hit(dur, pitch=1.0):
    t = times(dur)
    body = modes(t, [(f * pitch, g, d) for f, g, d in
                     [(430, .8, 45), (1120, 1.0, 60), (2180, .7, 85), (3460, .45, 120), (5200, .2, 170)]])
    click = band(noise(len(t)), 1800, 8000) * np.exp(-t * 420)
    return unit(body + 1.4 * unit(click))


def flip():
    x = np.zeros(len(times(0.2)))
    t = times(0.13)
    p = t / t[-1]
    env = np.where(p < 0.4, (p / 0.4) ** 1.5, ((1 - p) / 0.6) ** 2)
    own = np.random.default_rng(23)  # 獨立亂數：調整本音效不影響其他音效
    grain = lowpass(np.abs(own.standard_normal(len(t))), 220)  # 忽強忽弱的顆粒感，像表面互相摩擦
    swish = band(own.standard_normal(len(t)), 2000, 7500) * env * (grain / grain.mean()) ** 2
    noise(8379)  # 維持共用亂數序列的位置
    place(x, 0.0, unit(swish))
    return reverb(x, 0.1, 0.12)


def tick():
    """抽籤動畫的切換聲：短促清脆的木魚點擊，會連續密集播放，所以又短又輕。"""
    return wood_hit(0.09, pitch=1.35)


def swept_noise(t, centre, width=0.55):
    """中心頻率隨時間變化的帶通雜訊（以短時頻域濾波實作）。"""
    size, hop = 1024, 256
    src = noise(len(t) + size)
    out = np.zeros(len(t) + size)
    win = np.hanning(size)
    freqs = np.fft.rfftfreq(size, 1 / SR)
    for i in range(0, len(t), hop):
        c = centre[min(i, len(t) - 1)]
        shape = np.exp(-0.5 * (np.log2(np.maximum(freqs, 20) / c) / width) ** 2)
        out[i:i + size] += np.fft.irfft(np.fft.rfft(src[i:i + size] * win) * shape) * win
    return unit(out[: len(t)])


def move():
    t = times(0.3)
    p = t / t[-1]
    centre = 500 * 2 ** (3.4 * np.sin(np.pi * p ** 0.8))
    env = np.where(p < 0.55, (p / 0.55) ** 2.2, ((1 - p) / 0.45) ** 1.8)
    return swept_noise(t, centre) * env


def ultimate():
    x = np.zeros(len(times(3.0)))
    burst_at = 2.5
    t = times(burst_at)
    p = t / burst_at
    f = 70 * 2 ** (3.6 * p ** 1.6)
    ph = 2 * np.pi * np.cumsum(f) / SR
    saw = sum(np.sin(k * ph * d) / k for d in (1, 1.007, 0.993) for k in range(1, 9))
    tremolo = 0.65 + 0.35 * np.sin(2 * np.pi * np.cumsum(6 + 30 * p ** 2) / SR)
    charge = unit(saw) * tremolo + 0.8 * swept_noise(t, 300 * 2 ** (4.6 * p), 0.45)
    charge *= p ** 1.7
    charge[-int(0.03 * SR):] *= np.linspace(1, 0, int(0.03 * SR))
    place(x, 0.0, unit(charge), 0.6)

    b = times(3.0 - burst_at)
    boom_f = 38 + 110 * np.exp(-b * 14)
    boom = np.sin(2 * np.pi * np.cumsum(boom_f) / SR) * np.exp(-b * 6.0)
    blast = lowpass(noise(len(b)), 2400) * np.exp(-b * 9.0)
    crack = highpass(noise(len(b)), 2500) * np.exp(-b * 20)
    gong = modes(b, [(f, g, d) for f, g, d in
                     [(196, .8, 5), (277, .6, 5.5), (415, .5, 6), (622, .35, 7), (1180, .2, 9)]])
    hit = 1.1 * boom + 0.9 * unit(blast) + 0.55 * unit(crack) + 0.45 * unit(gong)
    place(x, burst_at, np.tanh(1.8 * unit(hit)), 1.0)
    noise(28665)  # 維持亂數序列長度，調整本音效時不影響後面的音效
    y = reverb(x, 1.0, 0.22)
    end = int(0.18 * SR)
    y[-end:] *= np.linspace(1, 0, end) ** 1.5
    return y


def brass(freq, dur, bright=1.0):
    t = times(dur)
    vib = 1 + 0.006 * np.sin(2 * np.pi * 5.5 * t) * np.clip((t - 0.2) / 0.3, 0, 1)
    y = np.zeros_like(t)
    open_ = 1 - np.exp(-t / 0.035)
    for det in (0.996, 1.0, 1.005):
        ph = 2 * np.pi * np.cumsum(freq * det * vib * (1 - 0.03 * np.exp(-t / 0.025))) / SR
        for k in range(1, 16):
            if k * freq < 12000:
                y += np.sin(k * ph) * (open_ * bright) ** (0.45 * (k - 1)) / k ** 0.85
    env = np.clip(t / 0.018, 0, 1) * (0.82 + 0.18 * np.exp(-t / 0.12))
    env *= np.clip((dur - t) / 0.09, 0, 1)
    return unit(y * env)


def sparkle(x, start, end, count, gain):
    for _ in range(count):
        t = times(0.35)
        f = rng.uniform(3200, 8800)
        place(x, rng.uniform(start, end), modes(t, [(f, 1, 16), (f * 1.51, .5, 24)]), gain * rng.uniform(.4, 1))


def victory():
    x = np.zeros(len(times(2.0)))
    for at, f, d in [(0.00, 392.0, .16), (0.15, 523.3, .16), (0.30, 659.3, .16)]:
        place(x, at, brass(f, d), 0.42)
        place(x, at, brass(f / 2, d, 0.8), 0.2)
    for f, g in [(261.6, .24), (523.3, .26), (659.3, .22), (784.0, .30), (1046.5, .18)]:
        place(x, 0.46, brass(f, 1.4), g)
    t = times(1.2)
    place(x, 0.46, unit(highpass(noise(len(t)), 5000) * np.exp(-t * 4.5)), 0.3)  # 鈸
    sparkle(x, 0.5, 1.55, 26, 0.09)
    return reverb(x, 0.9, 0.3)


def defeat():
    x = np.zeros(len(times(2.0)))
    t = times(1.2)
    thud = np.sin(2 * np.pi * np.cumsum(42 + 75 * np.exp(-t * 18)) / SR) * np.exp(-t * 4.2)
    thud += 0.8 * unit(lowpass(noise(len(t)), 380)) * np.exp(-t * 13)
    thud += 0.35 * modes(t, [(98, 1, 4), (147, .6, 6), (233, .4, 9)])
    place(x, 0.0, np.tanh(1.6 * unit(thud)), 0.95)
    # 三個下行音，最後一音持續下滑
    for at, f, d, drop in [(0.30, 220.0, .34, 0), (0.62, 196.0, .34, 0), (0.94, 174.6, 1.0, 3.0)]:
        tt = times(d)
        fr = f * 2 ** (-drop * (tt / d) ** 1.5 / 12) * (1 + 0.008 * np.sin(2 * np.pi * 5 * tt))
        ph = 2 * np.pi * np.cumsum(fr) / SR
        y = sum(np.sin(k * ph * det) / k ** 1.4 for det in (1, 1.006) for k in range(1, 10))
        y += 0.5 * np.sin(ph * 1.189) + 0.6 * np.sin(ph / 2)  # 小三度與低八度
        env = np.clip(tt / 0.05, 0, 1) * np.clip((d - tt) / (d * 0.45), 0, 1)
        place(x, at, unit(lowpass(y, 1300) * env), 0.42)
    return reverb(x, 1.1, 0.3)


def voice(dur):
    """一位群眾的「喔——」「耶——」：鋸齒聲源加母音共振峰。"""
    t = times(dur)
    f0 = rng.uniform(120, 420)
    glide = 1 + rng.uniform(.08, .3) * np.sin(np.pi * np.clip(t / dur, 0, 1))
    jitter = lowpass(noise(len(t)), 12)
    jitter /= jitter.std() + 1e-12
    fr = f0 * glide * (1 + 0.02 * jitter + 0.015 * np.sin(2 * np.pi * rng.uniform(4, 7) * t))
    ph = np.cumsum(fr) / SR
    src = 2 * (ph % 1) - 1 + 0.5 * noise(len(t))
    f1, f2 = [(750, 1200), (560, 900), (530, 1850), (800, 1350)][rng.integers(4)]
    scale = rng.uniform(.9, 1.18)
    y = band(src, f1 * scale * .82, f1 * scale * 1.2) + 0.7 * band(src, f2 * scale * .87, f2 * scale * 1.15)
    y += 0.18 * band(src, 2500, 3500)
    env = np.clip(t / rng.uniform(.06, .25), 0, 1) * np.clip((dur - t) / rng.uniform(.2, .5), 0, 1)
    return unit(y * env)


def cheer():
    x = np.zeros(len(times(3.0)))
    for i in range(180):
        at = abs(rng.normal(0, 0.22)) if i < 110 else rng.uniform(0.8, 1.8)  # 第二波歡呼
        place(x, at, voice(min(rng.uniform(.8, 2.1), 3.0 - at)), rng.uniform(.03, .1))
    x = unit(x)
    claps = np.zeros_like(x)
    for _ in range(650):
        t = times(0.03)
        lo = rng.uniform(700, 1800)
        place(claps, rng.uniform(0.05, 2.9), unit(band(noise(len(t)), lo, lo * 2.6) * np.exp(-t * 260)), rng.uniform(.1, .5))
    t = times(3.0)
    roar = unit(band(noise(len(t)), 300, 2600))
    x = x + 0.42 * unit(claps) + 0.22 * roar
    for _ in range(5):  # 口哨
        d = rng.uniform(.3, .55)
        tt = times(d)
        fr = rng.uniform(1800, 2600) * (1 + 0.3 * np.sin(np.pi * tt / d))
        place(x, rng.uniform(.25, 2.2), np.sin(2 * np.pi * np.cumsum(fr) / SR) * np.sin(np.pi * tt / d), 0.07)
    env = np.clip(t / 0.18, 0, 1) * np.clip((3.0 - t) / 0.7, 0, 1)
    return reverb(x * env, 0.9, 0.35) * np.clip((3.0 - t) / 0.12, 0, 1)


def check_alarm():
    x = np.zeros(len(times(0.5)))
    for at, f in [(0.0, 880.0), (0.23, 880.0)]:
        t = times(0.2)
        tone = sum(np.sin(2 * np.pi * f * r * t) * g for r, g in [(1, 1), (1.414, .7), (2, .45), (3, .3), (4.2, .15)])
        env = np.clip(t / 0.004, 0, 1) * np.exp(-t * 9) * np.clip((0.2 - t) / 0.03, 0, 1)
        place(x, at, unit(tone * env), 0.8)
        place(x, at, wood_hit(0.1, 0.55) , 0.5)
    return reverb(x, 0.2, 0.18)


# 檔名, 合成函式, 秒數, 目標峰值 (dBFS)
SOUNDS = [
    ("02-flip", flip, 0.2, -5.8),
    ("03-move", move, 0.3, -10.6),
    ("04-ultimate", ultimate, 3.0, -1.0),
    ("05-victory", victory, 2.0, -2.0),
    ("06-defeat", defeat, 2.0, -0.8),
    ("07-champion-cheer", cheer, 3.0, -2.0),
    ("08-check-warning", check_alarm, 0.5, -4.9),
    ("09-tick", tick, 0.09, -9.0),
]


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    noise(21609)  # 原 01-capture 用掉的亂數：保留位置，其他音效才不會跟著改變
    for name, make, dur, peak in SOUNDS:
        x = highpass(make(), 30)[: len(times(dur))]
        edge = int(0.006 * SR)
        x[-edge:] *= np.linspace(1, 0, edge)
        x = unit(x) * 10 ** (peak / 20)
        pcm = (x * 32767).astype("<i2")
        enc = lameenc.Encoder()
        enc.set_bit_rate(192)
        enc.set_in_sample_rate(SR)
        enc.set_channels(1)
        enc.set_quality(2)
        data = enc.encode(pcm.tobytes()) + enc.flush()
        (OUT / f"{name}.mp3").write_bytes(data)
        rms = 20 * np.log10(np.sqrt((x ** 2).mean()))
        print(f"{name:20s} {len(x) / SR:.2f}s peak={peak}dB rms={rms:.1f}dB {len(data)} bytes")


if __name__ == "__main__":
    main()
