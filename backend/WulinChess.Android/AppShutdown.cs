using Android.Content;

namespace WulinChess.Android;

/// <summary>結束整個 App：關畫面、停伺服器、停前景服務（釋放鎖與通知），最後結束程序。</summary>
internal static class AppShutdown
{
    private static int _running;

    public static void Run(Context context)
    {
        if (Interlocked.Exchange(ref _running, 1) == 1) return;
        var app = context.ApplicationContext!;

        // 先關畫面，網頁才不會在伺服器停止後一直嘗試重連
        MainActivity.CloseCurrent();

        _ = Task.Run(async () =>
        {
            try { await GameServer.StopAsync(); }
            catch (Exception ex) { global::Android.Util.Log.Warn(MainActivity.LogTag, ex.ToString()); }

            app.StopService(new Intent(app, typeof(HostService)));
            await Task.Delay(800);   // 等服務的 OnDestroy 跑完
            // 結束程序，下次開啟是全新的伺服器
            global::Android.OS.Process.KillProcess(global::Android.OS.Process.MyPid());
        });
    }
}
