using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Interfaces;
using WulinChess.Api.Services.Skills;

namespace WulinChess.Api.Services;

/// <summary>
/// 絕技暗棋 AI：沿用標準暗棋 AI 的各級強度，AI 本身沒有絕技。
/// 它只負責「守規矩」：搜尋型（大師兄以上）的 <see cref="HardAiSearch"/> 本身就認得真人絕技的效果；
/// 工讀生、入門弟子挑出的走法若被效果禁止，在這裡改從合法動作中挑一個（優先吃子）。
/// </summary>
public sealed class SkillDarkAi : IVariantAi
{
    private readonly DarkChessAi _dark;
    private readonly SkillDarkLogicService _logic;
    private readonly Random _rng = new();

    public SkillDarkAi(DarkChessAi dark, SkillDarkLogicService logic)
    {
        _dark = dark;
        _logic = logic;
    }

    public GameVariant Variant => GameVariant.DarkSkill;

    public async Task<AiAction?> ChooseActionAsync(GameRoom room, string aiConnectionId, string difficulty)
    {
        var action = await _dark.ChooseActionAsync(room, aiConnectionId, difficulty);
        if (action == null || room.Skill is not { Effects.Count: > 0 }) return action;
        if (action.Type == AiActionType.Flip ||
            _logic.ValidateMove(room, aiConnectionId, action.FromRow, action.FromCol, action.ToRow, action.ToCol).IsValid)
            return action;
        return Fallback(room, aiConnectionId) ?? action;
    }

    private AiAction? Fallback(GameRoom room, string aiId)
    {
        var captures = new List<AiAction>();
        var quiet = new List<AiAction>();
        var color = room.Players.FirstOrDefault(p => p.ConnectionId == aiId)?.Color;

        foreach (var (r, c, p) in SkillBoard.Pieces(room.Board))
        {
            if (p.IsFaceDown) { quiet.Add(new AiAction(AiActionType.Flip, r, c, r, c)); continue; }
            if (p.Color != color) continue;
            for (int tr = 0; tr < room.Board.GetLength(0); tr++)
                for (int tc = 0; tc < room.Board.GetLength(1); tc++)
                {
                    if (!_logic.ValidateMove(room, aiId, r, c, tr, tc).IsValid) continue;
                    bool capture = room.Board[tr, tc] != null;
                    (capture ? captures : quiet).Add(new AiAction(AiActionType.Move, r, c, tr, tc, capture));
                }
        }
        var pool = captures.Count > 0 ? captures : quiet;
        return pool.Count == 0 ? null : pool[_rng.Next(pool.Count)];
    }
}
