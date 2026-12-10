using Microsoft.Extensions.Logging.Abstractions;
using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services;
using WulinChess.Api.Services.Interfaces;
using WulinChess.Api.Services.Skills;

namespace WulinChess.Tests;

/// <summary>絕技暗棋 M5：爭霸賽，以及絕技被識破。</summary>
public class SkillDarkTournamentTests
{
    private const string Owner = "owner";

    private readonly FakeHub _hub = new();
    private readonly GameRoomService _rooms = new();
    private readonly WuxiaContentService _content = new();
    private readonly GameEventService _events;
    private readonly TournamentService _tournaments;

    public SkillDarkTournamentTests()
    {
        _events = new GameEventService(_hub, _rooms, _content, NullLogger<GameEventService>.Instance);
        var dark = new GameLogicService();
        var rules = new GameRulesProvider(new IGameLogicService[] { dark, new SkillDarkLogicService(dark) });
        _tournaments = new TournamentService(_hub, _rooms, _events, _content, new IdleAi(), rules,
            NullLogger<TournamentService>.Instance);
    }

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

    private TournamentRoom Create()
    {
        var (t, error) = _tournaments.Create(Owner, humanMode: true, "zhangwuji", null, GameVariant.DarkSkill);
        Assert.Null(error);
        return t!;
    }

    private async Task<GameRoom> PlayRound(TournamentRoom t, int round)
    {
        await Until(() => t.WaitingStart && t.Round == round ? t : null);
        _tournaments.Skip(Owner, t.Id);
        return await Until(() => _rooms.GetRoomsByConnectionId(Owner)
            .FirstOrDefault(r => r.Status == GameStatus.InProgress && r.RoomId.EndsWith($"_{round}")));
    }

    [Fact]
    public void AiProxyMode_IsRejected()
    {
        var (t, error) = _tournaments.Create(Owner, humanMode: false, "zhangwuji", "Master", GameVariant.DarkSkill);
        Assert.Null(t);
        Assert.NotNull(error);
    }

    [Fact]
    public async Task SkillSuccessRate_DropsEachRound()
    {
        var t = Create();
        for (int round = 0; round < 3; round++)
        {
            var room = await PlayRound(t, round);
            Assert.Equal(GameVariant.DarkSkill, room.Variant);
            Assert.NotNull(room.Skill);
            Assert.Equal(new[] { 0.75, 0.5, 0.2 }[round], room.Skill!.SuccessRate);
            await _events.FinishAsync(room, Owner);
        }
        await Until(() => t.Result == "Champion" ? t : null);
    }

    [Theory]
    [InlineData(0.75)]
    [InlineData(0.5)]
    [InlineData(0.2)]
    public void SkillSucceedsAtTheGivenRate_ForEitherPlayer(double rate)
    {
        var logic = new SkillDarkLogicService(new GameLogicService());
        var rng = new Random(1);
        int succeeded = 0;
        const int Tries = 4000;
        for (int i = 0; i < Tries; i++)
        {
            var room = DarkTestRoom.Empty();
            room.Variant = GameVariant.DarkSkill;
            room.SkillSuccessRate = rate;
            int seat = i % 2;   // 兩個座位都一樣
            room.Players[seat].CharacterId = "saodiseng";
            room.CurrentTurnConnectionId = room.Players[seat].ConnectionId;
            for (int c = 0; c < 6; c++) room.Put(0, c, PieceType.Soldier, c % 2 == 0 ? PieceColor.Red : PieceColor.Black);
            logic.StartGame(room);
            room.Skill!.Rng = rng;
            room.Skill.Seats[seat].Moves = SkillEngine.LockedMoves;

            var (error, outcome, _) = SkillEngine.Use(room, room.Players[seat].ConnectionId, new List<CellRef>());
            Assert.Null(error);
            Assert.True(room.Skill.Seats[seat].Used);
            Assert.Equal(outcome!.Countered, room.Skill.Effects.Count == 0);
            if (!outcome.Countered) succeeded++;
        }
        Assert.InRange((double)succeeded / Tries, rate - 0.03, rate + 0.03);
    }

    [Fact]
    public void NormalGame_Uses75Percent()
    {
        var room = DarkTestRoom.Empty();
        new SkillDarkLogicService(new GameLogicService()).StartGame(room);
        Assert.Equal(0.75, room.Skill!.SuccessRate);
    }

    [Fact]
    public async Task DrawReplay_ResetsTheSkill()
    {
        var t = Create();
        var room = await PlayRound(t, 0);
        room.Skill!.Seats[0].Used = true;
        var before = room.Skill;
        await _events.FinishAsync(room, "draw");
        await Until(() => room is { Status: GameStatus.InProgress, TournamentAttempt: 2 } ? room : null);
        Assert.NotSame(before, room.Skill);
        Assert.All(room.Skill!.Seats, s => Assert.False(s.Used));
        await _tournaments.CloseAsync(t);
    }

    [Fact]
    public async Task CounteredSkill_IsConsumed_ChangesNothing_AndBothSidesSpeak()
    {
        var t = Create();
        for (int round = 0; round < 2; round++) await _events.FinishAsync(await PlayRound(t, round), Owner);
        var room = await PlayRound(t, 2);

        int seat = SkillEngine.SeatOf(room, Owner);
        var me = room.Players[seat];
        var opponent = room.Players[1 - seat];
        // 布置成可發動：過了前 3 手、顏色已定、盤上有明子可換
        room.CurrentTurnConnectionId = Owner;
        room.Skill!.Seats[seat].Moves = SkillEngine.LockedMoves;
        me.Color = PieceColor.Red;
        opponent.Color = PieceColor.Black;
        room.Board[0, 0]!.IsFaceDown = false;
        var before = GameStateMapper.ToCells(room);
        room.Skill.SuccessRate = 0;   // 必定被識破

        var (error, outcome, skill) = SkillEngine.Use(room, Owner, new List<CellRef>());
        Assert.Null(error);
        Assert.True(outcome!.Countered);
        Assert.Empty(outcome.Cells);
        Assert.Contains(SkillEngine.CounteredText, outcome.Text);
        Assert.Equal(before, GameStateMapper.ToCells(room));
        Assert.True(room.Skill.Seats[seat].Used);
        Assert.NotNull(SkillEngine.Use(room, Owner, new List<CellRef>()).Error);

        await _events.BroadcastSkillUsedAsync(room, Owner, skill!, outcome);
        var lines = await Until(() =>
        {
            var said = _hub.Sent.ToArray().Select(s => s.Argument).OfType<DialogueDto>()
                .Where(d => d.Event is "SkillCountered" or "SkillConcede").ToList();
            return said.Count == 2 ? said : null;
        });
        Assert.Equal((opponent.ConnectionId, "汝等雕蟲小技早已被吾識破"), (lines[0].ConnectionId, lines[0].Text));
        Assert.Equal((Owner, "閣下眼力過人，在下不敢再賣弄花招"), (lines[1].ConnectionId, lines[1].Text));
        await _tournaments.CloseAsync(t);
    }
}
