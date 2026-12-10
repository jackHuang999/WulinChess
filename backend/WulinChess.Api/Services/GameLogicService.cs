using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Interfaces;

namespace WulinChess.Api.Services;

/// <summary>暗棋規則。</summary>
public class GameLogicService : IGameLogicService
{
    public GameVariant Variant => GameVariant.Dark;

    public Piece?[,] CreateBoard() => DarkBoardFactory.CreateShuffledBoard();

    /// <summary>暗棋開局時顏色未定（第一次翻牌才分配），不需額外設定。</summary>
    public void StartGame(GameRoom room) { }

    // 吃子等級（數字越大等級越高）
    private static readonly Dictionary<PieceType, int> Rank = new()
    {
        [PieceType.General]  = 7,
        [PieceType.Advisor]  = 6,
        [PieceType.Elephant] = 5,
        [PieceType.Chariot]  = 4,
        [PieceType.Horse]    = 3,
        [PieceType.Cannon]   = 2,
        [PieceType.Soldier]  = 1,
    };

    // ──────────────────────── 翻牌 ─────────────────────────

    public (bool IsValid, string? ErrorMsg) ValidateFlip(GameRoom room, string connectionId, int row, int col)
    {
        if (!IsCurrentTurn(room, connectionId))
            return (false, "尚未輪到您行動");
        if (!InBounds(room.Board, row, col))
            return (false, "超出棋盤範圍");

        var piece = room.Board[row, col];
        if (piece == null)
            return (false, "該格為空");
        if (!piece.IsFaceDown)
            return (false, "該棋子已翻開");

        return (true, null);
    }

    public FlipResultDto ExecuteFlip(GameRoom room, int row, int col) => ExecuteFlip(room, row, col, keepTurn: false);

    /// <summary>
    /// 同上；<paramref name="keepTurn"/> 為 true 時翻完不換手（絕技暗棋周伯通「連翻兩枚」的第一枚）。
    /// 標準暗棋一律傳 false，行為不變。
    /// </summary>
    public FlipResultDto ExecuteFlip(GameRoom room, int row, int col, bool keepTurn)
    {
        var piece = room.Board[row, col]!;
        piece.IsFaceDown = false;

        // 分配顏色：第一個翻牌的人取得該棋子顏色
        var flipper = room.Players.First(p => p.ConnectionId == room.CurrentTurnConnectionId);
        if (flipper.Color == null)
        {
            flipper.Color = piece.Color;
            var opponent = room.GetOpponent(room.CurrentTurnConnectionId!);
            if (opponent != null && opponent.Color == null)
                opponent.Color = piece.Color == PieceColor.Red ? PieceColor.Black : PieceColor.Red;
        }

        // 翻牌：重置閒置計數
        room.IdleMoveCount = 0;
        room.QuietMoves.Clear();

        var winner = CheckWinner(room);
        if (winner == null)
        {
            if (!keepTurn) winner = PassTurn(room);
        }
        else
        {
            room.WinnerId = winner;
        }
        room.LastActivityAt = DateTime.UtcNow;

        return new FlipResultDto(row, col, piece.Type.ToString(), piece.Color.ToString(), room.CurrentTurnConnectionId!, winner, false);
    }

    // ──────────────────────── 移動/吃子 ──────────────────────

    public (bool IsValid, string? ErrorMsg) ValidateMove(
        GameRoom room, string connectionId,
        int fromRow, int fromCol, int toRow, int toCol)
    {
        if (!IsCurrentTurn(room, connectionId))
            return (false, "尚未輪到您行動");
        if (!InBounds(room.Board, fromRow, fromCol) || !InBounds(room.Board, toRow, toCol))
            return (false, "超出棋盤範圍");

        var from = room.Board[fromRow, fromCol];
        if (from == null || from.IsFaceDown)
            return (false, "來源棋子無效");

        // 必須移動己方棋子
        var player = room.Players.First(p => p.ConnectionId == connectionId);
        if (from.Color != player.Color)
            return (false, "無法移動對方棋子");

        var to = room.Board[toRow, toCol];

        if (from.Type == PieceType.Cannon)
            return ValidateCannon(room, fromRow, fromCol, toRow, toCol, to);

        // 一般棋子：只能上下左右各一格
        if (!IsAdjacent(fromRow, fromCol, toRow, toCol))
            return (false, "移動路徑不合法");

        if (to == null) return (true, null); // 移動至空格

        // 吃子
        if (to.IsFaceDown)
            return (false, "無法吃尚未翻開的棋子");
        if (to.Color == from.Color)
            return (false, "無法吃自己的棋子");

        if (!CanCapture(from.Type, to.Type))
            return (false, "等級不足，無法吃此棋子");

        return (true, null);
    }

