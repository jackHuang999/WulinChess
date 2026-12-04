using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Webkit;
using Android.Widget;

namespace WulinChess.Android;

/// <summary>全螢幕 WebView：啟動伺服器，就緒後載入遊戲。</summary>
[Activity(
    Name = "com.wulinchess.app.MainActivity",
    Label = "棋盤論劍闖江湖",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTask,
    Theme = "@android:style/Theme.DeviceDefault.NoActionBar",
    // 旋轉、折疊、鍵盤等變化時不重建 Activity，網頁狀態才不會消失
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout
        | ConfigChanges.SmallestScreenSize | ConfigChanges.KeyboardHidden | ConfigChanges.Keyboard
        | ConfigChanges.Density | ConfigChanges.UiMode)]
public class MainActivity : Activity
{
    public const string LogTag = "WulinChess";

    /// <summary>附加在 User-Agent 後面，前端據此判斷是否在 App 內（見 core/venue-tab.ts）。</summary>
    private const string UserAgentMark = "WulinChessApp";

    private static readonly Color Background = Color.ParseColor("#14100c");

    /// <summary>通知列「關閉伺服器」帶的動作。</summary>
    public const string ActionClose = "com.wulinchess.app.CLOSE";

    private const int NotificationRequest = 1;

    private static MainActivity? _current;

    /// <summary>畫面是否看得到（熄屏、切到其他 App 時為 false）。</summary>
    public static bool IsVisible { get; private set; }

    private WebView? _web;
    private AlertDialog? _closeDialog;

    protected override async void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        _current = this;

        // 從通知列按「關閉」而畫面已不在時：沒有人連著就不必再載入畫面
        var closeRequested = Intent?.Action == ActionClose
            && (Intent.Flags & ActivityFlags.LaunchedFromHistory) == 0;
        if (closeRequested && RemoteConnections.Count == 0)
        {
            AppShutdown.Run(this);
            return;
        }

        var root = new FrameLayout(this);
        root.SetBackgroundColor(Background);
        root.SetOnApplyWindowInsetsListener(new SafeAreaListener());

        var status = new TextView(this) { Text = "江湖開張中…", Gravity = GravityFlags.Center, TextSize = 20 };
        status.SetTextColor(Color.ParseColor("#e8d8b0"));
        root.AddView(status);
        SetContentView(root);

        try
        {
            HostService.Start(this);
            var port = await GameServer.StartAsync(this);
            if (IsDestroyed) return;
            _web = CreateWebView();
            root.AddView(_web);
            root.RemoveView(status);
            _web.LoadUrl($"http://127.0.0.1:{port}/");
            if (port != GameServer.PreferredPort)
                Toast.MakeText(this, $"連接埠 {GameServer.PreferredPort} 被占用，改用 {port}", ToastLength.Long)!.Show();
            if (closeRequested) ConfirmClose(offerBackground: false);
            else AskPermissions();
        }
        catch (Exception ex)
        {
            global::Android.Util.Log.Error(LogTag, ex.ToString());
            status.TextSize = 14;
            status.Text = $"伺服器啟動失敗\n\n{ex.Message}";
        }
    }

    private WebView CreateWebView()
    {
#if WEBVIEW_DEBUG
        WebView.SetWebContentsDebuggingEnabled(true);
#endif
        var web = new WebView(this);
        web.SetBackgroundColor(Background);
        var settings = web.Settings;
        settings.JavaScriptEnabled = true;
        settings.DomStorageEnabled = true;
        // WebView 預設會把系統字型大小套到網頁文字上（瀏覽器不會），版面是照原始字級設計的，會被擠壓
        settings.TextZoom = 100;
        settings.MediaPlaybackRequiresUserGesture = false;   // 開場音樂可直接播
        settings.UserAgentString = $"{settings.UserAgentString} {UserAgentMark}";
        web.SetWebViewClient(new LocalOnlyClient(this));
        web.SetWebChromeClient(new LogChromeClient());
        return web;
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        if (intent?.Action == ActionClose) RequestCloseFromNotification();
    }

    /// <summary>通知列的「關閉伺服器」：沒有人連著就直接關，否則先確認。</summary>
    private void RequestCloseFromNotification()
    {
        if (RemoteConnections.Count == 0) AppShutdown.Run(this);
        else ConfirmClose(offerBackground: false);
    }

    private void ConfirmClose(bool offerBackground)
    {
        if (_closeDialog?.IsShowing == true) return;
        var remote = RemoteConnections.Count;
        var builder = new AlertDialog.Builder(this)
            .SetTitle("要結束江湖嗎？")!
            .SetMessage(remote > 0
                ? $"還有 {remote} 位同道在線。關閉後他們會斷線，進行中的對局全部消失。"
                : "伺服器會關閉，進行中的對局全部消失。")!
            .SetPositiveButton("關閉", (_, _) => AppShutdown.Run(this))!
            .SetNegativeButton("取消", (_, _) => { })!;
        if (offerBackground) builder.SetNeutralButton("退到背景", (_, _) => MoveTaskToBack(true));
        _closeDialog = builder.Show();
    }

