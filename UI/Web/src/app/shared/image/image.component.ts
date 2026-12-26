import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  input,
  linkedSignal,
  model,
  OnInit,
  output,
  Renderer2,
  RendererStyleFlags2,
  viewChild
} from '@angular/core';
import {takeUntilDestroyed} from "@angular/core/rxjs-interop";
import {ImageService} from "../../_services/image.service";
import {EVENTS, MessageHubService} from "../../_services/message-hub.service";
import {CoverUpdateEvent} from "../../_models/events/cover-update-event";

/**
 * This is used for images with placeholder fallback.
 */
@Component({
    selector: 'app-image',
    imports: [],
    templateUrl: './image.component.html',
    styleUrls: ['./image.component.scss'],
    changeDetection: ChangeDetectionStrategy.OnPush
})
export class ImageComponent implements OnInit {

  private readonly destroyRef = inject(DestroyRef);
  protected readonly imageService = inject(ImageService);
  private readonly renderer = inject(Renderer2);
  private readonly hubService = inject(MessageHubService);

  /**
   * Source url to load image
   */
  readonly imageUrl = model.required<string>();
  /**
   * Width of the image. If not defined, will not be applied
   */
  readonly width = input('');
  /**
   * Height of the image. If not defined, will not be applied
   */
  readonly height = input('');
  /**
   * If the image component should respond to cover updates
   */
  readonly processEvents = input(true);
  /**
   * Note: Parent component must use ViewEncapsulation.None
   */
  readonly classes = input('');
  /**
   * A collection of styles to apply. This is useful if the parent component doesn't want to use no view encapsulation
   */
  readonly styles = input<{[key: string]: string}>({});
  readonly errorImage = input(this.imageService.errorImage);
  /**
   * If the image load fails, instead of showing an error image, hide the image (visibility)
   */
  readonly hideOnError = input(false);
  /**
   * Sets the object-fit property of the image. Default is 'fill'.
   */
  readonly objectFit = input<'fill' | 'contain' | 'cover' | 'none' | 'scale-down'>('fill');

  readonly imgElem = viewChild.required<ElementRef<HTMLImageElement>>('img');
  /**
   * Outputs when the image failed to load
   */
  readonly errorLoad = output<string>();

  /**
   * Set when the image failed to load; reset whenever the url changes
   */
  protected readonly hasErrored = linkedSignal({source: this.imageUrl, computation: () => false});
  /**
   * Set once the image has loaded; reset whenever the url changes so the new image fades in
   */
  protected readonly loaded = linkedSignal({source: this.imageUrl, computation: () => false});
  protected readonly src = computed(() => this.hasErrored() ? this.errorImage() : this.imageUrl());

  constructor() {
    effect(() => {
      const elem = this.imgElem().nativeElement;
      const width = this.width();
      const height = this.height();
      const styles = this.styles();
      const classes = this.classes();

      if (width !== '') {
        this.renderer.setStyle(elem, 'width', width);
      }

      if (height !== '') {
        this.renderer.setStyle(elem, 'height', height);
      }

      const styleKeys = Object.keys(styles);
      if (styleKeys.length !== 0) {
        styleKeys.forEach(key => {
          this.renderer.setStyle(elem, key, styles[key], RendererStyleFlags2.Important);
        });
      }

      if (classes !== '') {
        const classTokens = classes.split(' ');
        classTokens.forEach(cls => this.renderer.addClass(elem, cls));
      }
    });
  }

  ngOnInit() {
    this.hubService.messages$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(res => {
      if (!this.processEvents()) return;
      if (res.event === EVENTS.CoverUpdate) {
        const updateEvent = res.payload as CoverUpdateEvent;
        const url = this.imageUrl();
        if (url === undefined || url === null || url === '') return;
        const entityType = this.imageService.getEntityTypeFromUrl(url);
        if (entityType === updateEvent.entityType) {
          const tokens = url.split('?')[1].split('&');

          //...seriesId=123&random=
          let id = tokens[0].replace(entityType + 'Id=', '');
          if (id.includes('&')) {
            id = id.split('&')[0];
          }
          if (id === (updateEvent.id + '')) {
            this.imageUrl.set(this.imageService.randomize(url));
          }
        }
      }
    });
  }

  protected onLoad() {
    if (this.hasErrored()) return;
    this.loaded.set(true);
  }

  protected onError() {
    // Don't loop on error url failing
    if (this.hasErrored()) return;

    this.hasErrored.set(true);
    this.errorLoad.emit(this.imageUrl());
  }

}
