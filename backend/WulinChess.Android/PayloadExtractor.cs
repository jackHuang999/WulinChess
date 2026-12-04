using System.IO.Compression;
using Android.Content;

namespace WulinChess.Android;

/// <summary>把 APK 內的 payload.zip（wwwroot 與 Content）解到內部儲存；版本改變時整個重新解開。</summary>
internal static class PayloadExtractor
{
    /// <returns>解開後的資料夾，內含 wwwroot 與 Content。</returns>
    public static string Extract(Context context)
    {
        var files = context.FilesDir!.AbsolutePath;
        var target = Path.Combine(files, "payload");
        var stamp = Path.Combine(files, "payload.version");

        string version;
        using (var reader = new StreamReader(context.Assets!.Open("payload.version")))
            version = reader.ReadToEnd().Trim();

        if (File.Exists(stamp) && File.ReadAllText(stamp) == version && Directory.Exists(target))
            return target;

        // 先作廢版本紀錄，解到一半被中斷時下次會重來
        File.Delete(stamp);
        if (Directory.Exists(target)) Directory.Delete(target, recursive: true);

        // Asset 串流不能隨機存取，先複製成暫存檔
        var temp = Path.Combine(context.CacheDir!.AbsolutePath, "payload.zip");
        using (var source = context.Assets.Open("payload.zip"))
        using (var destination = File.Create(temp))
            source.CopyTo(destination);

        ZipFile.ExtractToDirectory(temp, target);
        File.Delete(temp);
        File.WriteAllText(stamp, version);
        return target;
    }
}
