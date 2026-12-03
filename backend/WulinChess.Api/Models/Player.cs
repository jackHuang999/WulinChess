using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Models;

public class Player
{
    /// <summary>真人為 SignalR 連線 ID；AI 為 "AI_A"/"AI_B"；等待線上玩家加入的空位為空字串。</summary>
    public string ConnectionId { get; set; } = string.Empty;
    public PieceColor? Color { get; set; }   // null = 顏色尚未決定
    public string CharacterId { get; set; } = string.Empty;
    public DateTime LastSeen { get; set; } = DateTime.UtcNow;
    public bool IsConnected { get; set; } = true;

    public bool IsAi { get; set; }
    public string AiDifficulty { get; set; } = "Normal";   // "Easy" | "Normal" | "Advanced" | "Hard" | "Master"

    /// <summary>爭霸賽的主玩家（真人，或 AI 模式下主玩家的 AI）。</summary>
    public bool IsMain { get; set; }
    /// <summary>賽事對局中，此座位對應的選手編號（0~7）；非賽事為 -1。</summary>
    public int TournamentSlot { get; set; } = -1;

    public bool IsPending => !IsAi && string.IsNullOrEmpty(ConnectionId);
    public bool IsHuman => !IsAi && !IsPending;
}
