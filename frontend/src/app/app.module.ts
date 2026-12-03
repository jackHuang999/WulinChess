import { NgModule, provideZoneChangeDetection } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { BrowserModule } from '@angular/platform-browser';

import { AppRoutingModule } from './app-routing.module';
import { AppComponent } from './app.component';
import { ConfirmDialogComponent } from './core/components/confirm-dialog.component';

@NgModule({
  declarations: [
    AppComponent,
    ConfirmDialogComponent
  ],
  imports: [
    BrowserModule,
    AppRoutingModule
  ],
  // Angular 21 預設為 zoneless；元件依賴 setTimeout 等非同步事件自動更新畫面，故沿用 zone.js
  providers: [provideZoneChangeDetection(), provideHttpClient()],
  bootstrap: [AppComponent]
})
export class AppModule { }
