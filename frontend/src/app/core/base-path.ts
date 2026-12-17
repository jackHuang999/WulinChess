/**
 * 部署子路徑（例如放在 IIS 反向代理的 /chess/ 底下）。
 * index.html 開頭的小段指令會依網址判斷並寫入 <base href>，這裡只是讀出來，不寫死任何名稱。
 * 直接在根目錄執行時為 '/'。
 */
export function basePath(): string {
  const href = document.querySelector('base')?.getAttribute('href') ?? '/';
  return href.endsWith('/') ? href : href + '/';
}

/** 不含結尾斜線的前綴：'' 或 '/chess'。可直接接在 origin 後面。 */
export function basePrefix(): string {
  return basePath().replace(/\/$/, '');
}

/** 目前網址在應用程式內的路徑（去掉部署前綴），例如 '/game/abc'。 */
export function appPathname(): string {
  const prefix = basePrefix();
  const p = location.pathname;
  return prefix && p.startsWith(prefix) ? p.slice(prefix.length) || '/' : p;
}

/** 把應用程式內的路徑（'/lobby/venue/x?y=1'）轉成可給 window.open／location.href 的完整路徑。 */
export function withBase(appUrl: string): string {
  return basePrefix() + (appUrl.startsWith('/') ? appUrl : '/' + appUrl);
}
