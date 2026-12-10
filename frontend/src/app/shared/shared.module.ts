import { NgModule } from '@angular/core';
import { CommonModule } from '@angular/common';
import { AvatarComponent } from './avatar/avatar.component';
import { SoundToggleComponent } from './sound-toggle/sound-toggle.component';
import { MusicToggleComponent } from './music-toggle/music-toggle.component';
import { CharacterConfirmComponent } from './character-confirm/character-confirm.component';

@NgModule({
  declarations: [AvatarComponent, SoundToggleComponent, MusicToggleComponent, CharacterConfirmComponent],
  imports: [CommonModule],
  exports: [AvatarComponent, SoundToggleComponent, MusicToggleComponent, CharacterConfirmComponent],
})
export class SharedModule {}
