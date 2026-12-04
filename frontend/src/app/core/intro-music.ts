/** 開場封面的音樂（檔名含中文與空白，抓取時需編碼）。 */
const URL_PATH = 'assets/wuxia/music/00 開場音樂.m4a';
const VOLUME = 0.5;
const FADE_IN = 1;
const FADE_OUT = 1;
/** 中途跳過時的淡出秒數。 */
const SKIP_FADE = 0.5;

/**
 * 開場音樂：開頭 1 秒淡入、結尾 1 秒淡出，只播一次。
 * 使用自己的 AudioContext，因為要在使用者還沒操作前就先試著播放。
 */
export class IntroMusic {
  private gain?: GainNode;
  private closed = false;

  private constructor(private context: AudioContext, private buffer: AudioBuffer) {}

  /** 下載並解碼；失敗回傳 null（封面照常顯示，只是沒有音樂）。 */
  static async load(): Promise<IntroMusic | null> {
    if (typeof AudioContext === 'undefined') return null;
    const context = new AudioContext();
    try {
      const response = await fetch(encodeURI(URL_PATH));
      if (!response.ok) throw new Error(response.statusText);
      return new IntroMusic(context, await context.decodeAudioData(await response.arrayBuffer()));
    } catch {
      context.close();
      return null;
    }
  }

  get durationMs(): number { return this.buffer.duration * 1000; }

  /** 啟用音訊；瀏覽器要求使用者先操作時回傳 false。 */
  async unlock(): Promise<boolean> {
    // 被自動播放政策擋下時 resume() 可能一直不完成，因此限時等待
    await Promise.race([
      this.context.resume().catch(() => { /* 視為未啟用 */ }),
      new Promise(resolve => setTimeout(resolve, 300)),
    ]);
    return this.context.state === 'running';
  }

  play(): void {
    if (this.closed || this.gain) return;
    const { context, buffer } = this;
    const start = context.currentTime + 0.02;
    const end = start + buffer.duration;
    const gain = this.gain = context.createGain();
    gain.gain.setValueAtTime(0, start);
    gain.gain.linearRampToValueAtTime(VOLUME, start + FADE_IN);
    gain.gain.setValueAtTime(VOLUME, end - FADE_OUT);
    gain.gain.linearRampToValueAtTime(0, end);
    const source = context.createBufferSource();
    source.buffer = buffer;
    source.connect(gain).connect(context.destination);
    source.onended = () => this.close();
    source.start(start);
  }

  /** 淡出後停止並釋放音訊資源。 */
  stop(): void {
    if (this.closed) return;
    if (!this.gain) { this.close(); return; }
    const now = this.context.currentTime;
    this.gain.gain.cancelScheduledValues(now);
    this.gain.gain.setValueAtTime(this.gain.gain.value, now);
    this.gain.gain.linearRampToValueAtTime(0, now + SKIP_FADE);
    setTimeout(() => this.close(), SKIP_FADE * 1000 + 50);
  }

  private close(): void {
    if (this.closed) return;
    this.closed = true;
    this.context.close().catch(() => { /* 已關閉 */ });
  }
}
