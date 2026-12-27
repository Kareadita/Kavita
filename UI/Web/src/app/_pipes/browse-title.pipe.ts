import {Pipe, PipeTransform} from '@angular/core';
import {translate} from "@jsverse/transloco";
import {ChapterFieldKey} from '../_models/metadata/v3/chapter-field-key';
import {SeriesFieldKey} from '../_models/metadata/v3/series-field-key';

/**
 * Responsible for taking a filter field key and value (as a string) and translating into a "Browse X" heading for the All Series and Books & Issues pages.
 * Empty for a field that nothing in the app links to
 * Example: Genre & "Action" -> Browse Action
 * Example: Artist & "Joe Shmo" -> Browse Joe Shmo Works
 */
@Pipe({
  name: 'browseTitle'
})
export class BrowseTitlePipe implements PipeTransform {

  transform(field: string, value: string): string {
    switch (field) {
      case SeriesFieldKey.PublicationStatus:
        return translate('browse-title-pipe.publication-status', {value});
      case SeriesFieldKey.AgeRating:
        return translate('browse-title-pipe.age-rating', {value});
      case SeriesFieldKey.UserRating:
        return translate('browse-title-pipe.user-rating', {value});
      case SeriesFieldKey.Tags:
      case ChapterFieldKey.Tags:
        return translate('browse-title-pipe.tag', {value});
      case SeriesFieldKey.Translators:
        return translate('browse-title-pipe.translator', {value});
      case SeriesFieldKey.Characters:
        return translate('browse-title-pipe.character', {value});
      case SeriesFieldKey.Publisher:
        return translate('browse-title-pipe.publisher', {value});
      case SeriesFieldKey.Editor:
        return translate('browse-title-pipe.editor', {value});
      case SeriesFieldKey.CoverArtist:
        return translate('browse-title-pipe.artist', {value});
      case SeriesFieldKey.Letterer:
        return translate('browse-title-pipe.letterer', {value});
      case SeriesFieldKey.Colorist:
        return translate('browse-title-pipe.colorist', {value});
      case SeriesFieldKey.Inker:
        return translate('browse-title-pipe.inker', {value});
      case SeriesFieldKey.Penciller:
        return translate('browse-title-pipe.penciller', {value});
      case SeriesFieldKey.Writers:
        return translate('browse-title-pipe.writer', {value});
      case SeriesFieldKey.Genres:
      case ChapterFieldKey.Genres:
        return translate('browse-title-pipe.genre', {value});
      case SeriesFieldKey.Libraries:
        return translate('browse-title-pipe.library', {value});
      case SeriesFieldKey.Formats:
        return translate('browse-title-pipe.format', {value});
      case SeriesFieldKey.ReleaseYear:
        return translate('browse-title-pipe.release-year', {value});
      case SeriesFieldKey.Imprint:
        return translate('browse-title-pipe.imprint', {value});
      case SeriesFieldKey.Team:
        return translate('browse-title-pipe.team', {value});
      case SeriesFieldKey.Location:
        return translate('browse-title-pipe.location', {value});
      default:
        return '';
    }
  }

}