#pragma warning disable CA1422 // 資訊清單已關閉預測式返回，仍會呼叫
    public override void OnBackPressed()
    {
        // 大廳是最上層：詢問是否結束。其他頁面回上一頁（對局頁由網頁自己的離開確認把關）
        var path = _web?.Url is { } url ? global::Android.Net.Uri.Parse(url)?.Path : null;
        if (path is null or "/" or "/lobby") ConfirmClose(offerBackground: true);
        else if (_web!.CanGoBack()) _web.GoBack();
        // 沒有上一頁：對局中不直接換頁（會繞過離開確認），退到背景即可
        else if (path.StartsWith("/game/")) MoveTaskToBack(true);
        else _web.LoadUrl(new Uri(new Uri(_web.Url!), "/lobby").ToString());
    }
#pragma warning restore CA1422

    protected override void OnStart()
    {
        base.OnStart();
        IsVisible = true;
    }

    protected override void OnStop()
    {
        IsVisible = false;
        base.OnStop();
    }

    protected override void OnPause()
    {
        base.OnPause();
        _web?.OnPause();
    }

    protected override void OnResume()
    {
        base.OnResume();
        _web?.OnResume();
    }

    protected override void OnDestroy()
    {
        if (_current == this) _current = null;
        _web?.Destroy();
        _web = null;
        base.OnDestroy();
    }

    public static void CloseCurrent()
    {
        var activity = _current;
        activity?.RunOnUiThread(activity.FinishAndRemoveTask);
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == NotificationRequest) BatteryPrompt.ShowOnce(this);
    }

    /// <summary>首次啟動的授權：先通知（常駐通知上才看得到關閉按鈕），再電池最佳化。</summary>
    private void AskPermissions()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33)
            && CheckSelfPermission(global::Android.Manifest.Permission.PostNotifications) != Permission.Granted)
            RequestPermissions(new[] { global::Android.Manifest.Permission.PostNotifications }, NotificationRequest);
        else
            BatteryPrompt.ShowOnce(this);
    }

    /// <summary>只有對局中保持螢幕常亮。</summary>
    private void KeepScreenOnFor(string? url)
    {
        if (url != null && global::Android.Net.Uri.Parse(url)?.Path?.StartsWith("/game/") == true)
            Window!.AddFlags(WindowManagerFlags.KeepScreenOn);
        else
            Window!.ClearFlags(WindowManagerFlags.KeepScreenOn);
    }

    /// <summary>避開狀態列、瀏海、手勢列與螢幕鍵盤。</summary>
    private sealed class SafeAreaListener : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                var area = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout() | WindowInsets.Type.Ime());
                v.SetPadding(area.Left, area.Top, area.Right, area.Bottom);
            }
            else
            {
#pragma warning disable CA1422
                v.SetPadding(insets.SystemWindowInsetLeft, insets.SystemWindowInsetTop,
                    insets.SystemWindowInsetRight, insets.SystemWindowInsetBottom);
#pragma warning restore CA1422
            }
            return insets;
        }
    }

    /// <summary>只在 App 內開本機頁面，其他網址交給系統瀏覽器。</summary>
    private sealed class LocalOnlyClient(MainActivity activity) : WebViewClient
    {
        public override void DoUpdateVisitedHistory(WebView? view, string? url, bool isReload)
        {
            base.DoUpdateVisitedHistory(view, url, isReload);
            activity.KeepScreenOnFor(url);
        }

        public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request)
        {
            var url = request?.Url;
            if (url == null || url.Host == "127.0.0.1") return false;
            try { view!.Context!.StartActivity(new Intent(Intent.ActionView, url)); }
            catch (ActivityNotFoundException) { }
            return true;
        }
    }

    private sealed class LogChromeClient : WebChromeClient
    {
        public override bool OnConsoleMessage(ConsoleMessage? message)
        {
            var level = message?.InvokeMessageLevel();
            if (level == ConsoleMessage.MessageLevel.Error || level == ConsoleMessage.MessageLevel.Warning)
                global::Android.Util.Log.Warn(LogTag, "web: " + message!.Message());
            return true;
        }
    }
}
