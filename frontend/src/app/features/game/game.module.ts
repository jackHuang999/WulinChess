import { NgModule } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { SharedModule } from '../../shared/shared.module';
import { GameBoardComponent } from './components/game-board/game-board.component';
import { ChessCellComponent } from './components/chess-cell/chess-cell.component';
import { GameInfoComponent } from './components/game-info/game-info.component';
import { PlayerPanelComponent } from './components/player-panel/player-panel.component';

@NgModule({
  declarations: [GameBoardComponent, ChessCellComponent, GameInfoComponent, PlayerPanelComponent],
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