    public MoveResultDto ExecuteMove(
        GameRoom room,
        int fromRow, int fromCol, int toRow, int toCol) =>
        ExecuteMove(room, fromRow, fromCol, toRow, toCol, null);

    /// <summary>
    /// 同上；<paramref name="afterBoardChange"/> 在棋子移動完、尚未判定勝負前呼叫，
    /// 讓絕技暗棋能在此時改動盤面（例如鰲拜的自爆）。標準暗棋傳 null，行為不變。
    /// </summary>
    public MoveResultDto ExecuteMove(
        GameRoom room,
        int fromRow, int fromCol, int toRow, int toCol,
        Action<GameRoom>? afterBoardChange) =>
        ExecuteMove(room, fromRow, fromCol, toRow, toCol, afterBoardChange, keepTurn: false);

    /// <summary>同上；<paramref name="keepTurn"/> 為 true 時走完不換手（絕技暗棋東方不敗吃子後的再走一步）。</summary>
    public MoveResultDto ExecuteMove(
        GameRoom room,
        int fromRow, int fromCol, int toRow, int toCol,
        Action<GameRoom>? afterBoardChange,
        bool keepTurn)
    {
        var from = room.Board[fromRow, fromCol]!;
        var to   = room.Board[toRow, toCol];

        bool isCapture = to != null;
        string? capturedType = to?.Type.ToString();

        room.Board[toRow, toCol]   = from;
        room.Board[fromRow, fromCol] = null;
        afterBoardChange?.Invoke(room);

        // ① 長追歷史（保留最後 10 步）
        var record = new MoveRecord(room.CurrentTurnConnectionId!, fromRow, fromCol, toRow, toCol);
        room.MoveHistory.Add(record);
        if (room.MoveHistory.Count > 10) room.MoveHistory.RemoveAt(0);
        bool chaseWarning = room.MoveHistory.Count(m => m == record) >= 3;

        // ② 閒置計數：吃子或翻牌歸零，否則累加
        if (isCapture) { room.IdleMoveCount = 0; room.QuietMoves.Clear(); }
        else
        {
            room.IdleMoveCount++;
            room.QuietMoves.Add(record);
            if (room.QuietMoves.Count > 60) room.QuietMoves.RemoveAt(0);   // 真人對真人沒有步數和局，設上限
        }
        bool idleWarning = room.IdleMoveCount >= 30;

        var winner = CheckWinner(room);
        if (winner == null)
        {
            if (!keepTurn) winner = PassTurn(room);
        }
        else
        {
            room.WinnerId = winner;
        }
        room.LastActivityAt = DateTime.UtcNow;

        return new MoveResultDto(fromRow, fromCol, toRow, toCol, isCapture, capturedType, room.CurrentTurnConnectionId!, winner, chaseWarning, idleWarning);
    }

    /// <summary>
    /// 換手並做換手後的判定：新當前玩家無合法動作（困斃）對手勝、死局和棋。回傳勝負（null＝繼續，"draw"＝和局），並寫入 <see cref="GameRoom.WinnerId"/>。
    /// </summary>
    public string? PassTurn(GameRoom room)
    {
        string? winner = null;
        SwitchTurn(room);
        // 困斃判定：換手後若新當前玩家無合法動作，對手勝
        if (!HasAnyLegalMove(room, room.CurrentTurnConnectionId!))
            winner = room.GetOpponent(room.CurrentTurnConnectionId!)?.ConnectionId;
        // 死局和棋判定
        if (winner == null && CheckAutoDraw(room))
            winner = "draw";
        if (winner != null) room.WinnerId = winner;
        room.LastActivityAt = DateTime.UtcNow;
        return winner;
    }

    /// <summary>吃子等級（數字越大越高）。絕技暗棋的「大一級」等規則用。</summary>
    public static int RankOf(PieceType type) => Rank[type];

    /// <summary>單純依等級判斷 attacker 能否吃 defender（含卒吃將、將不吃卒；砲另計）。</summary>
    public static bool CanCaptureByRank(PieceType attacker, PieceType defender) => CanCapture(attacker, defender);

    public string? CheckWinner(GameRoom room)
    {
        // 棋盤上仍有暗棋時不可判定勝負
        for (int r = 0; r < room.Board.GetLength(0); r++)
            for (int c = 0; c < room.Board.GetLength(1); c++)
                if (room.Board[r, c]?.IsFaceDown == true)
                    return null;

        // 全部明牌，檢查是否有玩家棋子全滅
        foreach (var player in room.Players)
        {
            if (player.Color == null) continue;
            bool hasAnyPiece = false;
            for (int r = 0; r < room.Board.GetLength(0); r++)
                for (int c = 0; c < room.Board.GetLength(1); c++)
                    if (room.Board[r, c]?.Color == player.Color)
                    { hasAnyPiece = true; break; }
            if (!hasAnyPiece)
            {
                // 此玩家的棋子全被吃光，回傳對手為勝者
                var opponent = room.GetOpponent(player.ConnectionId);
                return opponent?.ConnectionId;
            }
        }
        return null;
    }

