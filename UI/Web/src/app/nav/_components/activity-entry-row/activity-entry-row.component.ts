import {ChangeDetectionStrategy, Component, computed, inject, input, output, signal} from '@angular/core';
import {Router} from '@angular/router';
import {translate, TranslocoDirective} from '@jsverse/transloco';
import {ToastrService} from '@openng/ngx-toastr';
import {Observable} from 'rxjs';
import {ActivityEntry} from '../../../_models/activity/activity-entry';
import {MessageEventPriority} from '../../../_models/events/core/message-event-priority';
import {MessageEventCode} from '../../../_models/events/core/message-event-code';
import {EventAction} from '../../../_models/events/event-action';
import {EVENTS} from '../../../_services/message-hub.service';
import {LibraryService} from '../../../_services/library.service';
import {SeriesService} from '../../../_services/series.service';
import {UtcToLocalTimePipe} from '../../../_pipes/utc-to-local-time.pipe';
import {VersionService} from '../../../_services/version.service';
import {ConfirmService} from '../../../shared/confirm.service';
import {ConfirmConfig} from '../../../shared/confirm-dialog/_models/confirm-config';
import {UpdateVersionEvent} from '../../../_models/events/update-version-event';
import {DebugExportReadyEvent} from '../../../_models/events/debug-export-ready-event';
import {DownloadService} from '../../../shared/_services/download.service';
import {SettingsTabId} from '../../../sidenav/preference-nav/preference-nav.component';
import {Tabs} from '../../../_models/tabs';
import {EventMessagePipe} from '../../../_pipes/event-message.pipe';
import {EventTitlePipe} from '../../../_pipes/event-title.pipe';
import {EventActionPipe} from '../../../_pipes/event-action.pipe';
import {ActivityAgePipe} from '../../../_pipes/activity-age.pipe';

const SeriesCodes: (MessageEventCode | null)[] = [
  MessageEventCode.FilesOutsideFolder,
  MessageEventCode.ScanSeriesNoRoot,
  MessageEventCode.ScanSeriesNotNested,
  MessageEventCode.ScanSeriesNoFiles,
  MessageEventCode.ScanSeriesFolderMissing,
  MessageEventCode.ScanNoWork,
  MessageEventCode.DbWriteFailed,
  MessageEventCode.SeriesUpdateFailed,
  MessageEventCode.WordCountFailed,
];

@Component({
  selector: 'app-activity-entry-row',
  templateUrl: './activity-entry-row.component.html',
  styleUrl: './activity-entry-row.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoDirective, EventActionPipe, ActivityAgePipe]
})
export class ActivityEntryRowComponent {
  private readonly router = inject(Router);
  private readonly libraryService = inject(LibraryService);
  private readonly seriesService = inject(SeriesService);
  private readonly versionService = inject(VersionService);
  private readonly confirmService = inject(ConfirmService);
  private readonly toastr = inject(ToastrService);
  private readonly downloadService = inject(DownloadService);
  private readonly eventMessagePipe = new EventMessagePipe();
  private readonly eventTitlePipe = new EventTitlePipe();
  private readonly utcToLocalTimePipe = new UtcToLocalTimePipe();

  readonly entry = input.required<ActivityEntry>();
  readonly now = input.required<number>();
  readonly libraryNames = input<Record<number, string>>();
  readonly pinned = input(false);
  readonly dismissed = output<string>();
  readonly navigated = output<void>();

  protected expanded = signal(false);

  protected readonly label = computed(() => {
    const entry = this.entry();
    if (entry.scheduleLost) return this.lostScanLabel(entry);

    return entry.code
      ? this.eventMessagePipe.transform(entry, 'label')
      : this.eventTitlePipe.transform(entry, false, this.libraryNames());
  });

  protected readonly description = computed(() => {
    const entry = this.entry();
    if (entry.scheduleLost) {
      return translate('events-widget.schedule-lost-label', {time: this.utcToLocalTimePipe.transform(entry.scheduledForUtc, 'shortTime')});
    }
    if (entry.code) return this.eventMessagePipe.transform(entry, 'description');

    switch (entry.name) {
      case EVENTS.ExternalMatchRateLimitError:
        return translate('events-widget.rate-limit-description', {count: entry.count});
      case EVENTS.UpdateAvailable:
      case EVENTS.ScrobblingKeyExpired:
      case EVENTS.ScrobbleSyncCompleted:
        return '';
      default:
        return entry.subTitle;
    }
  });

  protected readonly tone = computed(() => {
    switch (this.entry().priority) {
      case MessageEventPriority.Error: return 'error';
      case MessageEventPriority.Action: return 'action';
      case MessageEventPriority.Info: return 'info';
      default: return '';
    }
  });

  protected readonly isUpdate = computed(() => this.entry().name === EVENTS.UpdateAvailable);
  protected readonly pinnedIcon = computed(() => {
    if (this.entry().scheduleLost) return 'fa-clock-rotate-left';
    if (this.isUpdate()) return 'fa-circle-arrow-up';
    if (this.entry().name === EVENTS.ScrobbleSyncCompleted) return 'fa-tower-broadcast';
    return 'fa-key';
  });
  protected readonly expandable = computed(() => this.entry().priority === MessageEventPriority.Error);

