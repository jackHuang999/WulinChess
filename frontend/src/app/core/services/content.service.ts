import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, of, shareReplay } from 'rxjs';
import { CharacterInfo, VenueInfo, WuxiaContent } from '../../models/content.model';
import { TournamentStories } from '../../models/tournament.model';

/** 人物與場地清單（由後端 Content/wuxia.json 提供，只載入一次）。 */
@Injectable({ providedIn: 'root' })
export class ContentService {
  private http = inject(HttpClient);

  readonly content$: Observable<WuxiaContent> =
    this.http.get<WuxiaContent>('/api/content').pipe(shareReplay(1));

  /** 爭霸賽各人物的內心小劇場文本；載入失敗就當作沒有。 */
  readonly stories$: Observable<TournamentStories> =
    this.http.get<TournamentStories>('/api/tournament-stories').pipe(catchError(() => of({} as TournamentStories)), shareReplay(1));

  static findCharacter(content: WuxiaContent | null, id: string | null | undefined): CharacterInfo | null {
    return content?.characters.find(c => c.id === id) ?? null;
  }

  static findVenue(content: WuxiaContent | null, id: string | null | undefined): VenueInfo | null {
    return content?.venues.find(v => v.id === id) ?? null;
  }
}
