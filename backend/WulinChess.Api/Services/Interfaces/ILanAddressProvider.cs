namespace WulinChess.Api.Services.Interfaces;

/// <summary>本機的區域網路 IPv4 位址，供產生「其他裝置可連入」的網址（例如大廳 QR Code）。各平台的啟動外殼可替換。</summary>
public interface ILanAddressProvider
{
    /// <summary>最適合給其他裝置連入的排在前面；取不到時回傳空清單。</summary>
    IReadOnlyList<string> GetIPv4();
}
