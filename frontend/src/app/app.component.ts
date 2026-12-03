import { Component, OnDestroy, OnInit } from '@angular/core';
import { SignalrService } from './core/services/signalr.service';
import { GameStateService } from './core/services/game-state.service';
import { SoundService } from './core/services/sound.service';

/** 本次瀏覽（分頁）是否已顯示過開場封面；重新整理不會再出現，關掉分頁後重開才會 */
const SPLASH_SEEN_KEY = 'wulinchess_splash_seen';
/** 封面圖載入完成後的停留時間（毫秒） */
const SPLASH_HOLD_MS = 2000;
/** 淡出時間（毫秒），需與 scss 的 transition 一致 */
const SPLASH_FADE_MS = 1500;
/** 圖片一直載不進來時的保底時間（毫秒），避免卡在封面 */
const SPLASH_FALLBACK_MS = 4000;

@Component({
  selector: 'app-root',
  standalone: false,
  template: `
    <router-outlet></router-outlet>
    <app-confirm-dialog></app-confirm-dialog>

    <!-- 首次進入首頁的開場封面：大張封面圖停留 2 秒後淡出，自動進入首頁 -->
    <div class="splash" *ngIf="showSplash" [class.leaving]="splashLeaving">
      <img class="splash-cover" src="assets/wuxia/cover.webp" alt="" (load)="startSplashTimer()" (error)="startSplashTimer()" />
      <h1 class="splash-title">棋盤論劍闖江湖</h1>
      <p class="splash-subtitle">武林群俠，棋局論英雄</p>
    </div>
  `,
  styles: [`
    .splash {
      position: fixed;
      inset: 0;
      z-index: 10000;
      display: flex;
      flex-direction: column;
      align-items: center;
      justify-content: center;
      gap: 0.6rem;
      padding: 1rem;
      background: #1a0a00;
      color: #f5deb3;
      opacity: 1;
      transition: opacity 1.5s ease;
    }
    .splash.leaving { opacity: 0; pointer-events: none; }
    .splash-cover {
      width: min(78vw, 46vh, 420px);
      height: auto;
      filter: drop-shadow(0 6px 18px rgba(0, 0, 0, 0.7));
    }
    .splash-title {
      margin: 0.4rem 0 0;
      font-size: clamp(1.8rem, 10vw, 3.2rem);
      white-space: nowrap;
      color: #d4a017;
      text-shadow: 0 0 12px rgba(212, 160, 23, 0.65);
    }
    .splash-subtitle {
      margin: 0;
      opacity: 0.65;
      letter-spacing: 0.3em;
      white-space: nowrap;
    }
  `],
})
export class AppComponent implements OnInit, OnDestroy {
  showSplash = this.shouldShowSplash();
  splashLeaving = false;

  private splashTimer?: ReturnType<typeof setTimeout>;
  private splashFallback?: ReturnType<typeof setTimeout>;
  private splashStarted = false;

  // GameStateService 須在開局前就訂閱 GameStart，否則對局頁載入時已錯過開局狀態
  // SoundService 也在此建立：在大廳的第一次點擊就能啟用音訊
  constructor(private signalr: SignalrService, _gameState: GameStateService, _sound: SoundService) {
    if (this.showSplash) {
      sessionStorage.setItem(SPLASH_SEEN_KEY, '1');
      this.splashFallback = setTimeout(() => this.startSplashTimer(), SPLASH_FALLBACK_MS);
    }
  }

  async ngOnInit(): Promise<void> {
    await this.signalr.startConnection();
  }

  ngOnDestroy(): void {
    clearTimeout(this.splashTimer);
    clearTimeout(this.splashFallback);
  }

  /** 封面圖載入完成才開始計時，確保使用者實際看到滿 2 秒 */
  startSplashTimer(): void {
    if (this.splashStarted) return;
    this.splashStarted = true;
    clearTimeout(this.splashFallback);
    this.splashTimer = setTimeout(() => {
      this.splashLeaving = true;
      this.splashTimer = setTimeout(() => (this.showSplash = false), SPLASH_FADE_MS);
    }, SPLASH_HOLD_MS);
  }

  /** 只在以「首頁」網址（/ 或 /lobby，不含查詢參數）進入、且本次瀏覽尚未顯示過時顯示。
   *  邀請連結、對局頁、後台、舊的 /lobby?venue= 都直接進入，不插播封面。 */
  private shouldShowSplash(): boolean {
    try {
      if (sessionStorage.getItem(SPLASH_SEEN_KEY)) return false;
    } catch {
      return false;
    }
    const { pathname, search } = window.location;
    return !search && (pathname === '/' || pathname === '/lobby' || pathname === '/lobby/');
  }
}