  protected readonly actions = computed(() => {
    const entry = this.entry();
    if (entry.scheduleLost) return [EventAction.ScanNow];

    switch (entry.name) {
      case EVENTS.UpdateAvailable: return [EventAction.WhatsNew];
      case EVENTS.ScrobblingKeyExpired: return [EventAction.Reconnect];
      case EVENTS.ScrobbleSyncCompleted: return [EventAction.OpenScrobbleFailures];
      case EVENTS.ExternalMatchRateLimitError: return [EventAction.OpenMatching];
    }

    switch (entry.code) {
      case MessageEventCode.RootFoldersInaccessible:
      case MessageEventCode.RootFoldersEmpty:
      case MessageEventCode.RootFoldersUnreadable:
      case MessageEventCode.UnreadableFolders:
      case MessageEventCode.LibraryScanFailed:
      case MessageEventCode.SeriesRemovalFailed:
        return entry.libraryId !== null ? [EventAction.Rescan] : [];
      case MessageEventCode.ScanSeriesFailed:
        return entry.libraryId !== null && entry.seriesId !== null ? [EventAction.Rescan, EventAction.OpenSeries] : [];
      case MessageEventCode.SeriesCollision:
        return [EventAction.Details];
      case MessageEventCode.DebugExportReady:
        return [EventAction.Download];
    }

    if (SeriesCodes.includes(entry.code) && entry.libraryId !== null && entry.seriesId !== null) {
      return [EventAction.OpenSeries];
    }
    return [];
  });

  protected run(action: EventAction) {
    const entry = this.entry();

    switch (action) {
      case EventAction.WhatsNew:
        this.versionService.showUpdateModal('update-available', {update: entry.body as UpdateVersionEvent}, true);
        break;
      case EventAction.Reconnect:
        this.navigate(['settings'], SettingsTabId.Connections);
        break;
      case EventAction.OpenMatching:
        this.navigate(['settings'], SettingsTabId.MatchedMetadata);
        break;
      case EventAction.OpenScrobbleFailures:
        this.navigate(['settings'], SettingsTabId.MyActivity, {scrobbleTab: Tabs.Failed});
        break;
      case EventAction.OpenSeries:
        this.navigate(['library', entry.libraryId, 'series', entry.seriesId]);
        break;
      case EventAction.Rescan:
        this.rescan(entry);
        break;
      case EventAction.Details:
        this.showDetails();
        break;
      case EventAction.ScanNow:
        this.scanNow();
        break;
      case EventAction.Download:
        this.toastr.info(translate('toasts.debug-export-downloading'));
        this.downloadService.downloadDebugExport((entry.body as DebugExportReadyEvent).exportId);
        break;
    }
  }

  private navigate(commands: unknown[], fragment?: string, queryParams?: Record<string, string>) {
    this.router.navigate(commands, {fragment, queryParams});
    this.navigated.emit();
  }

  private rescan(entry: ActivityEntry) {
    const libraryId = entry.libraryId!;
    const seriesId = entry.seriesId;
    const request: Observable<unknown> = seriesId !== null
      ? this.seriesService.scan(libraryId, seriesId)
      : this.libraryService.scan(libraryId);
    const name = seriesId !== null
      ? (entry.body as Partial<{seriesName: string}> | null)?.seriesName ?? ''
      : this.libraryNames()?.[libraryId] ?? '';

    request.subscribe(() => {
      this.toastr.info(translate('toasts.scan-queued', {name}));
      this.dismissed.emit(entry.id);
    });
  }

  private scanNow() {
    const entry = this.entry();
    const libraryName = this.libraryNameOf(entry);

    let request: Observable<unknown> | null = null;
    let toast = translate('toasts.scan-queued', {name: libraryName});
    switch (entry.code) {
      case MessageEventCode.ScanLibrariesDelayed:
        request = this.libraryService.scanAll();
        toast = translate('toasts.scan-all-queued');
        break;
      case MessageEventCode.ScanLibraryDelayed:
        if (entry.libraryId !== null) request = this.libraryService.scan(entry.libraryId);
        break;
      case MessageEventCode.ScanSeriesDelayed:
        if (entry.libraryId !== null && entry.seriesId !== null) request = this.seriesService.scan(entry.libraryId, entry.seriesId);
        break;
    }

    request?.subscribe(() => {
      this.toastr.info(toast);
      this.dismissed.emit(entry.id);
    });
  }

  private lostScanLabel(entry: ActivityEntry) {
    switch (entry.code) {
      case MessageEventCode.ScanLibrariesDelayed:
        return translate('events-widget.scan-libraries-scheduled');
      case MessageEventCode.ScanSeriesDelayed: {
        const seriesName = (entry.body as Partial<{seriesName: string}> | null)?.seriesName;
        if (seriesName) return translate('events-widget.scan-series-scheduled', {seriesName});
        return translate('events-widget.scan-series-in-library-scheduled', {libraryName: this.libraryNameOf(entry)});
      }
      default:
        return translate('events-widget.scan-scheduled', {libraryName: this.libraryNameOf(entry)});
    }
  }

  private libraryNameOf(entry: ActivityEntry) {
    const fromBody = (entry.body as Partial<{libraryName: string}> | null)?.libraryName;
    return fromBody || (entry.libraryId !== null ? this.libraryNames()?.[entry.libraryId] : undefined) || '';
  }

  /**
   * The series collision SubTitle is an HTML table of the clashing files
   */
  private async showDetails() {
    const config = new ConfirmConfig();
    config.header = this.label();
    config.content = this.entry().subTitle;
    config.buttons = [{text: translate('common.close'), type: 'primary'}];
    await this.confirmService.alert(undefined, config);
  }

}
