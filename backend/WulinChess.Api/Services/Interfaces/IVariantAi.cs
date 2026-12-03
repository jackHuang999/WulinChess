using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Services.Interfaces;

/// <summary>單一棋種的 AI：只負責挑選動作；落子時機、執行與廣播由 <see cref="IAiPlayerService"/> 處理。</summary>
public interface IVariantAi
{
    GameVariant Variant { get; }

    /// <summary>替 aiConnectionId 挑一個動作；沒有任何可做的動作（或對局已結束）時回傳 null。</summary>
    Task<AiAction?> ChooseActionAsync(GameRoom room, string aiConnectionId, string difficulty);
}
