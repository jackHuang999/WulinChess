namespace WulinChess.Api.Services.Xiangqi;

/// <summary>一步象棋著法；From／To 為 <see cref="XiangqiPosition"/> 的內部座標。</summary>
public readonly record struct XiangqiMove(int From, int To)
{
    public static XiangqiMove Of(int fromRow, int fromCol, int toRow, int toCol) =>
        new(XiangqiPosition.Square(fromRow, fromCol), XiangqiPosition.Square(toRow, toCol));

    public int FromRow => XiangqiPosition.RowOf(From);
    public int FromCol => XiangqiPosition.ColOf(From);
    public int ToRow => XiangqiPosition.RowOf(To);
    public int ToCol => XiangqiPosition.ColOf(To);

    public override string ToString() => $"({FromRow},{FromCol})→({ToRow},{ToCol})";
}
