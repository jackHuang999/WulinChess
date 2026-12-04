using Java.Net;
using WulinChess.Api.Services.Interfaces;

namespace WulinChess.Android;

/// <summary>
/// 手機的區域網路 IPv4 位址。只列其他裝置可能連得到的介面（熱點、Wi-Fi、有線、USB／藍牙網路共用），
/// 行動網路（rmnet、ccmni 等）與 VPN 的位址別人連不到，不列入。
/// </summary>
internal sealed class AndroidLanAddress : ILanAddressProvider
{
    public IReadOnlyList<string> GetIPv4()
    {
        var found = new List<(int Rank, string Name, string Address)>();
        try
        {
            var interfaces = NetworkInterface.NetworkInterfaces;
            while (interfaces?.HasMoreElements == true)
            {
                if (interfaces.NextElement() is not NetworkInterface nic) continue;
                try
                {
                    var name = nic.Name ?? "";
                    if (Rank(name) is not { } rank || !nic.IsUp || nic.IsLoopback) continue;

                    var addresses = nic.InetAddresses;
                    while (addresses?.HasMoreElements == true)
                    {
                        if (addresses.NextElement() is Inet4Address v4 && !v4.IsLoopbackAddress && !v4.IsLinkLocalAddress
                            && v4.HostAddress is { Length: > 0 } text)
                            found.Add((rank, name, text));
                    }
                }
                catch (SocketException ex) { Warn(ex.ToString()); }
            }
        }
        catch (SocketException ex) { Warn(ex.ToString()); }

        return found.OrderBy(f => f.Rank).ThenBy(f => f.Name, StringComparer.Ordinal)
            .Select(f => f.Address).Distinct().ToList();
    }

    /// <summary>
    /// 排序：熱點最前（開著熱點時，同道是連熱點進來的），其次 Wi-Fi、有線、USB／藍牙共用。
    /// 熱點介面名稱因廠牌而異：swlan0（三星）、ap0、softap0，或第二個以後的 wlan。
    /// </summary>
    private static int? Rank(string name)
    {
        if (name.StartsWith("swlan") || name.StartsWith("softap") || name.StartsWith("ap")) return 0;
        if (name.StartsWith("wlan")) return name == "wlan0" ? 2 : 1;
        if (name.StartsWith("eth")) return 3;
        if (name.StartsWith("rndis") || name.StartsWith("usb") || name.StartsWith("ncm") || name.StartsWith("bt-pan")) return 4;
        return null;
    }

    private static void Warn(string message) =>
        global::Android.Util.Log.Warn(MainActivity.LogTag, "讀取網路介面失敗：" + message);
}
