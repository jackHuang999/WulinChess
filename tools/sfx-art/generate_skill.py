"""合成絕技暗棋的兩個音效（10-skill、11-skill-countered）。需要 numpy、scipy、lameenc。

用法：python tools/sfx-art/generate_skill.py
只寫出這兩個檔案；其他音效由 generate.py 產生，這裡只借用它的合成函式，不會重產。
"""
import lameenc
import numpy as np

from generate import OUT, SR, highpass, modes, place, reverb, swept_noise, times, unit, wood_hit


def skill():
    """招式發動：一道上揚的破風聲接清亮的磬音。比大絕招短、輕。"""
    x = np.zeros(len(times(0.9)))
    t = times(0.34)
    p = t / t[-1]
    whoosh = swept_noise(t, 500 + 3600 * p ** 1.6) * np.sin(np.pi * p) ** 1.4
    place(x, 0.0, unit(whoosh), 0.6)
    bell = times(0.6)
    for at, f, g in [(0.24, 1318.5, 0.8), (0.34, 1975.5, 0.55)]:
        place(x, at, unit(modes(bell, [(f, 1, 7), (f * 2.01, .35, 11), (f * 3.02, .15, 16)])), g)
    return reverb(x, 0.35, 0.22)


def countered():
    """被識破：兩下悶木聲接一個往下掉的音。"""
    x = np.zeros(len(times(0.75)))
    place(x, 0.0, wood_hit(0.12, 0.6), 0.8)
    place(x, 0.13, wood_hit(0.12, 0.45), 0.8)
    t = times(0.42)
    freq = 520 * (0.45 ** (t / t[-1]))
    phase = 2 * np.pi * np.cumsum(freq) / SR
    tone = (np.sin(phase) + 0.35 * np.sin(2 * phase) + 0.15 * np.sin(3 * phase))
    env = np.clip(t / 0.01, 0, 1) * np.clip((t[-1] - t) / 0.18, 0, 1)
    place(x, 0.27, unit(tone * env), 0.65)
    return reverb(x, 0.2, 0.16)


# 檔名, 合成函式, 秒數, 目標峰值 (dBFS)
SOUNDS = [
    ("10-skill", skill, 0.9, -5.0),
    ("11-skill-countered", countered, 0.75, -5.0),
]


def main():
    for name, make, dur, peak in SOUNDS:
        x = highpass(make(), 30)[: len(times(dur))]
        edge = int(0.006 * SR)
        x[-edge:] *= np.linspace(1, 0, edge)
        x = unit(x) * 10 ** (peak / 20)
        enc = lameenc.Encoder()
        enc.set_bit_rate(192)
        enc.set_in_sample_rate(SR)
        enc.set_channels(1)
        enc.set_quality(2)
        data = enc.encode((x * 32767).astype("<i2").tobytes()) + enc.flush()
        (OUT / f"{name}.mp3").write_bytes(data)
        print(f"{name:20s} {len(x) / SR:.2f}s peak={peak}dB {len(data)} bytes")


if __name__ == "__main__":
    main()
