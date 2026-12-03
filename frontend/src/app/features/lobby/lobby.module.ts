import { NgModule } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { SharedModule } from '../../shared/shared.module';
import { LobbyComponent } from './components/lobby/lobby.component';

@NgModule({
  declarations: [LobbyComponent],
  imports: [
    CommonModule,
    FormsModule,
    SharedModule,
    RouterModule.forChild([
      { path: '', component: LobbyComponent },                  // 場地總覽
      { path: 'venue/:venueId', component: LobbyComponent },    // 單一場地的玩家設定（另開視窗）
    ]),
  ],
})
export class LobbyModule {}
