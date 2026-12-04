using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Net.Wifi;
using Android.OS;

namespace WulinChess.Android;

/// <summary>
/// 前景服務：讓伺服器在切到背景或熄屏後繼續運作（常駐通知、CPU WakeLock、Wi-Fi lock），
/// 並處理閒置自動關閉與「在最近使用清單滑掉 App」。
/// </summary>
[Service(Name = "com.wulinchess.app.HostService", Exported = false,
    ForegroundServiceType = ForegroundService.TypeConnectedDevice)]
public class HostService : Service
{
    private const string ChannelId = "host";
    private const int NotificationId = 1;

    /// <summary>沒有其他裝置連線、App 又在背景超過這段時間就自動關閉。</summary>
#if WEBVIEW_DEBUG
    private static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(1);    // 測試版縮短，方便驗證
#else
    private static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(15);
#endif
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(30);

    private PowerManager.WakeLock? _wakeLock;
    private WifiManager.WifiLock? _wifiLock;
    private CancellationTokenSource? _watch;

    public static void Start(Context context)
    {
        var intent = new Intent(context, typeof(HostService));
        if (OperatingSystem.IsAndroidVersionAtLeast(26)) context.StartForegroundService(intent);
        else context.StartService(intent);
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        var notification = BuildNotification("伺服器執行中");
        if (OperatingSystem.IsAndroidVersionAtLeast(29))
            StartForeground(NotificationId, notification, ForegroundService.TypeConnectedDevice);
        else
            StartForeground(NotificationId, notification);

        // 可能被重複呼叫：鎖與監看只建立一次，伺服器本身也只會啟動一次
        if (_watch == null)
        {
            AcquireLocks();
            _watch = new CancellationTokenSource();
            _ = RunAsync(_watch.Token);
        }
        return StartCommandResult.Sticky;
    }

    private async Task RunAsync(CancellationToken stop)
    {
        try
        {
            var port = await GameServer.StartAsync(this);
            Notify($"伺服器執行中（連接埠 {port}）");

            DateTime? idleSince = null;
            var shown = 0;
            using var timer = new PeriodicTimer(CheckInterval);
            while (await timer.WaitForNextTickAsync(stop))
            {
                var remote = RemoteConnections.Count;
                if (remote != shown)
                {
                    shown = remote;
                    Notify(remote > 0 ? $"{remote} 位同道在線" : $"伺服器執行中（連接埠 {port}）");
                }

                if (remote > 0 || MainActivity.IsVisible) idleSince = null;
                else if (DateTime.UtcNow - (idleSince ??= DateTime.UtcNow) >= IdleLimit)
                {
                    global::Android.Util.Log.Info(MainActivity.LogTag, "閒置過久，自動關閉");
                    AppShutdown.Run(this);
                    return;
                }
            }
        }
        catch (System.OperationCanceledException) { }
        catch (Exception ex)
        {
            global::Android.Util.Log.Error(MainActivity.LogTag, ex.ToString());
            Notify("伺服器發生錯誤");
        }
    }

    /// <summary>使用者在最近使用清單滑掉 App：沒有人連著就一併關閉，有人在線則留下伺服器。</summary>
    public override void OnTaskRemoved(Intent? rootIntent)
    {
        base.OnTaskRemoved(rootIntent);
        if (RemoteConnections.Count == 0) AppShutdown.Run(this);
    }

    public override void OnDestroy()
    {
        _watch?.Cancel();
        _watch = null;
        ReleaseLocks();
        base.OnDestroy();
    }

    private void AcquireLocks()
    {
        var power = (PowerManager)GetSystemService(PowerService)!;
        _wakeLock = power.NewWakeLock(WakeLockFlags.Partial, "WulinChess:host");
        _wakeLock!.SetReferenceCounted(false);
        _wakeLock.Acquire();

        var wifi = (WifiManager)ApplicationContext!.GetSystemService(WifiService)!;
#pragma warning disable CA1422 // 較新的系統會自行換成低延遲模式
        _wifiLock = wifi.CreateWifiLock(global::Android.Net.WifiMode.FullHighPerf, "WulinChess:host");
#pragma warning restore CA1422
        _wifiLock!.SetReferenceCounted(false);
        _wifiLock.Acquire();
    }

    private void ReleaseLocks()
    {
        if (_wakeLock?.IsHeld == true) _wakeLock.Release();
        if (_wifiLock?.IsHeld == true) _wifiLock.Release();
        _wakeLock = null;
        _wifiLock = null;
    }

    private void Notify(string text) =>
        ((NotificationManager)GetSystemService(NotificationService)!).Notify(NotificationId, BuildNotification(text));

    private Notification BuildNotification(string text)
    {
        Notification.Builder builder;
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            var channel = new NotificationChannel(ChannelId, "江湖伺服器", NotificationImportance.Low);
            ((NotificationManager)GetSystemService(NotificationService)!).CreateNotificationChannel(channel);
            builder = new Notification.Builder(this, ChannelId);
        }
        else
        {
#pragma warning disable CA1422
            builder = new Notification.Builder(this);
#pragma warning restore CA1422
        }

        var open = PendingIntent.GetActivity(this, 0, new Intent(this, typeof(MainActivity)),
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        var close = PendingIntent.GetActivity(this, 1,
            new Intent(this, typeof(MainActivity)).SetAction(MainActivity.ActionClose),
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);

        builder.SetContentTitle("江湖開張中")
            .SetContentText(text)
            .SetSmallIcon(Resource.Drawable.ic_notification)
            .SetOngoing(true)
            .SetOnlyAlertOnce(true)
            .SetContentIntent(open)
            .AddAction(new Notification.Action.Builder(
                global::Android.Graphics.Drawables.Icon.CreateWithResource(this, Resource.Drawable.ic_notification),
                "關閉伺服器", close).Build());
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
            builder.SetForegroundServiceBehavior((int)NotificationForegroundService.Immediate);
        return builder.Build();
    }
}
