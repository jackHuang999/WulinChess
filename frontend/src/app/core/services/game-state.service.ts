import { Injectable, OnDestroy } from '@angular/core';
import { BehaviorSubject, Subscription } from 'rxjs';
import { map } from 'rxjs/operators';
import { BoardCell } from '../../models/board-cell.model';
import { PieceColor, PieceType, GameStatus, GameVariant } from '../../models/enums';
import {
  BoardCellDto, FlipResultDto, GameState, GameStateDto, MoveResultDto
} from '../../models/game-state.model';
import { SignalrService } from './signalr.service';

@Injectable({ providedIn: 'root' })
export class GameStateService implements OnDestroy {
  private _state$ = new BehaviorSubject<GameState | null>(null);
  private subs = new Subscription();

  state$    = this._state$.asObservable();
  board$    = this._state$.pipe(map(s => s?.board ?? null));
  isMyTurn$ = this._state$.pipe(map(s => s?.isMyTurn ?? false));

  get currentState(): GameState | null { return this._state$.value; }

  constructor(private signalr: SignalrService) {
    this.subs.add(this.signalr.onGameStart$.subscribe(dto => this.applyGameState(dto)));
    this.subs.add(this.signalr.onGameStateSync$.subscribe(dto => this.applyGameState(dto)));
    this.subs.add(this.signalr.onCardFlipped$.subscribe(dto => this.applyFlip(dto)));
    this.subs.add(this.signalr.onPieceMoved$.subscribe(dto => this.applyMove(dto)));
    this.subs.add(this.signalr.onGameOver$.subscribe(() => {
      const state = this._state$.value;
      if (state && state.status !== GameStatus.Finished)
        this._state$.next({ ...state, status: GameStatus.Finished });
    }));
  }

  ngOnDestroy(): void { this.subs.unsubscribe(); }

  // ── 套用後端狀態 ─────────────────────────────────────────

  private applyGameState(dto: GameStateDto): void {
    const myId = this.signalr.connectionId!;
    const myPlayer = dto.players.find(p => p.connectionId === myId);
    const myColor = myPlayer?.color ? (myPlayer.color as PieceColor) : null;

    const board = this.buildBoard(dto.board, dto.variant);

    this._state$.next({
      roomId: dto.roomId,
      venueId: dto.venueId,
      variant: dto.variant,
      inCheck: dto.inCheck,
      legalMoves: dto.legalMoves ?? [],
      lastMove: dto.lastMove,
      moveList: dto.moveList ?? [],
      tournamentId: dto.tournamentId ?? null,
      isSpectator: !myPlayer,
      status: dto.status as GameStatus,
      currentTurnConnectionId: dto.currentTurnConnectionId,
      board,
      players: dto.players.map(p => ({
        connectionId: p.connectionId,
        color: p.color ? (p.color as PieceColor) : null,
        characterId: p.characterId,
        isAi: p.isAi,
        aiDifficulty: p.aiDifficulty,
        isMain: p.isMain ?? false,
      })),
      myConnectionId: myId,
      myColor,
      isMyTurn: dto.currentTurnConnectionId === myId,
      turnLimitSeconds: dto.turnLimitSeconds ?? null,
    });
  }

  private applyFlip(dto: FlipResultDto): void {
    const state = this._state$.value;
    if (!state) return;

    const newBoard = state.board.map(row => row.map(cell => ({ ...cell })));
    newBoard[dto.row][dto.col] = {
      row: dto.row,
      col: dto.col,
      isEmpty: false,
      isFaceDown: false,
      pieceType: dto.pieceType as PieceType,
      pieceColor: dto.pieceColor as PieceColor,
    };

    // 第一次翻牌決定顏色：翻牌者取得該棋子的顏色，另一方為相反色
    const myId = state.myConnectionId;
    let players = state.players;
    if (players.every(p => p.color === null)) {
      const flipped = dto.pieceColor as PieceColor;
      const other = flipped === PieceColor.Red ? PieceColor.Black : PieceColor.Red;
      players = players.map(p => ({
        ...p,
        color: p.connectionId === state.currentTurnConnectionId ? flipped : other,
      }));
    }
    const myColor = players.find(p => p.connectionId === myId)?.color ?? null;

    this._state$.next({
      ...state,
      board: newBoard,
      players,
      myColor,
      currentTurnConnectionId: dto.nextTurnConnectionId,
      isMyTurn: dto.nextTurnConnectionId === myId,
      status: dto.winnerId ? GameStatus.Finished : state.status,
    });
  }

  private applyMove(dto: MoveResultDto): void {
    const state = this._state$.value;
    if (!state) return;

    const newBoard = state.board.map(row => row.map(cell => ({ ...cell })));
    const moving = { ...newBoard[dto.fromRow][dto.fromCol] };
    // 來源格已空：大絕招演出期間重連／進場拿到的盤面已含這一步，不可再搬一次
    if (!moving.isEmpty) {
      newBoard[dto.toRow][dto.toCol] = { ...moving, row: dto.toRow, col: dto.toCol };
      newBoard[dto.fromRow][dto.fromCol] = {
        row: dto.fromRow, col: dto.fromCol,
        isEmpty: true, isFaceDown: false,
        pieceType: null, pieceColor: null,
      };
    }

    const myId = state.myConnectionId;
    this._state$.next({
      ...state,
      board: newBoard,
      inCheck: dto.inCheck,
      legalMoves: dto.legalMoves ?? [],
      lastMove: { fromRow: dto.fromRow, fromCol: dto.fromCol, toRow: dto.toRow, toCol: dto.toCol },
      // 來源格已空表示盤面已含這一步（同上），記譜也不重複加
      moveList: dto.notation && !state.board[dto.fromRow][dto.fromCol].isEmpty ? [...state.moveList, dto.notation] : state.moveList,
      currentTurnConnectionId: dto.nextTurnConnectionId,
      isMyTurn: dto.nextTurnConnectionId === myId,
      status: dto.winnerId ? GameStatus.Finished : state.status,
    });
  }

  // ── 工具 ─────────────────────────────────────────────────

  private buildBoard(cells: BoardCellDto[], variant: GameVariant): BoardCell[][] {
    const [rows, cols] = variant === 'Xiangqi' ? [10, 9] : [4, 8];
    const board: BoardCell[][] = Array.from({ length: rows }, () => new Array(cols));
    for (const c of cells) {
      board[c.row][c.col] = {
        row: c.row,
        col: c.col,
        isEmpty: c.isEmpty,
        isFaceDown: c.isFaceDown,
        pieceType: c.pieceType ? (c.pieceType as PieceType) : null,
        pieceColor: c.pieceColor ? (c.pieceColor as PieceColor) : null,
      };
    }
    return board;
  }
}
