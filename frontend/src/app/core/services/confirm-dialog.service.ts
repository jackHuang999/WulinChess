import { Injectable } from '@angular/core';
import { BehaviorSubject } from 'rxjs';

export interface ConfirmOptions {
  title?: string;
  message: string;
  okText?: string;
  cancelText?: string;
  /** 確定鍵用警示（紅色）樣式，例如投降、離開對局。 */
  danger?: boolean;
}

export interface ConfirmRequest extends Required<Omit<ConfirmOptions, 'title'>> {
  title: string;
  resolve: (ok: boolean) => void;
}

/**
 * 取代瀏覽器原生 confirm() 的模態詢問視窗：ask() 回傳 Promise<boolean>。
 * 視窗本體 <app-confirm-dialog> 放在 AppComponent，任何頁面都能使用。
 */
@Injectable({ providedIn: 'root' })
export class ConfirmDialogService {
  private readonly _request$ = new BehaviorSubject<ConfirmRequest | null>(null);
  readonly request$ = this._request$.asObservable();

  ask(options: ConfirmOptions): Promise<boolean> {
    // 已有詢問中的視窗時，先以「取消」結束舊的
    this._request$.value?.resolve(false);
    return new Promise<boolean>(resolve => {
      this._request$.next({
        title: options.title ?? '',
        message: options.message,
        okText: options.okText ?? '確定',
        cancelText: options.cancelText ?? '取消',
        danger: options.danger ?? false,
        resolve: ok => { this._request$.next(null); resolve(ok); },
      });
    });
  }
}
