using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Models;

/// <summary>晉級對戰表上的一場對戰。第 1 輪的 A/B 在建立時決定，之後各輪由前一輪勝者遞補。</summary>
public class TournamentMatch
{
    public int Round { get; init; }
    public int Index { get; init; }
    public string VenueId { get; init; } = string.Empty;
    public int A { get; set; } = -1;
    public int B { get; set; } = -1;
    public int Winner { get; set; } = -1;
    /// <summary>和局用完重打次數後以抽籤決定。</summary>
    public bool ByLottery { get; set; }
    /// <summary>象棋：重賽仍和，以終局子力判定。</summary>
    public bool ByMaterial { get; set; }
    /// <summary>和局重打了幾次（暗棋 0～2、象棋 0～1）。</summary>
    public int Redos { get; set; }
}

public class TournamentEntrant
{
    public string CharacterId { get; init; } = string.Empty;
    /// <summary>主玩家（真人，或 AI 模式下主玩家挑的那位 AI）。</summary>
    public bool IsMain { get; init; }
}

public record TournamentGameOutcome(string WinnerId, string? Reason);

/// <summary>武林盟主爭霸賽：8 人淘汰賽，記憶體儲存。</summary>
public class TournamentRoom
{
    public static readonly string[] RoundDifficulty = { "Normal", "Advanced", "Master" };
    /// <summary>絕技暗棋各輪的絕技成功率（其餘會被對手識破）。</summary>
    public static readonly double[] RoundSkillSuccess = { 0.75, 0.5, 0.2 };
    public static readonly string[] RoundNames = { "八強賽", "四強賽", "決賽" };

    public string Id { get; init; } = string.Empty;
    /// <summary>本屆賽事的棋種。</summary>
    public GameVariant Variant { get; init; } = GameVariant.Dark;
    /// <summary>每場對戰最多開打幾次（含首戰）：暗棋 3、象棋 2。</summary>
    public int MaxAttempts => Variant == GameVariant.Xiangqi ? 2 : 3;
    /// <summary>主玩家選真人下棋（true），或讓 AI 代打自己只觀戰（false）。</summary>
    public bool IsHumanMode { get; init; }
    /// <summary>AI 模式下主玩家那位 AI 的強度。</summary>
    public string MainDifficulty { get; init; } = "Normal";
    public string OwnerConnectionId { get; set; } = string.Empty;
    public bool OwnerConnected { get; set; } = true;
    public DateTime OwnerLastSeen { get; set; } = DateTime.UtcNow;

    public List<TournamentEntrant> Entrants { get; init; } = new();
    public int MainSlot => Entrants.FindIndex(e => e.IsMain);
    /// <summary>三輪的對戰：[0] 四場、[1] 兩場、[2] 一場。</summary>
    public List<TournamentMatch[]> Rounds { get; init; } = new();

    public int Round { get; set; }
    /// <summary>Bracket＝顯示對戰表；Playing＝主玩家的對局進行中；Finished＝賽事結束。</summary>
    public string Phase { get; set; } = "Bracket";
    /// <summary>Champion｜Eliminated｜Closed（Phase 為 Finished 時）。</summary>
    public string? Result { get; set; }
    public string? Notice { get; set; }
    public string? CurrentRoomId { get; set; }
    /// <summary>對戰表正在等主玩家按「開戰」。</summary>
    public bool WaitingStart { get; set; }
    public DateTime LastActivityAt { get; set; } = DateTime.UtcNow;
    public bool Closed { get; set; }
    /// <summary>本輪其他場次的勝負是否已公開（主玩家的對局打完才公開，避免提早劇透）。</summary>
    public bool RoundRevealed { get; set; } = true;

    public TaskCompletionSource<TournamentGameOutcome?> GameResult { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource SkipSignal { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}
