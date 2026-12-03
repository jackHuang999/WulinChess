using Microsoft.Extensions.Logging.Abstractions;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services;
using WulinChess.Api.Services.Interfaces;
using WulinChess.Api.Services.Xiangqi;

namespace WulinChess.Tests;

public class TournamentVariantTests
{
    private const string Owner = "owner";

    private readonly FakeHub _hub = new();
    private readonly GameRoomService _rooms = new();
    private readonly WuxiaContentService _content = new();
    private readonly GameEventService _events;
    private readonly TournamentService _tournaments;

    public TournamentVariantTests()
    {
        _events = new GameEventService(_hub, _rooms, _content, NullLogger<GameEventService>.Instance);
        var rules = new GameRulesProvider(new IGameLogicService[] { new GameLogicService(), new XiangqiLogicService() });
        _tournaments = new TournamentService(_hub, _rooms, _events, _content, new IdleAi(), rules,
            NullLogger<TournamentService>.Instance);
    }

    /// <summary>不落子的 AI：讓測試自己控制對局。</summary>
    private sealed class IdleAi : IAiPlayerService
    {
        public Task TriggerAiMoveAsync(GameRoom room) => Task.CompletedTask;
    }

    private static async Task<T> Until<T>(Func<T?> probe, int seconds = 15) where T : class
    {
        for (var end = DateTime.UtcNow.AddSeconds(seconds); DateTime.UtcNow < end; await Task.Delay(30))
            if (probe() is { } value) return value;
        throw new TimeoutException();
    }

    /// <summary>建立真人賽事並按下開戰，回傳主玩家的第一盤。</summary>
    private async Task<(TournamentRoom Tournament, GameRoom Room)> Start(GameVariant variant)
    {
        var character = _content.Public.Characters[0].Id;
        var (t, error) = _tournaments.Create(Owner, humanMode: true, character, null, variant);
        Assert.Null(error);
        await Until(() => t!.WaitingStart ? t : null);
        _tournaments.Skip(Owner, t!.Id);
        var room = await Until(() => _rooms.GetRoomsByConnectionId(Owner).FirstOrDefault(r => r.Status == GameStatus.InProgress));
        return (t, room);
    }

    private static TournamentMatch Mine(TournamentRoom t) =>
        t.Rounds[0].First(m => m.A == t.MainSlot || m.B == t.MainSlot);

    /// <summary>第一盤和局後等重賽開打。</summary>
    private async Task Rematch(GameRoom room)
    {
        await _events.FinishAsync(room, "draw");
        await Until(() => room is { Status: GameStatus.InProgress, TournamentAttempt: 2 } ? room : null);
    }

    [Fact]
    public async Task XiangqiTournament_PlaysOnAXiangqiBoard()
    {
        var (t, room) = await Start(GameVariant.Xiangqi);

        Assert.Equal(GameVariant.Xiangqi, room.Variant);
        Assert.Equal((10, 9), (room.Board.GetLength(0), room.Board.GetLength(1)));
        Assert.Equal(PieceColor.Red, room.CurrentPlayer!.Color);
        Assert.Equal("Xiangqi", _tournaments.ToDto(t).Variant);
        Assert.Equal("Normal", room.Players.Single(p => p.IsAi).AiDifficulty);
        await _tournaments.CloseAsync(t);
    }

    [Fact]
    public async Task XiangqiRematch_GivesRedToThePreviousBlack()
    {
        var (t, room) = await Start(GameVariant.Xiangqi);
        var previousBlack = room.Players.Single(p => p.Color == PieceColor.Black);
        room.Board[0, 0] = null;
        room.MoveList.Add("炮二平五");

        await Rematch(room);

        Assert.Equal(PieceColor.Red, previousBlack.Color);
        Assert.Same(previousBlack, room.CurrentPlayer);
        Assert.NotNull(room.Board[0, 0]);                 // 重新擺盤
        Assert.Empty(room.MoveList);
        Assert.Equal(1, Mine(t).Redos);
        await _tournaments.CloseAsync(t);
    }

    [Fact]
    public async Task XiangqiSecondDraw_IsDecidedByMaterial()
    {
        var (t, room) = await Start(GameVariant.Xiangqi);
        await Rematch(room);
        var human = room.Players.Single(p => p.IsHuman);
        // 拿掉真人一顆車：對手子力較高
        for (int r = 0; r < 10; r++)
            if (room.Board[r, 0] is { Type: PieceType.Chariot } p && p.Color == human.Color) room.Board[r, 0] = null;
        var opponentSlot = room.Players.Single(x => x.IsAi).TournamentSlot;
        _hub.Sent.Clear();

        await _events.FinishAsync(room, "draw");
        await Until(() => t.Phase == "Finished" ? t : null);

        var match = Mine(t);
        Assert.Equal((true, false, opponentSlot), (match.ByMaterial, match.ByLottery, match.Winner));
        Assert.Equal("Eliminated", t.Result);
        Assert.Contains(_hub.Sent, s => s.Method == "TournamentDecided");
    }

