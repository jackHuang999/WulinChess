import { Injectable } from '@angular/core';
import { SoundService } from './sound.service';

const OFF_KEY = 'wulinchess_music_off';
/** 背景音樂音量（素材約 -14 dB，壓低以免蓋過音效與台詞閱讀）。 */
const VOLUME = 0.25;
/** 大絕招、勝負音效播放時的音量。 */
const DUCK_VOLUME = 0.07;
/** 循環接點的交疊秒數。 */
const CROSSFADE = 4;
const FADE_OUT = 0.8;
/** 提早排定下一輪的秒數（背景分頁的計時器會被放慢）。 */
const SCHEDULE_AHEAD = 12;

interface Playback {
  context: AudioContext;
  output: GainNode;
  sources: Set<AudioBufferSourceNode>;
  timer?: ReturnType<typeof setTimeout>;
}

/**
 * 場地背景音樂：循環播放，首尾交疊淡接（素材結尾多半有淡出）。
 * 分頁在背景時靜音，避免多個場地分頁同時出聲；開關存 localStorage，各分頁共用。
 */
@Injectable({ providedIn: 'root' })
export class MusicService {
  enabled = this.readEnabled();

  private url: string | null = null;
  private playback?: Playback;
  /** 每次換曲或停止就遞增，讓載入中的舊請求作廢。 */
  private generation = 0;
  private duckUntil = 0;
  private duckTimer?: ReturnType<typeof setTimeout>;

  constructor(private sound: SoundService) {
    document.addEventListener('visibilitychange', () => this.applyVolume(0.4));
    window.addEventListener('storage', e => {
      if (e.key === OFF_KEY) this.applyEnabled(e.newValue !== '1');
    });
  }

  /** 播放指定曲目；同一首正在播放（或載入中）時不重來。 */
  play(url: string): void {
    if (url === this.url) return;
    this.halt();
    this.url = url;
    this.start();
  }

  stop(): void {
    this.url = null;
    this.halt();
  }

  /** 暫時壓低音樂，讓音效清楚。 */
  duck(ms: number): void {
    this.duckUntil = Math.max(this.duckUntil, Date.now() + ms);
    this.applyVolume(0.2);
    clearTimeout(this.duckTimer);
    this.duckTimer = setTimeout(() => this.applyVolume(1.2), this.duckUntil - Date.now() + 20);
  }

  toggle(): void {
    this.applyEnabled(!this.enabled);
    try { localStorage.setItem(OFF_KEY, this.enabled ? '0' : '1'); } catch { /* 無法儲存時只影響本頁 */ }
  }

  private applyEnabled(enabled: boolean): void {
    if (enabled === this.enabled) return;
    this.enabled = enabled;
    if (enabled) this.start();
    else this.halt();
  }

  private async start(): Promise<void> {
    const url = this.url;
    if (!url || !this.enabled) return;
    const generation = ++this.generation;
    try {
      const context = await this.sound.ready;
      if (generation !== this.generation) return;
      const response = await fetch(encodeURI(url));
      if (!response.ok) throw new Error(response.statusText);
      const buffer = await context.decodeAudioData(await response.arrayBuffer());
      if (generation !== this.generation) return;
      const output = context.createGain();
      output.gain.value = this.targetVolume();
      output.connect(context.destination);
      const playback: Playback = { context, output, sources: new Set() };
      this.playback = playback;
      const [from, to] = this.audibleRange(buffer);
      this.schedule(playback, buffer, from, to, context.currentTime + 0.05, 1.5);
    } catch {
      if (generation === this.generation) this.url = null;   // 載入失敗：下次進入場地再試
    }
  }

  private schedule(p: Playback, buffer: AudioBuffer, from: number, to: number, at: number, fadeIn: number): void {
    const length = to - from;
    const overlap = Math.min(CROSSFADE, length / 3);
    const source = p.context.createBufferSource();
    source.buffer = buffer;
    const gain = p.context.createGain();
    gain.gain.setValueAtTime(0, at);
    gain.gain.linearRampToValueAtTime(1, at + Math.min(fadeIn, overlap));
    gain.gain.setValueAtTime(1, at + length - overlap);
    gain.gain.linearRampToValueAtTime(0, at + length);
    source.connect(gain).connect(p.output);
    source.onended = () => { p.sources.delete(source); gain.disconnect(); };
    source.start(at, from, length);
    p.sources.add(source);

    const next = at + length - overlap;
    p.timer = setTimeout(
      () => this.schedule(p, buffer, from, to, Math.max(next, p.context.currentTime), overlap),
      Math.max(0, next - p.context.currentTime - SCHEDULE_AHEAD) * 1000);
  }

  /** 去掉開頭的空白與結尾淡到聽不見的部分，回傳循環使用的起訖秒數。 */
  private audibleRange(buffer: AudioBuffer): [number, number] {
    const data = buffer.getChannelData(0);
    const size = Math.floor(buffer.sampleRate / 10);
    const levels: number[] = [];
    for (let i = 0; i + size <= data.length; i += size) {
      let sum = 0;
      for (let j = i; j < i + size; j++) sum += data[j] * data[j];
      levels.push(Math.sqrt(sum / size));
    }
    const average = Math.sqrt(levels.reduce((s, v) => s + v * v, 0) / (levels.length || 1));
    const first = levels.findIndex(v => v > average * 0.05);          // 低於平均 26 dB 視為空白
    let last = levels.length - 1;
    while (last > 0 && levels[last] < average * 0.35) last--;          // 結尾低於平均約 9 dB 視為淡出
    const from = Math.max(0, first) / 10;
    const to = Math.min(buffer.duration, (last + 1) / 10 + CROSSFADE / 2);
    return to - from > CROSSFADE * 3 ? [from, to] : [0, buffer.duration];
  }

  private halt(): void {
    this.generation++;
    const p = this.playback;
    if (!p) return;
    this.playback = undefined;
    clearTimeout(p.timer);
    const end = p.context.currentTime + FADE_OUT;
    this.ramp(p, 0, FADE_OUT);
    p.sources.forEach(s => s.stop(end));
    setTimeout(() => p.output.disconnect(), FADE_OUT * 1000 + 100);
  }

  private targetVolume(): number {
    if (document.hidden) return 0;
    return Date.now() < this.duckUntil ? DUCK_VOLUME : VOLUME;
  }

  private applyVolume(seconds: number): void {
    if (this.playback) this.ramp(this.playback, this.targetVolume(), seconds);
  }

  private ramp(p: Playback, value: number, seconds: number): void {
    const now = p.context.currentTime;
    p.output.gain.cancelScheduledValues(now);
    p.output.gain.setValueAtTime(p.output.gain.value, now);
    p.output.gain.linearRampToValueAtTime(value, now + seconds);
  }

  private readEnabled(): boolean {
    try { return localStorage.getItem(OFF_KEY) !== '1'; } catch { return true; }
  }
}
