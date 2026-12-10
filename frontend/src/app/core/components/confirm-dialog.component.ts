import { Component, ElementRef, HostListener, ViewChild } from '@angular/core';
import { ConfirmDialogService, ConfirmRequest } from '../services/confirm-dialog.service';

/** 模態詢問視窗（取代 confirm()）：Esc 或點背景＝取消；預設聚焦在「取消」較安全的一方。 */
@Component({
  selector: 'app-confirm-dialog',
  standalone: false,
  template: `
    <div class="backdrop" *ngIf="req as r" (click)="r.resolve(false)">
      <div class="dialog" role="alertdialog" aria-modal="true"
           [attr.aria-label]="r.title || r.message" (click)="$event.stopPropagation()">
        <h2 *ngIf="r.title">{{ r.title }}</h2>
        <p>{{ r.message }}</p>
        <div class="actions">
          <button #cancelBtn type="button" class="btn cancel" (click)="r.resolve(false)">{{ r.cancelText }}</button>
          <button type="button" class="btn ok" [class.danger]="r.danger" (click)="r.resolve(true)">{{ r.okText }}</button>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .backdrop {
      position: fixed; inset: 0; z-index: 1000;
      display: flex; align-items: center; justify-content: center;
      padding: 1rem;
      background: rgba(10, 4, 0, 0.72);
      backdrop-filter: blur(2px);
      animation: fade .15s ease-out;
    }
    .dialog {
      width: min(360px, 100%);
      padding: 1.4rem 1.3rem 1.2rem;
      border-radius: 14px;
      background: #2d1a00;
      border: 2px solid #d4a017;
      box-shadow: 0 0 24px rgba(212, 160, 23, 0.35), 0 16px 40px rgba(0, 0, 0, 0.8);
      color: #f5deb3;
      text-align: center;
      animation: pop .18s cubic-bezier(0.175, 0.885, 0.32, 1.275);
    }
    h2 { margin: 0 0 .6rem; font-size: 1.35rem; color: #ffe08a; letter-spacing: .1em; }
    p { margin: 0 0 1.2rem; font-size: 1.02rem; line-height: 1.6; white-space: pre-line; }
    .actions { display: flex; gap: .7rem; }
    .btn {
      flex: 1; padding: .7rem .5rem; border-radius: 8px; border: none;
      font: inherit; font-size: 1rem; font-weight: bold; cursor: pointer;
      transition: filter .15s;
    }
    .btn:hover { filter: brightness(1.15); }
    .btn:focus-visible { outline: 2px solid #ffe08a; outline-offset: 2px; }
    .cancel { background: #5a3e14; color: #f5deb3; }
    .ok { background: #d4a017; color: #1a0a00; }
    .ok.danger { background: #b83a2a; color: #fff; }
    @keyframes fade { from { opacity: 0; } }
    @keyframes pop { from { opacity: 0; transform: scale(.9); } }
  `],
})
export class ConfirmDialogComponent {
  req: ConfirmRequest | null = null;
  @ViewChild('cancelBtn') set cancelBtn(el: ElementRef<HTMLButtonElement> | undefined) {
    el?.nativeElement.focus();
  }

  constructor(dialog: ConfirmDialogService) {
    dialog.request$.subscribe(r => this.req = r);
  }

  @HostListener('document:keydown.escape')
  onEscape(): void { this.req?.resolve(false); }
}
