/**
 * 把文字複製到剪貼簿，回傳是否成功。
 * 用區域網路網址（http://10.x、192.168.x）開啟時不是安全連線，瀏覽器不提供 navigator.clipboard，
 * 改用選取隱藏文字框後 execCommand 的舊方法。
 */
export async function copyText(text: string): Promise<boolean> {
  if (navigator.clipboard) {
    try {
      await navigator.clipboard.writeText(text);
      return true;
    } catch { /* 沒有權限時改用下面的方法 */ }
  }

  const area = document.createElement('textarea');
  area.value = text;
  area.readOnly = true;   // 手機上不要跳出鍵盤
  area.style.position = 'fixed';
  area.style.opacity = '0';
  document.body.appendChild(area);
  area.select();
  area.setSelectionRange(0, text.length);   // iOS 需要
  try {
    return document.execCommand('copy');
  } catch {
    return false;
  } finally {
    area.remove();
  }
}
