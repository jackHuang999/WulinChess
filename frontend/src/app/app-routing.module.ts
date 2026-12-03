import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';

const routes: Routes = [
  { path: '', redirectTo: 'lobby', pathMatch: 'full' },
  {
    path: 'lobby',
    loadChildren: () => import('./features/lobby/lobby.module').then(m => m.LobbyModule),
  },
  {
    path: 'game/:roomId',
    loadChildren: () => import('./features/game/game.module').then(m => m.GameModule),
  },
  {
    path: 'tournament',
    loadChildren: () => import('./features/tournament/tournament.module').then(m => m.TournamentModule),
  },
  {
    path: 'admin',
    loadChildren: () => import('./features/admin/admin.module').then(m => m.AdminModule),
  },
];

@NgModule({
  // 'computed'：離開對局被取消（canDeactivate）時正確還原瀏覽紀錄的位置，避免下一次「上一頁」多退一頁
  imports: [RouterModule.forRoot(routes, { canceledNavigationResolution: 'computed' })],
  exports: [RouterModule],
})
export class AppRoutingModule {}