    // ──────────────────────── 私有輔助 ────────────────────────

    private static bool IsCurrentTurn(GameRoom room, string connectionId) =>
        room.CurrentTurnConnectionId == connectionId;

    private static bool InBounds(Piece?[,] board, int row, int col) =>
        row >= 0 && row < board.GetLength(0) && col >= 0 && col < board.GetLength(1);

    private static bool IsAdjacent(int r1, int c1, int r2, int c2) =>
        (Math.Abs(r1 - r2) == 1 && c1 == c2) ||
        (Math.Abs(c1 - c2) == 1 && r1 == r2);

    /// <summary>砲的合法性驗證</summary>
    private static (bool IsValid, string? ErrorMsg) ValidateCannon(
        GameRoom room, int fromRow, int fromCol, int toRow, int toCol, Piece? target)
    {
        // 砲只能走同行或同列
        if (fromRow != toRow && fromCol != toCol)
            return (false, "砲只能走同行或同列");

        if (target == null)
        {
            // 移動：與其他棋子相同，只能上下左右走一格
            if (!IsAdjacent(fromRow, fromCol, toRow, toCol)) return (false, "砲移動時只能走一格");
            return (true, null);
        }

        // 吃子：中間必須剛好一顆棋子（炮架），距離不限
        int between = CountPiecesBetween(room.Board, fromRow, fromCol, toRow, toCol);
        if (between != 1) return (false, "砲吃子時中間必須剛好一顆棋子");
        if (target.IsFaceDown) return (false, "無法吃尚未翻開的棋子");
        var player = room.Players.First(p =>
            p.ConnectionId == room.CurrentTurnConnectionId);
        if (target.Color == player.Color) return (false, "無法吃自己的棋子");
        return (true, null);
    }

    private static int CountPiecesBetween(Piece?[,] board, int r1, int c1, int r2, int c2)
    {
        int count = 0;
        if (r1 == r2)
        {
            int minC = Math.Min(c1, c2), maxC = Math.Max(c1, c2);
            for (int c = minC + 1; c < maxC; c++)
                if (board[r1, c] != null) count++;
        }
        else
        {
            int minR = Math.Min(r1, r2), maxR = Math.Max(r1, r2);
            for (int r = minR + 1; r < maxR; r++)
                if (board[r, c1] != null) count++;
        }
        return count;
    }

    /// <summary>判斷 attacker 是否可以吃 defender（含卒吃將特例、將不可吃卒）</summary>
    private static bool CanCapture(PieceType attacker, PieceType defender)
    {
        // 卒/兵 可以吃 將/帥（特例）
        if (attacker == PieceType.Soldier && defender == PieceType.General) return true;
        // 將/帥 不可吃 卒/兵
        if (attacker == PieceType.General && defender == PieceType.Soldier) return false;
        // 砲由 ValidateCannon 處理，此處不再判斷
        if (attacker == PieceType.Cannon) return true;
        return Rank[attacker] >= Rank[defender];
    }

    private static string SwitchTurn(GameRoom room)
    {
        var opponent = room.GetOpponent(room.CurrentTurnConnectionId!);
        room.CurrentTurnConnectionId = opponent?.ConnectionId ?? room.CurrentTurnConnectionId;
        return room.CurrentTurnConnectionId!;
    }

    // ──────────────────────── 死局和棋判定 ────────────────────────────────

    /// <summary>棋盤全明牌且雙方皆無任何吃子機會時，自動和局</summary>
    private static bool CheckAutoDraw(GameRoom room)
    {
        // 有暗棋尚未翻開，不判定
        for (int r = 0; r < room.Board.GetLength(0); r++)
            for (int c = 0; c < room.Board.GetLength(1); c++)
                if (room.Board[r, c]?.IsFaceDown == true)
                    return false;

        return !AnyCaptureExists(room, PieceColor.Red)
            && !AnyCaptureExists(room, PieceColor.Black);
    }

