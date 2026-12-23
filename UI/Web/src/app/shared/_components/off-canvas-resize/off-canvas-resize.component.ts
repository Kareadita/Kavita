import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  Injector,
  input,
  OnInit,
  runInInjectionContext,
  signal,
  WritableSignal
} from '@angular/core';
import {DOCUMENT} from "@angular/common";
import {filter, fromEvent, merge, tap} from "rxjs";
import {takeUntilDestroyed} from "@angular/core/rxjs-interop";
import {TranslocoDirective} from "@jsverse/transloco";
import {isMobileChromium} from "../../../_helpers/browser";
import {persistedSignal} from "../../../_helpers/persisted-signal";

interface Dimensions {
  width: number;
  height: number;
}

export enum ResizeMode {
  Width = 'width',
  Height = 'height',
}

/** The local storage key each drawer keeps its size under */
export enum DrawerSizeKey {
  Annotations = 'kavita--drawer-size--annotations',
  DownloadQueue = 'kavita--drawer-size--download-queue',
  EditAnnotation = 'kavita--drawer-size--edit-annotation',
  Filter = 'kavita--drawer-size--filter',
  KavitaPlus = 'kavita--drawer-size--kavita-plus',
  SeriesPreview = 'kavita--drawer-size--series-preview',
  SmartCollection = 'kavita--drawer-size--smart-collection',
}

const keyboardStep = 40;

