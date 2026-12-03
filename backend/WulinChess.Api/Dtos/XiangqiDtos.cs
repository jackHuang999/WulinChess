namespace WulinChess.Api.Dtos;

/// <summary>一步著法的起訖點（象棋：row 0～9、col 0～8）。</summary>
public record BoardMoveDto(int FromRow, int FromCol, int ToRow, int ToCol);
