import { Router } from '@angular/router';
import { withBase } from './base-path';

/** 是否在手機 App 內（Android 外殼在 User-Agent 加上的記號）。App 只有一個畫面，不另開分頁。 */
export function isApp(): boolean {
  return navigator.userAgent.includes('WulinChessApp');
}

/** 從場地總覽另開的分頁名稱前綴（window.name 在分頁內換頁後仍保留）。 */
export const VENUE_TAB_PREFIX = 'wulinchess_venue_';

/** 目前分頁是否為從場地總覽另開的場地分頁。 */
export function isVenueTab(): boolean {
  return window.name.startsWith(VENUE_TAB_PREFIX);
}

/** 從大廳另開的爭霸賽分頁名稱。 */
export const TOURNAMENT_TAB = 'wulinchess_tournament';

/** 目前分頁是否為從大廳另開的爭霸賽分頁。 */
export function isTournamentTab(): boolean {
  return window.name === TOURNAMENT_TAB;
}

/**
 * 在指定名稱的分頁開啟網址。同名分頁已開著（可能正在等候或對局中）時只切過去，不重新載入；
 * 被瀏覽器擋下彈出視窗、或目前分頁就是該分頁時，改在本頁開啟。
 */
export function openInNamedTab(router: Router, name: string, url: string): void {
  if (isApp()) { router.navigateByUrl(url); return; }
  // 先以空白網址取得（或建立）分頁
  const win = window.open('', name);
  if (!win || win === window) { router.navigateByUrl(url); return; }
  let fresh = true;
  try { fresh = win.location.href === 'about:blank'; } catch { /* 非同源，視為新視窗 */ }
  if (fresh) win.location.href = withBase(url);
  win.focus();
}

/** 關閉目前分頁；瀏覽器不允許關閉時（例如由邀請連結直接開啟）改回場地總覽。 */
export function closeTabOrGoLobby(router: Router): void {
  if (isApp()) { router.navigate(['/lobby']); return; }
  window.close();
  setTimeout(() => router.navigate(['/lobby']), 100);
}