    /// <summary>
    /// 指定顏色是否有任何「未來可能的」吃子動作。
    /// 普通棋子：只要等級相容即可（棋子可移動到相鄰位置）。
    /// 砲：需要炮架，故棋盤上總棋子數 ≥ 3 且對方有棋子時，有吃子可能。
    /// </summary>
    private static bool AnyCaptureExists(GameRoom room, PieceColor color)
    {
        // 統計棋盤上所有明牌棋子總數（含雙方）
        int totalPieces = 0;
        for (int r = 0; r < room.Board.GetLength(0); r++)
            for (int c = 0; c < room.Board.GetLength(1); c++)
                if (room.Board[r, c] is { IsFaceDown: false })
                    totalPieces++;

        for (int r = 0; r < room.Board.GetLength(0); r++)
        {
            for (int c = 0; c < room.Board.GetLength(1); c++)
            {
                var piece = room.Board[r, c];
                if (piece == null || piece.IsFaceDown || piece.Color != color) continue;

                if (piece.Type == PieceType.Cannon)
                {
                    // 砲需炮架：總棋子 ≥ 3（砲本身 + 炮架 + 目標），且對方有棋子
                    if (totalPieces >= 3 && HasOpponentPiece(room, color))
                        return true;
                }
                else
                {
                    // 普通棋子：等級可吃到對方任一棋子即有可能（位置可調整）
                    if (CanCaptureAnyOpponent(room, piece.Type, color))
                        return true;
                }
            }
        }
        return false;
    }

    private static bool HasOpponentPiece(GameRoom room, PieceColor myColor)
    {
        for (int r = 0; r < room.Board.GetLength(0); r++)
            for (int c = 0; c < room.Board.GetLength(1); c++)
            {
                var p = room.Board[r, c];
                if (p is { IsFaceDown: false } && p.Color != myColor)
                    return true;
            }
        return false;
    }

    private static bool CanCaptureAnyOpponent(GameRoom room, PieceType myType, PieceColor myColor)
    {
        for (int r = 0; r < room.Board.GetLength(0); r++)
            for (int c = 0; c < room.Board.GetLength(1); c++)
            {
                var p = room.Board[r, c];
                if (p is { IsFaceDown: false } && p.Color != myColor)
                    if (CanCapture(myType, p.Type)) return true;
            }
        return false;
    }

    // ──────────────────────── 困斃（關廁所）判定 ──────────────────────────

    /// <summary>判斷指定玩家是否還有至少一個合法動作（可翻牌或可移動棋子）</summary>
    private static bool HasAnyLegalMove(GameRoom room, string connectionId)
    {
        // 棋盤上有暗棋時，當前玩家可翻牌，永遠有合法動作
        for (int r = 0; r < room.Board.GetLength(0); r++)
            for (int c = 0; c < room.Board.GetLength(1); c++)
                if (room.Board[r, c]?.IsFaceDown == true)
                    return true;

        var player = room.Players.FirstOrDefault(p => p.ConnectionId == connectionId);
        if (player?.Color == null) return true; // 顏色未分配，視為有動作

        var myColor = player.Color.Value;

        for (int r = 0; r < room.Board.GetLength(0); r++)
        {
            for (int c = 0; c < room.Board.GetLength(1); c++)
            {
                var piece = room.Board[r, c];
                if (piece == null || piece.IsFaceDown || piece.Color != myColor) continue;

                if (piece.Type == PieceType.Cannon)
                {
                    if (CannonHasMove(room, r, c, myColor)) return true;
                }
                else
                {
                    if (RegularPieceHasMove(room, r, c, piece.Type, myColor)) return true;
                }
            }
        }
        return false;
    }

    private static bool RegularPieceHasMove(GameRoom room, int r, int c, PieceType type, PieceColor color)
    {
        int[] dr = { -1, 1, 0, 0 };
        int[] dc = { 0, 0, -1, 1 };
        for (int i = 0; i < 4; i++)
        {
            int nr = r + dr[i], nc = c + dc[i];
            if (!InBounds(room.Board, nr, nc)) continue;
            var target = room.Board[nr, nc];
            if (target == null) return true; // 可移至空格
            if (target.IsFaceDown) continue; // 明棋才能吃
            if (target.Color != color && CanCapture(type, target.Type)) return true;
        }
        return false;
    }

    private static bool CannonHasMove(GameRoom room, int r, int c, PieceColor color)
    {
        int[][] dirs = { new[] { 0, -1 }, new[] { 0, 1 }, new[] { -1, 0 }, new[] { 1, 0 } };
        foreach (var dir in dirs)
        {
            int nr = r + dir[0], nc = c + dir[1];
            int between = 0;
            bool adjacent = true;
            for (; InBounds(room.Board, nr, nc); adjacent = false)
            {
                var t = room.Board[nr, nc];
                if (t == null)
                {
                    if (adjacent) return true; // 相鄰空格，可移動一格
                }
                else
                {
                    between++;
                    if (between == 1)
                    {
                        // 第一顆是炮架，繼續掃描
                    }
                    else // between == 2：炮架後的第一顆才是目標
                    {
                        if (!t.IsFaceDown && t.Color != color) return true;
                        break;
                    }
                }
                nr += dir[0];
                nc += dir[1];
            }
        }
        return false;
    }
}
