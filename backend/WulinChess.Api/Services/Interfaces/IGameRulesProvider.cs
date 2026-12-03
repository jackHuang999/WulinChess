using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Services.Interfaces;

public interface IGameRulesProvider
{
    /// <summary>取得該棋種的規則；尚未支援的棋種丟出 <see cref="NotSupportedException"/>。</summary>
    IGameLogicService For(GameVariant variant);
}