    [Fact]
    public async Task XiangqiSecondDraw_WithEqualMaterial_GoesToLottery()
    {
        var (t, room) = await Start(GameVariant.Xiangqi);
        await Rematch(room);

        await _events.FinishAsync(room, "draw");
        await Until(() => Mine(t).Winner >= 0 ? t : null);

        Assert.True(Mine(t).ByLottery);
        Assert.False(Mine(t).ByMaterial);
        await _tournaments.CloseAsync(t);
    }

    [Fact]
    public async Task XiangqiHumanChampion_PlaysThreeRoundsAgainstRisingOpponents()
    {
        var (t, room) = await Start(GameVariant.Xiangqi);
        var faced = new List<string>();
        for (int round = 0; round < 3; round++)
        {
            Assert.Equal(GameVariant.Xiangqi, room.Variant);
            faced.Add(room.Players.Single(p => p.IsAi).AiDifficulty);
            var roomId = room.RoomId;
            await _events.FinishAsync(room, room.Players.Single(p => p.IsHuman).ConnectionId);
            if (round == 2) break;
            await Until(() => t.WaitingStart ? t : null);
            _tournaments.Skip(Owner, t.Id);
            room = await Until(() => _rooms.GetRoomsByConnectionId(Owner)
                .FirstOrDefault(r => r.RoomId != roomId && r.Status == GameStatus.InProgress));
        }

        await Until(() => t.Phase == "Finished" ? t : null);
        Assert.Equal("Champion", t.Result);
        Assert.Equal(new[] { "Normal", "Advanced", "Master" }, faced);
    }

    [Theory]
    [InlineData(GameVariant.Xiangqi, 60)]
    [InlineData(GameVariant.Dark, 20)]
    public async Task ManualDraw_NeedsEnoughIdleMoves(GameVariant variant, int limit)
    {
        var (t, room) = await Start(variant);
        foreach (var piece in room.Board)
            if (piece != null) piece.IsFaceDown = false;
        var human = room.Players.Single(p => p.IsHuman).ConnectionId;

        room.IdleMoveCount = limit - 1;
        Assert.False(await _tournaments.RequestDrawAsync(room, human));
        room.IdleMoveCount = limit;
        Assert.True(await _tournaments.RequestDrawAsync(room, human));
        await _tournaments.CloseAsync(t);
    }

    [Fact]
    public async Task DarkTournament_IsUnchanged()
    {
        var (t, room) = await Start(GameVariant.Dark);

        Assert.Equal(GameVariant.Dark, room.Variant);
        Assert.Equal((4, 8), (room.Board.GetLength(0), room.Board.GetLength(1)));
        Assert.Equal(3, t.MaxAttempts);
        Assert.Equal("Dark", _tournaments.ToDto(t).Variant);
        await _tournaments.CloseAsync(t);
    }

    [Theory]
    [InlineData(GameVariant.Xiangqi, "t1", 10)]
    [InlineData(GameVariant.Xiangqi, null, 5)]
    [InlineData(GameVariant.Dark, "t1", 5)]
    public void IdleTimeout_IsLongerOnlyForXiangqiTournaments(GameVariant variant, string? tournamentId, int minutes) =>
        Assert.Equal(TimeSpan.FromMinutes(minutes),
            CleanUpService.TimeoutFor(new GameRoom { Variant = variant, TournamentId = tournamentId }));

    [Fact]
    public void Material_CountsCrossedSoldiersDouble()
    {
        var start = XiangqiPosition.FromFen(XiangqiPosition.StartFen).ToBoard();
        // 2 車 2 馬 2 炮 2 士 2 象 5 兵
        Assert.Equal(1800 + 800 + 920 + 400 + 400 + 500, XiangqiEvaluator.Material(start, PieceColor.Red));
        Assert.Equal(XiangqiEvaluator.Material(start, PieceColor.Red), XiangqiEvaluator.Material(start, PieceColor.Black));

        var crossed = XiangqiPosition.FromFen("3k5/9/9/9/4P4/4p4/9/9/9/5K3 w").ToBoard();
        Assert.Equal(200, XiangqiEvaluator.Material(crossed, PieceColor.Red));
        Assert.Equal(200, XiangqiEvaluator.Material(crossed, PieceColor.Black));
    }
}
