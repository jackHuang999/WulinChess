namespace WulinChess.Api.Dtos;

public record BoardCellDto(
    int Row,
    int Col,
    bool IsEmpty,
    bool IsFaceDown,
    string? PieceType,    // null = 蓋面或空格
    string? PieceColor    // null = 蓋面或空格
);
