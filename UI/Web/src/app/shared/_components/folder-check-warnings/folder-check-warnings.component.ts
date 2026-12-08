import {ChangeDetectionStrategy, Component, computed, input, output} from '@angular/core';
import {TranslocoDirective} from '@jsverse/transloco';
import {FolderCheck} from '../../../_models/library/folder-check';
import {FileTypeGroup} from '../../../_models/library/file-type-group.enum';
import {FileTypeGroupPipe} from '../../../_pipes/file-type-group.pipe';
import {WikiLink} from '../../../_models/wiki';
import {folderWarnings} from '../../../_helpers/folder-warnings';

@Component({
  selector: 'app-folder-check-warnings',
  imports: [TranslocoDirective, FileTypeGroupPipe],
  templateUrl: './folder-check-warnings.component.html',
  styleUrl: './folder-check-warnings.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FolderCheckWarningsComponent {
  readonly check = input.required<FolderCheck>();
  readonly readTypes = input.required<FileTypeGroup[]>();
  readonly isDocker = input<boolean>(false);

  readonly fileTypes = output<void>();
  readonly excludePatterns = output<void>();
  readonly libraryType = output<void>();

  protected readonly warnings = computed(() => folderWarnings(this.check(), this.readTypes()));

  protected readonly WikiLink = WikiLink;
}
