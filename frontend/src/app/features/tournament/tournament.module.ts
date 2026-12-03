import { NgModule } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { SharedModule } from '../../shared/shared.module';
import { TournamentSetupComponent } from './tournament-setup.component';
import { TournamentBracketComponent } from './tournament-bracket.component';

@NgModule({
  declarations: [TournamentSetupComponent, TournamentBracketComponent],
  imports: [
    CommonModule,
    FormsModule,
    SharedModule,
    RouterModule.forChild([
      { path: '', component: TournamentSetupComponent },        // 賽事設定：真人／AI、人物
      { path: ':id', component: TournamentBracketComponent },   // 晉級對戰表
    ]),
  ],
})
export class TournamentModule {}
