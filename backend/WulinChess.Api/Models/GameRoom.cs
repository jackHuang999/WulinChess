using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Xiangqi;

namespace WulinChess.Api.Models;

public record MoveRecord(string ConnectionId, int FromRow, int FromCol, int ToRow, int ToCol);

/// <summary>一個場地上的一局；RoomId 即場地 id（一個場地同時只有一局）。Players[0] 為玩家 A、[1] 為玩家 B。</summary>
public class GameRoom
{
    public string RoomId { get; set; } = string.Empty;
    public string VenueId { get; set; } = string.Empty;
    public List<Player> Players { get; set; } = new();
    public GameVariant Variant { get; set; } = GameVariant.Dark;
    /// <summary>盤面；尺寸依 <see cref="Variant"/>（暗棋 4×8）。</summary>
    public Piece?[,] Board { get; set; } = new Piece[4, 8];
    /// <summary>絕技暗棋的絕技狀態；其他棋種為 null。每次開局由 <c>SkillDarkLogicService.StartGame</c> 重建。</summary>
    public SkillState? Skill { get; set; }
    public string? CurrentTurnConnectionId { get; set; }
    public GameStatus Status { get; set; } = GameStatus.Waiting;
    public DateTime LastActivityAt { get; set; } = DateTime.UtcNow;

    /// <summary>開局「先攻／後攻」抽籤動畫播完的時間；AI 的第一手不會早於此刻。</summary>
    public DateTime FirstMoveNotBefore { get; set; } = DateTime.MinValue;
    public string? WinnerId { get; set; }
    /// <summary>規則判定的結束原因（象棋：Checkmate、Stalemate、PerpetualCheck、PerpetualChase、Repetition、NaturalLimit、Insufficient、MoveLimit）；暗棋不使用。</summary>
    public string? EndReason { get; set; }

    /// <summary>觀戰者連線（AI 對 AI 時的建立者）。</summary>
    public HashSet<string> Spectators { get; } = new();
    /// <summary>本局已說過「快輸了」台詞的玩家（每人只說一次）。</summary>
    public HashSet<string> NearDefeatSaid { get; } = new();
    /// <summary>象棋：各玩家上次說「將軍」台詞時的步數（避免連續將軍洗版）。</summary>
    public Dictionary<string, int> CheckLineAt { get; } = new();
    /// <summary>斷線中的觀戰者（連線 ID → 斷線時間）。保留期間仍留在 Spectators，重新整理頁面可接回觀戰。</summary>
    public Dictionary<string, DateTime> DisconnectedSpectators { get; } = new();
    /// <summary>目前仍連線中的觀戰者人數（不含保留中的斷線觀戰者）。</summary>
    public int ConnectedSpectatorCount => Spectators.Count(s => !DisconnectedSpectators.ContainsKey(s));

    // 棋步紀錄：暗棋只保留最後 10 步（長追追蹤），象棋保留整局
    public List<MoveRecord> MoveHistory { get; set; } = new();

    /// <summary>暗棋：上次吃子或翻牌之後的走子紀錄，供 AI 判斷是否在來回走。</summary>
    public List<MoveRecord> QuietMoves { get; } = new();

    // 連續無意義走位計數（翻牌或吃子時歸零）
    public int IdleMoveCount { get; set; } = 0;

    /// <summary>象棋：本局的局面紀錄（首筆為開局），供重複局面、自然限著判定與 AI 使用。</summary>
    public List<XiangqiPly> PositionHistory { get; } = new();
    /// <summary>象棋：中文記譜，一步一筆。</summary>
    public List<string> MoveList { get; } = new();

    // 協議和局狀態（記錄提議方 ConnectionId；null 表示無提議中）
    public string? DrawProposerConnectionId { get; set; }

    /// <summary>提出上訴（要求再戰）的輸家連線 ID；null 表示沒有等待回應的上訴。</summary>
    public string? AppealerConnectionId { get; set; }

    /// <summary>所屬的爭霸賽 ID；null 表示一般場地對局。賽事對局不佔用場地，RoomId 為獨立 ID。</summary>
    public string? TournamentId { get; set; }
    /// <summary>最近一次絕技演出結束的時間。</summary>
    public DateTime SkillShowUntil { get; set; }
    /// <summary>絕技暗棋：發動絕技的成功率，其餘的機率會被對手識破、沒有任何效果。爭霸賽依輪次調低。</summary>
    public double SkillSuccessRate { get; set; } = SkillState.NormalSuccessRate;
    /// <summary>賽事中這場是第幾次開打（1～3，和局會換邊重打）。</summary>
    public int TournamentAttempt { get; set; } = 1;

    public bool HasAi =>Players.Any(p => p.IsAi);

    /// <summary>還有人在看這局：連線中的真人玩家或觀戰者。</summary>
    public bool HasWatcher => Spectators.Count > 0 || Players.Any(p => p.IsHuman && p.IsConnected);

    public Player? CurrentPlayer =>
        Players.FirstOrDefault(p => p.ConnectionId == CurrentTurnConnectionId);

    public Player? GetOpponent(string connectionId) =>
        Players.FirstOrDefault(p => p.ConnectionId != connectionId);
}
