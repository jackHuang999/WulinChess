using Android.App;
using Android.Content;
using Android.OS;
using Android.Provider;

namespace WulinChess.Android;

/// <summary>首次啟動時說明原因，請使用者允許本 App 不受電池最佳化限制；拒絕仍可使用。</summary>
internal static class BatteryPrompt
{
    private const string AskedKey = "battery_asked";

    public static void ShowOnce(Activity activity)
    {
        var prefs = activity.GetSharedPreferences("app", FileCreationMode.Private)!;
        if (prefs.GetBoolean(AskedKey, false)) return;

        var power = (PowerManager)activity.GetSystemService(Context.PowerService)!;
        if (power.IsIgnoringBatteryOptimizations(activity.PackageName)) return;

        prefs.Edit()!.PutBoolean(AskedKey, true)!.Apply();
        new AlertDialog.Builder(activity)
            .SetTitle("讓江湖在熄屏後照常開張")!
            .SetMessage("手機的省電機制可能在熄屏後中斷連線，其他同道會掉線。建議允許本 App 不受電池最佳化限制。\n\n"
                        + "部分廠牌（三星、小米、OPPO、vivo 等）另有自己的背景限制，若仍會斷線，"
                        + "請到系統設定的電池或應用程式頁面，把本 App 設為不限制。")!
            .SetPositiveButton("前往允許", (_, _) =>
            {
                try
                {
                    activity.StartActivity(new Intent(Settings.ActionRequestIgnoreBatteryOptimizations,
                        global::Android.Net.Uri.Parse("package:" + activity.PackageName)));
                }
                catch (ActivityNotFoundException) { }
            })!
            .SetNegativeButton("暫時不要", (_, _) => { })!
            .Show();
    }
}