@Component({
  selector: 'app-off-canvas-resize',
  imports: [TranslocoDirective],
  templateUrl: './off-canvas-resize.component.html',
  styleUrl: './off-canvas-resize.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class OffCanvasResizeComponent implements OnInit {

  private readonly document = inject(DOCUMENT);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  private readonly el = inject<ElementRef<HTMLElement>>(ElementRef);

  /**
   * Minimum height of the canvas element in viewport
   */
  minHeight = input<number>(20);
  /**
   * Maximum height of the canvas element in viewport
   */
  maxHeight = input<number>(90);
  /**
   * Minimum width of the canvas element in viewport
   */
  minWidth = input<number>(20);
  /**
   * Maximum width of the canvas element in viewport
   */
  maxWidth = input<number>(90);

  /**
   * Set userSelect to none on drag start
   */
  interruptSelection = input(true);
  /**
   * If true, cancels mouse events
   */
  cancelEvents = input(true);
  /**
   * If we should resize height or width
   */
  resizeMode = input.required<ResizeMode>();
  /**
   * The positions you've opened the canvas at
   */
  canvasPosition = input.required<"start" | "end" | "top" | "bottom">();
  /**
   * Where the size the user picked is kept, so the canvas opens at it next time
   */
  sizeKey = input.required<DrawerSizeKey>();
  /**
   * Size in px until the user picks one. Empty keeps the canvas's own size
   */
  defaultSize = input<number>();

  /** The size now in px, which a small window can hold below the one the user picked */
  protected size = signal<number | undefined>(undefined);
  protected readonly minSize = computed(() => this.resizeMode() === ResizeMode.Width ? this.minWidth() : this.minHeight());
  protected readonly maxSize = computed(() => this.resizeMode() === ResizeMode.Width ? this.maxWidth() : this.maxHeight());
  private pickedSize!: WritableSignal<number | undefined>;

  signMul = computed(() => this.canvasPosition() === 'top' || this.canvasPosition() === 'start' ? -1 : 1);

  dragIndicatorClass = computed(() => this.resizeMode() === ResizeMode.Height  ? 'drag-indicator-horizontal' : 'drag-indicator-vertical');


  canvasElement!: HTMLElement;

  isDragging = false;
  private hasMoved = false;
  startDimensionsElement: Dimensions = {height: 0, width: 0};
  startDimensionsClient: Dimensions = {height: 0, width: 0};

  startDrag(event: MouseEvent | TouchEvent): void {
    if (this.cancelEvents()) {
      event.preventDefault();
    }


    this.isDragging = true;
    this.hasMoved = false;
    this.startDimensionsClient = this.getClientDimensions(event);
    this.startDimensionsElement = this.getElementDimensions();

    if (this.interruptSelection()) {
      document.body.style.userSelect = 'none';
    }
  }

  ngOnInit(): void {
    this.canvasElement = this.el.nativeElement.closest<HTMLElement>('.offcanvas')!;

    this.pickedSize = runInInjectionContext(this.injector, () => persistedSignal<number | undefined>(this.sizeKey(), undefined));
    const size = this.pickedSize() ?? this.defaultSize();
    if (size !== undefined) {
      this.setSize(size);
    }

    const mouseMove$ = fromEvent<MouseEvent>(this.document, 'mousemove');
    const touchMove$ = fromEvent<TouchEvent>(this.document, 'touchmove');

    merge(mouseMove$, touchMove$).pipe(
      takeUntilDestroyed(this.destroyRef),
      filter(() => this.isDragging),
      tap(event => {
        if (this.cancelEvents()) {
          event.preventDefault();
        }
      }),
      tap(event => {
        const client = this.getClientDimensions(event);
        const mode = this.resizeMode();
        const delta = this.startDimensionsClient[mode] - client[mode];
        this.setSize(this.startDimensionsElement[mode] + this.signMul() * delta);
        this.hasMoved = true;
      }),
    ).subscribe();

    const mouseUp$ = fromEvent(this.document, 'mouseup');
    const touchEnd$ = fromEvent<TouchEvent>(this.document, 'touchend');

    // Additional events for mobile Chromium workaround
    const additionalEvents$ = isMobileChromium() ? [
      fromEvent<TouchEvent>(this.document, 'touchcancel'),
      fromEvent<PointerEvent>(this.document, 'pointerup')
    ] : [];

    merge(mouseUp$, touchEnd$, ...additionalEvents$).pipe(
      takeUntilDestroyed(this.destroyRef),
      filter(() => this.isDragging),
      tap(() => {
        this.isDragging = false;
        if (this.interruptSelection()) {
          document.body.style.userSelect = '';
        }
        if (this.hasMoved) {
          this.pickedSize.set(this.size());
        }
      })
    ).subscribe();

    const mouseDown$ = fromEvent<MouseEvent>(this.el.nativeElement, 'mousedown');
    const touchStart$ = fromEvent<TouchEvent>(this.el.nativeElement, 'touchstart');

    merge(mouseDown$, touchStart$).pipe(
      takeUntilDestroyed(this.destroyRef),
      tap(event => this.startDrag(event)),
    ).subscribe();
  }

  protected resizeByKey(event: KeyboardEvent) {
    const [growKey, shrinkKey] = this.resizeMode() === ResizeMode.Width ? ['ArrowLeft', 'ArrowRight'] : ['ArrowUp', 'ArrowDown'];
    if (event.key !== growKey && event.key !== shrinkKey) return;

    event.preventDefault();
    const step = event.key === growKey ? keyboardStep : -keyboardStep;
    this.setSize(this.getElementDimensions()[this.resizeMode()] + this.signMul() * step);
    this.pickedSize.set(this.size());
  }

  private setSize(size: number) {
    const clamped = Math.round(Math.min(Math.max(size, this.minSize()), this.maxSize()));
    this.size.set(clamped);
    this.canvasElement.style.setProperty(this.resizeMode(), `${clamped}px`, "important");
  }

  private getClientDimensions(event: MouseEvent | TouchEvent): Dimensions {
    return {
      height: event instanceof MouseEvent ? event.clientY : event.touches[0].clientY,
      width: event instanceof MouseEvent ? event.clientX : event.touches[0].clientX,
    }
  }

  private getElementDimensions(): Dimensions {
    return {
      height: this.canvasElement.offsetHeight,
      width: this.canvasElement.offsetWidth,
    }
  }

  protected readonly ResizeMode = ResizeMode;
}
