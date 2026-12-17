import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, of } from 'rxjs';
import { basePrefix } from '../base-path';
import { isApp } from '../venue-tab';

const LOCAL_HOSTS = ['localhost', '127.0.0.1', '[::1]'];
const CHOICE_KEY = 'wulinchess_share_origin';

/**
 * 給其他裝置（手機掃 QR Code）使用的網址根。
 * 從本機以 localhost 開啟時，改用伺服器回報的區域網路網址（可能有多個，實體網卡優先），
 * 否則手機掃到的 localhost 會指向手機自己。
 * 網路可能中途改變（切換 Wi-Fi、開關熱點），每次訂閱都重新查詢。
 * 手機 App 沒有任何區域網路時回傳空清單（沒有別人連得到的網址）。
 */
@Injectable({ providedIn: 'root' })
export class ShareUrlService {
  private http = inject(HttpClient);

  readonly candidates$: Observable<string[]> = LOCAL_HOSTS.includes(location.hostname)
    ? this.http.get<{ lanUrls: string[] }>('api/server-info').pipe(
        map(info => info.lanUrls.length > 0 ? info.lanUrls.map(u => u + basePrefix()) : this.fallback()),
        catchError(() => of(this.fallback())),
      )
    : of([location.origin + basePrefix()]);

  private fallback(): string[] {
    return isApp() ? [] : [location.origin + basePrefix()];
  }

  /** 使用者上次選的網址（仍在候選中才採用），否則取第一個。 */
  pick(candidates: string[]): string {
    const saved = localStorage.getItem(CHOICE_KEY);
    return saved && candidates.includes(saved) ? saved : candidates[0];
  }

  remember(origin: string): void {
    localStorage.setItem(CHOICE_KEY, origin);
  }
}
