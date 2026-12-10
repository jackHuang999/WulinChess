import { Injectable } from '@angular/core';

export type SoundName =
  'capture' | 'flip' | 'move' | 'ultimate' | 'victory' | 'defeat' | 'champion' | 'check' | 'tick' | 'skill' | 'countered';

/** 音效檔（assets/wuxia/sfx/，由 tools/sfx-art/generate.py 產生；絕技的兩個由 generate_skill.py 產生）。 */
const FILES: Record<SoundName, string> = {
  capture: '02-flip',   // 吃子與翻棋共用同一個聲音
  flip: '02-flip',
  move: '03-move',
  ultimate: '04-ultimate',
  victory: '05-victory',
  defeat: '06-defeat',
  champion: '07-champion-cheer',
  check: '08-check-warning',
  tick: '09-tick',          // 抽籤動畫（先攻後攻、爭霸賽抽對手）的切換聲
  skill: '10-skill',                  // 發動絕技
  countered: '11-skill-countered',    // 絕技被識破
};

const MUTED_KEY = 'wulinchess_muted';

/**
 * 遊戲音效（Web Audio）。瀏覽器在使用者操作頁面前不允許發聲，
 * 因此第一次點擊／按鍵時才啟用音訊；在那之前的音效直接略過，不會事後補播。
 */
@Injectable({ providedIn: 'root' })
export class SoundService {
  muted = this.readMuted();

  private context?: AudioContext;
  private resolveReady!: (context: AudioContext) => void;
  /** 音訊啟用（使用者第一次操作）後完成；背景音樂與音效共用同一個 AudioContext。 */
  readonly ready = new Promise<AudioContext>(resolve => this.resolveReady = resolve);
  private master?: GainNode;
  private buffers = new Map<SoundName, Promise<AudioBuffer | null>>();

  constructor() {
    const unlock = () => this.unlock();
    // capture：棋盤等元件即使 stopPropagation 也收得到
    for (const type of ['pointerdown', 'touchend', 'keydown'])
      document.addEventListener(type, unlock, { capture: true, passive: true });
    // 其他分頁（大廳、各場地分頁）切換靜音時一起生效
    window.addEventListener('storage', e => {
      if (e.key === MUTED_KEY) this.applyMuted(e.newValue === '1');
    });
  }

  toggleMuted(): void {
    this.applyMuted(!this.muted);
    try { localStorage.setItem(MUTED_KEY, this.muted ? '1' : '0'); } catch { /* 無法儲存時只影響本頁 */ }
  }

  /** delayMs：用來把接連的兩個音效錯開。 */
  async play(name: SoundName, delayMs = 0): Promise<void> {
    const context = this.context;
    if (this.muted || !context || context.state !== 'running') return;
    const startAt = context.currentTime + delayMs / 1000;
    const buffer = await this.load(name);
    if (!buffer || this.muted) return;
    const source = context.createBufferSource();
    source.buffer = buffer;
    source.connect(this.master!);
    source.start(Math.max(startAt, context.currentTime));
  }

  private unlock(): void {
    if (!this.context) {
      if (typeof AudioContext === 'undefined') return;
      this.context = new AudioContext();
      this.master = this.context.createGain();
      this.master.gain.value = this.muted ? 0 : 1;
      this.master.connect(this.context.destination);
      (Object.keys(FILES) as SoundName[]).forEach(name => this.load(name));   // 預先載入，播放時不延遲
    }
    const context = this.context;
    if (context.state === 'running') this.resolveReady(context);
    else context.resume().then(() => this.resolveReady(context)).catch(() => { /* 下次操作再試 */ });
  }

  private load(name: SoundName): Promise<AudioBuffer | null> {
    let buffer = this.buffers.get(name);
    if (!buffer) {
      buffer = fetch(`assets/wuxia/sfx/${FILES[name]}.mp3`)
        .then(r => { if (!r.ok) throw new Error(r.statusText); return r.arrayBuffer(); })
        .then(data => this.context!.decodeAudioData(data))
        .catch(() => { this.buffers.delete(name); return null; });   // 載入失敗：靜靜略過，下次重試
      this.buffers.set(name, buffer);
    }
    return buffer;
  }

  private applyMuted(muted: boolean): void {
    this.muted = muted;
    if (this.master) this.master.gain.value = muted ? 0 : 1;   // 正在播放中的音效也立即靜音
  }

  private readMuted(): boolean {
    try { return localStorage.getItem(MUTED_KEY) === '1'; } catch { return false; }
  }
}
