using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Interfaces;

namespace WulinChess.Api.Services;

public sealed class GameRulesProvider : IGameRulesProvider
{
    private readonly Dictionary<GameVariant, IGameLogicService> _rules;

    public GameRulesProvider(IEnumerable<IGameLogicService> rules) => _rules = rules.ToDictionary(r => r.Variant);

    public IGameLogicService For(GameVariant variant) =>
        _rules.TryGetValue(variant, out var rules) ? rules : throw new NotSupportedException($"尚未支援的棋種：{variant}");
}
