import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  OnInit,
  signal,
  viewChild
} from '@angular/core';
import {NgbActiveModal, NgbHighlight, NgbTypeahead} from '@ng-bootstrap/ng-bootstrap';
import {
  catchError,
  debounceTime,
  distinctUntilChanged,
  EMPTY,
  filter,
  map,
  merge,
  Observable,
  OperatorFunction,
  Subject,
  switchMap,
  tap
} from 'rxjs';
import {takeUntilDestroyed, toObservable, toSignal} from '@angular/core/rxjs-interop';
import {LibraryService} from '../../../_services/library.service';
import {ServerService} from '../../../_services/server.service';
import {NgClass} from '@angular/common';
import {FormControl, ReactiveFormsModule} from '@angular/forms';
import {TranslocoDirective} from "@jsverse/transloco";
import {WikiLink} from "../../../_models/wiki";
import {DirectoryDto} from "../../../_models/system/directory-dto";
import {FormFieldDirective} from "../../../_directives/form-field.directive";


export interface DirectoryPickerResult {
  success: boolean;
  folderPath: string;
}

@Component({
    selector: 'app-directory-picker-modal',
    templateUrl: './directory-picker-modal.component.html',
    styleUrls: ['./directory-picker-modal.component.scss'],
    changeDetection: ChangeDetectionStrategy.OnPush,
    imports: [ReactiveFormsModule, NgbTypeahead, NgbHighlight, NgClass, TranslocoDirective, FormFieldDirective]
})
export class DirectoryPickerModalComponent implements OnInit {
  protected readonly modal = inject(NgbActiveModal);
  private readonly libraryService = inject(LibraryService);
  private readonly serverService = inject(ServerService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly isWindowsServer = toSignal(this.serverService.getServerInfo().pipe(map(info => info.isWindows)), {initialValue: false});

  startingFolder = input<string>('');
  /** Url to give more information about selecting directories. Passing nothing will suppress. */
  helpUrl = input<string>(WikiLink.Library);
  protected readonly instance = viewChild<NgbTypeahead>('instance');


  folders = signal<DirectoryDto[]>([]);
  protected route = signal<RouteItem[]>([]);
  protected readonly routeEnd = computed(() => this.route().at(-1));

  pathControl = new FormControl('', {nonNullable: true});
  focus$ = new Subject<string>();
  click$ = new Subject<string>();
  private readonly load$ = new Subject<{path: string; typed: boolean}>();
  /**
   * The folder whose children are listed, offered first so a drive root like M:\ can be picked too
   */
  private readonly loadedPath = signal('');
  private readonly folderPaths$ = toObservable(computed(() => {
    const children = this.folders().map(f => f.fullPath);
    const loaded = this.loadedPath();
    return loaded === '' ? children : [loaded, ...children];
  }));

  search: OperatorFunction<string, readonly string[]> = (text$: Observable<string>) => {
    const clicksWithClosedPopup$ = this.click$.pipe(filter(() => !this.instance()!.isPopupOpen()));
    return merge(text$, this.focus$, clicksWithClosedPopup$).pipe(switchMap(() => this.folderPaths$));
  }

  ngOnInit(): void {
    this.load$.pipe(
      switchMap(({path, typed}) => this.libraryService.listDirectories(path).pipe(
        tap(folders => {
          this.folders.set(folders);
          this.loadedPath.set(path);
        }),
        catchError(() => {
          const loaded = this.loadedPath();
          this.route.set(this.routeFor(loaded));
          if (!typed) {
            this.pathControl.setValue(loaded, {emitEvent: false});
          }
          this.folders.update(current => current.map(f => f.fullPath === path ? {...f, disabled: true} : f));
          return EMPTY;
        }))),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe();

    this.pathControl.valueChanges.pipe(
      debounceTime(300),
      distinctUntilChanged(),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe(path => {
      this.route.set(this.routeFor(path));
      this.load$.next({path, typed: true});
    });

    const start = this.startingFolder();
    this.route.set(this.routeFor(start));
    this.pathControl.setValue(start, {emitEvent: false});
    this.loadChildren(start);
  }

  selectNode(folder: DirectoryDto) {
    if (folder.disabled) return;
    this.route.update(route => [...route, {name: folder.name, fullPath: folder.fullPath}]);
    this.openFolder(folder.fullPath);
  }

  goBack() {
    this.route.update(route => route.slice(0, -1));
    this.openFolder(this.routeEnd()?.fullPath ?? '');
  }

  loadChildren(path: string) {
    this.load$.next({path, typed: false});
  }

  select() {
    this.modal.close({success: true, folderPath: this.pathControl.value});
  }

  // ngbTypeahead marks Enter as handled when it picks a highlighted suggestion, and may run after this listener
  protected selectTypedPath(event: Event) {
    setTimeout(() => {
      if (event.defaultPrevented || !this.pathControl.value.trim()) return;
      this.select();
    });
  }

  close() {
    this.modal.close({success: false, folderPath: undefined});
  }

  navigateTo(index: number) {
    this.route.update(route => route.slice(0, index + 1));
    this.openFolder(this.routeEnd()?.fullPath ?? '');
  }

  private openFolder(path: string) {
    this.pathControl.setValue(path, {emitEvent: false});
    this.loadChildren(path);
  }

  /**
   * One entry per folder in a typed path, each holding the path up to that folder: "G:/Books/Manga" gives
   * "G:/", "G:/Books" and "G:/Books/Manga"
   */
  private routeFor(path: string): RouteItem[] {
    return [...path.matchAll(/[^\\/]+/g)].map((segment, i) => {
      const end = segment.index + segment[0].length;
      // A drive needs its separator, on Windows "G:" alone means the current folder on G
      return {name: segment[0], fullPath: path.slice(0, i === 0 ? end + 1 : end)};
    });
  }
}

interface RouteItem {
  name: string;
  fullPath: string;
}
