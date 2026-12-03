import { NgModule } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { SharedModule } from '../../shared/shared.module';
import { GameBoardComponent } from './components/game-board/game-board.component';
import { ChessCellComponent } from './components/chess-cell/chess-cell.component';
import { GameInfoComponent } from './components/game-info/game-info.component';
import { PlayerPanelComponent } from './components/player-panel/player-panel.component';
import { XiangqiBoardComponent } from './components/xiangqi-board/xiangqi-board.component';
import { MoveListComponent } from './components/move-list/move-list.component';

@NgModule({
  declarations: [GameBoardComponent, ChessCellComponent, GameInfoComponent, PlayerPanelComponent, XiangqiBoardComponent, MoveListComponent],
  imports: [
    CommonModule,
    SharedModule,
    RouterModule.forChild([{
      path: '',
      component: GameBoardComponent,
      canDeactivate: [(board: GameBoardComponent) => board.confirmLeave()],
    }]),
  ],
})
export class GameModule {}
