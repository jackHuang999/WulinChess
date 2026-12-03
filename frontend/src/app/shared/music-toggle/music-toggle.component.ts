import { Component } from '@angular/core';
import { MusicService } from '../../core/services/music.service';

/** 背景音樂開關按鈕（與音效開關分開）；設定存在 localStorage，所有分頁共用。 */
@Component({
  selector: 'app-music-toggle',
  standalone: false,
  template: `
    <button type="button" (click)="music.toggle()" [class.off]="!music.enabled"
            [attr.aria-pressed]="!music.enabled"
            [title]="music.enabled ? '關閉背景音樂' : '開啟背景音樂'"
            [attr.aria-label]="music.enabled ? '關閉背景音樂' : '開啟背景音樂'">
      <svg viewBox="0 0 24 24" width="18" height="18" aria-hidden="true">
        <path fill="currentColor" d="M9 4v11.1A3.5 3.5 0 1 0 11 18V8h7v5.1a3.5 3.5 0 1 0 2 2.9V4z"/>
        <path *ngIf="!music.enabled" fill="none" stroke="#ff8a70" stroke-width="2.4" stroke-linecap="round" d="M3 3l18 18"/>
      </svg>
    </button>
  `,
  styles: [`
    :host { display: inline-flex; vertical-align: middle; }
    button {
      display: flex;
      align-items: center;
      justify-content: center;
      width: 32px;
      height: 32px;
      padding: 0;
      border-radius: 6px;
      border: 1px solid #8b5e1a;
      background: rgba(0, 0, 0, 0.35);
      color: #f5deb3;
      cursor: pointer;
    }
    button:hover { background: rgba(139, 94, 26, 0.5); }
    button.off { opacity: 0.6; }
  `],
})
export class MusicToggleComponent {
  constructor(public music: MusicService) {}
}
