import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  input,
  output,
  signal,
  untracked,
  viewChild
} from '@angular/core';
import {DOCUMENT} from '@angular/common';
import {BreakpointService} from '../../../_services/breakpoint.service';
import {isSafari} from "../../../_helpers/browser";
import {
  canScrollInDirection,
  hasOverflow,
  keyDeltaPixels,
  pullDirectionMatches,
  wheelDeltaPixels
} from "./pull-to-load.helpers";

/** How long (ms) the user must be idle at the scroll boundary before scroll-driven progress arms. */
const SCROLL_ARM_DELAY_MS = 100;

/** Resting height of the strip before arming. */
const RESTING_HEIGHT_REM = 1.25;

/** Expanded height when armed on desktop, giving the user a scroll-through region. */
const ARMED_HEIGHT_DESKTOP_REM = 18.75;

/** Expanded height when armed on mobile — shorter drag distance for touch. */
const ARMED_HEIGHT_MOBILE_REM = 9.375;

export const enum PullState {
  Idle,
  Armed,
  Triggered,
}

@Component({
  selector: 'app-pull-to-load',
  imports: [],
  templateUrl: './pull-to-load.component.html',
  styleUrl: './pull-to-load.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PullToLoadComponent {
  /** Which direction the user drags to trigger – "up" places the strip at the bottom of content. */
  readonly direction = input.required<'up' | 'down'>();

  /** Label shown inside the strip (e.g. "Read Next Chapter"). Without one, the arrows sit either side of the bar */
  readonly title = input<string>('');

  /** Scroll container to monitor. Falls back to the document body when omitted. */
  readonly scrollContainer = input<ElementRef | HTMLElement | undefined>(undefined);

  /** Suppresses all tracking when true. */
  readonly disabled = input<boolean>(false);

  /** Fires once when the user completes the scroll-through (trigger sentinel fully visible). */
  readonly triggered = output<void>();

  private readonly document = inject(DOCUMENT);
  private readonly destroyRef = inject(DestroyRef);
  private readonly breakpointService = inject(BreakpointService);
  private readonly container = viewChild.required<ElementRef<HTMLElement>>('container');
  private readonly triggerSentinel = viewChild.required<ElementRef<HTMLElement>>('triggerSentinel');

  readonly state = signal(PullState.Idle);
  readonly progress = signal(0);

  readonly isArmed = computed(() => this.state() === PullState.Armed);
  readonly isTriggered = computed(() => this.state() === PullState.Triggered);

  readonly progressPercent = computed(() => Math.min(this.progress() * 100, 100));
  readonly restingHeightRem = RESTING_HEIGHT_REM;

  readonly armedHeightRem = computed(() =>
    this.breakpointService.isMobile() ? ARMED_HEIGHT_MOBILE_REM : ARMED_HEIGHT_DESKTOP_REM
  );

  readonly containerHeight = computed(() =>
    this.isArmed() || this.isTriggered() ? `${this.armedHeightRem()}rem` : `${RESTING_HEIGHT_REM}rem`
  );

  readonly containerMarginTop = computed(() =>
    this.isArmed() && this.direction() === 'down' && isSafari
      ? `-${this.armedHeightRem() - RESTING_HEIGHT_REM}rem`
      : '0px'
  );

  readonly directionArrow = computed(() => {
    switch (this.direction()) {
      case 'down': return 'up';
      case 'up': return 'down';
    }
  });

  private armTimeoutId: ReturnType<typeof setTimeout> | null = null;
  private fireTimeoutId: ReturnType<typeof setTimeout> | null = null;
  private inputTeardown: (() => void) | null = null;
  private isCompensatingScroll = false;
  /** Accumulated pull distance used when the chapter cannot scroll (content fits in the viewport). */
  private boundaryPullPx = 0;
  private lastTouchY: number | null = null;

  constructor() {
    effect(() => {
      // Track only scrollContainer — untracked prevents disarm/setup from
      // registering state()/direction() as effect dependencies.
      this.scrollContainer();
      untracked(() => {
        this.disarm();
        this.setupInputListeners();
      });
    });

    this.destroyRef.onDestroy(() => {
      this.teardown();
    });
  }

  /**
   * Attaches scroll, wheel, touch, and key listeners that drive the state machine:
   * Idle: checks if the resting-height container is fully visible -> arms after delay
   * Armed: tracks scroll-through progress -> fires when sentinel is visible
   *
   * Wheel/touch/key are required when content height <= viewport height: the browser
   * never emits scroll events, so a short webtoon could not reach the next/previous chapter.
   */
  private setupInputListeners() {
    this.teardownInputListeners();

    const scrollEl = this.resolveScrollElement();
    const scrollTarget = scrollEl instanceof Window ? this.document.body : scrollEl;
    const keyTarget = this.document;

    const onScroll = () => this.onScroll();
    const onWheel = (event: WheelEvent) => this.onWheel(event);
    const onTouchStart = (event: TouchEvent) => this.onTouchStart(event);
    const onTouchMove = (event: TouchEvent) => this.onTouchMove(event);
    const onTouchEnd = () => this.onTouchEnd();
    const onKeyDown = (event: KeyboardEvent) => this.onKeyDown(event);

    scrollTarget.addEventListener('scroll', onScroll, {passive: true});
    scrollTarget.addEventListener('wheel', onWheel, {passive: false});
    scrollTarget.addEventListener('touchstart', onTouchStart, {passive: true});
    scrollTarget.addEventListener('touchmove', onTouchMove, {passive: false});
    scrollTarget.addEventListener('touchend', onTouchEnd, {passive: true});
    scrollTarget.addEventListener('touchcancel', onTouchEnd, {passive: true});
    keyTarget.addEventListener('keydown', onKeyDown);

    this.inputTeardown = () => {
      scrollTarget.removeEventListener('scroll', onScroll);
      scrollTarget.removeEventListener('wheel', onWheel);
      scrollTarget.removeEventListener('touchstart', onTouchStart);
      scrollTarget.removeEventListener('touchmove', onTouchMove);
      scrollTarget.removeEventListener('touchend', onTouchEnd);
      scrollTarget.removeEventListener('touchcancel', onTouchEnd);
      keyTarget.removeEventListener('keydown', onKeyDown);
    };
  }

  private onScroll() {
    if (this.disabled() || this.isCompensatingScroll) return;

    const currentState = this.state();

    if (currentState === PullState.Triggered) return;

    if (currentState === PullState.Idle) {
      this.checkVisibilityForArming();
    } else if (currentState === PullState.Armed) {
      this.updateProgress();
      this.checkTrigger();
      this.checkDisarm();
    }
  }

  private onWheel(event: WheelEvent) {
    const pageHeight = this.getScrollMetrics().clientHeight || 1;
    const deltaY = wheelDeltaPixels(event.deltaY, event.deltaMode, pageHeight);
    if (this.handleBoundaryInput(deltaY)) {
      event.preventDefault();
    }
  }

  private onTouchStart(event: TouchEvent) {
    this.lastTouchY = event.touches[0]?.clientY ?? null;
  }

  private onTouchMove(event: TouchEvent) {
    const currentY = event.touches[0]?.clientY;
    if (currentY === undefined || this.lastTouchY === null) return;

    // Finger moving up is a downward scroll (positive delta), matching wheel deltaY.
    const deltaY = this.lastTouchY - currentY;
    this.lastTouchY = currentY;

    if (this.handleBoundaryInput(deltaY)) {
      event.preventDefault();
    }
  }

  private onTouchEnd() {
    this.lastTouchY = null;
  }

  private onKeyDown(event: KeyboardEvent) {
    if (event.defaultPrevented || event.ctrlKey || event.metaKey || event.altKey) return;
    if (this.isEditableTarget(event.target)) return;

    const pageHeight = this.getScrollMetrics().clientHeight || 1;
    const deltaY = keyDeltaPixels(event.key, pageHeight);
    if (deltaY === 0) return;

    if (this.handleBoundaryInput(deltaY)) {
      event.preventDefault();
    }
  }

  /**
   * When the user tries to move past a scroll boundary (or the chapter cannot scroll at all),
   * drive arming and pull progress from the input delta. Returns true when the event was consumed.
   */
  private handleBoundaryInput(deltaY: number): boolean {
    if (this.disabled() || this.isCompensatingScroll || deltaY === 0) return false;
    if (this.state() === PullState.Triggered) return false;
    if (!pullDirectionMatches(this.direction(), deltaY) && this.state() !== PullState.Armed) return false;
    if (!this.isInArmRange()) return false;

    const metrics = this.getScrollMetrics();
    const pullingFurther = pullDirectionMatches(this.direction(), deltaY);

    // Native scrolling still has room; let scroll events drive the existing path.
    if (pullingFurther && canScrollInDirection(metrics, deltaY)) {
      return false;
    }

    if (!pullingFurther) {
      // Reverse input while armed at a boundary unwinds pull progress instead of jumping chapters.
      if (this.state() === PullState.Armed && !canScrollInDirection(metrics, deltaY)) {
        this.boundaryPullPx = Math.max(0, this.boundaryPullPx - Math.abs(deltaY));
        this.progress.set(this.armedHeightPx() > 0 ? Math.min(this.boundaryPullPx / this.armedHeightPx(), 1) : 0);
        if (this.boundaryPullPx === 0) {
          this.disarm();
        }
        return true;
      }
      return false;
    }

    if (this.state() === PullState.Idle) {
      this.checkVisibilityForArming();
      return true;
    }

    if (this.state() === PullState.Armed) {
      // If arming expanded the strip enough to create overflow, fall back to native scroll.
      if (hasOverflow(this.getScrollMetrics()) && canScrollInDirection(this.getScrollMetrics(), deltaY)) {
        return false;
      }

      this.boundaryPullPx += Math.abs(deltaY);
      const armedHeight = this.armedHeightPx();
      const progress = armedHeight > 0 ? Math.min(this.boundaryPullPx / armedHeight, 1) : 1;
      this.progress.set(progress);
      if (progress >= 1) {
        this.fire();
      }
      return true;
    }

    return false;
  }

  /**
   * In Idle state: check if the container (at resting height) is fully visible
   * in the scroll container using getBoundingClientRect. If so, start the arm countdown.
   * Uses rect checks instead of IntersectionObserver to avoid issues with
   * ancestor CSS transforms (e.g. translate3d for hardware acceleration).
   */
  private checkVisibilityForArming() {
    if (this.isInArmRange()) {
      if (this.armTimeoutId === null) {
        this.startArmCountdown();
      }
    } else {
      this.clearArmTimeout();
    }
  }

  /**
   * After SCROLL_ARM_DELAY_MS of being fully visible, arm the component:
   * expand to full height and start tracking scroll progress.
   */
  private startArmCountdown() {
    this.clearArmTimeout();

    this.armTimeoutId = setTimeout(() => {
      if (this.disabled() || this.state() === PullState.Triggered) return;

      // Re-check visibility in case user scrolled away during the delay
      if (!this.isInArmRange()) return;

      this.state.set(PullState.Armed);
      this.progress.set(0);
      this.boundaryPullPx = 0;

      // When direction is 'down' (top spacer), the expansion pushes content downward.
      // Wait for Angular to update the DOM height, then compensate scroll position
      // so the user's view stays on the content with just the text bar visible.
      if (this.direction() === 'down') {
        requestAnimationFrame(() => this.adjustScrollTop(this.getExpansionDeltaPx()));
      }
    }, SCROLL_ARM_DELAY_MS);
  }

  /**
   * In Armed state: compute progress as the fraction of the expanded container
   * that is visible within the scroll container.
   */
  private updateProgress() {
    const el = this.container().nativeElement;
    const rect = el.getBoundingClientRect();
    const [boundsTop, boundsBottom] = this.getScrollBounds();

    let visibleHeight;
    if (this.direction() === 'up') {
      visibleHeight = Math.max(0, Math.min(boundsBottom - rect.top, rect.height));
    } else {
      visibleHeight = Math.max(0, Math.min(rect.bottom - boundsTop, rect.height));
    }

    const p = rect.height > 0 ? Math.min(visibleHeight / rect.height, 1) : 0;
    this.progress.set(p);
  }

  /**
   * In Armed state: check if the trigger sentinel at the far end of the
   * expanded container is fully visible. If so, the user has scrolled through.
   * When the chapter cannot scroll, visibility alone is not enough: the expanded
   * strip may already fit on screen, so progress comes from boundary input instead.
   */
  private checkTrigger() {
    if (!hasOverflow(this.getScrollMetrics()) && this.boundaryPullPx < this.armedHeightPx()) {
      return;
    }
    if (this.isFullyVisible(this.triggerSentinel().nativeElement)) {
      this.fire();
    }
  }

  /**
   * In Armed state: if the container is no longer even partially visible
   * within the scroll container, the user scrolled away — disarm and shrink back.
   */
  private checkDisarm() {
    const rect = this.container().nativeElement.getBoundingClientRect();
    const [boundsTop, boundsBottom] = this.getScrollBounds();

    if (rect.bottom < boundsTop || rect.top > boundsBottom + this.getArmLookaheadPx()) {
      this.disarm();
    }
  }

  private isInArmRange() {
    const el = this.container().nativeElement;
    if (this.direction() === 'down') return this.isFullyVisible(el);

    const rect = el.getBoundingClientRect();
    const [boundsTop, boundsBottom] = this.getScrollBounds();
    return rect.height > 0 && rect.bottom >= boundsTop && rect.top <= boundsBottom + this.getArmLookaheadPx();
  }

  // An 'up' strip grows below the fold, so arming it early moves nothing on screen; a 'down' strip would push the content
  private getArmLookaheadPx() {
    if (this.direction() === 'down') return 0;

    const rootFontSize = parseFloat(getComputedStyle(this.document.documentElement).fontSize) || 16;
    return this.armedHeightRem() * rootFontSize;
  }

  private fire() {
    if (this.state() === PullState.Triggered) return;

    this.state.set(PullState.Triggered);
    this.progress.set(1);
    this.boundaryPullPx = 0;
    this.triggered.emit();

    // Reset after a brief flash so the component is ready for next use
    this.fireTimeoutId = setTimeout(() => {
      this.progress.set(0);
      this.state.set(PullState.Idle);
    }, 200);
  }

  private disarm() {
    this.clearArmTimeout();
    this.boundaryPullPx = 0;

    if (this.state() !== PullState.Triggered) {
      const wasArmed = this.state() === PullState.Armed;
      this.state.set(PullState.Idle);
      this.progress.set(0);

      if (wasArmed && this.direction() === 'down') {
        this.adjustScrollTop(-this.getExpansionDeltaPx());
      }
    }
  }

  private getExpansionDeltaPx() {
    const rootFontSize = parseFloat(getComputedStyle(this.document.documentElement).fontSize) || 16;
    return (this.armedHeightRem() - RESTING_HEIGHT_REM) * rootFontSize;
  }

  private armedHeightPx() {
    const rootFontSize = parseFloat(getComputedStyle(this.document.documentElement).fontSize) || 16;
    return this.armedHeightRem() * rootFontSize;
  }

  /**
   * Adjusts scrollTop by a fixed amount. Sets a guard flag so the resulting
   * scroll events are ignored and don't re-trigger state changes.
   * The guard lasts two animation frames to cover the scroll event dispatch.
   */
  private adjustScrollTop(deltaPx: number) {
    // We do not need to adjust scroll top on iOS & iPadOS. It's handled by negative margins
    // It doesn't work anyway. Thanks, Tim Apple
    if (this.direction() === 'down' && isSafari) {
      return;
    }

    this.isCompensatingScroll = true;

    const scrollEl = this.resolveScrollElement();
    if (scrollEl instanceof Window) {
      const current = this.document.documentElement.scrollTop || this.document.body.scrollTop;
      const target = Math.max(0, current + deltaPx);
      this.document.documentElement.scrollTop = target;
      this.document.body.scrollTop = target;
    } else {
      scrollEl.scrollTop = Math.max(0, scrollEl.scrollTop + deltaPx);
    }

    // Two rAF hops: first for the browser to process the scroll, second to
    // ensure any resulting scroll event has been dispatched and ignored.
    requestAnimationFrame(() => {
      requestAnimationFrame(() => {
        this.isCompensatingScroll = false;
      });
    });
  }

  /**
   * Checks whether an element is fully visible within the scroll container
   * using getBoundingClientRect. For non-window scroll containers, coordinates
   * are compared against the container's bounds rather than the browser viewport.
   * Immune to ancestor CSS transforms that break IntersectionObserver.
   */
  private isFullyVisible(el: HTMLElement): boolean {
    const rect = el.getBoundingClientRect();
    const [boundsTop, boundsLeft, boundsBottom, boundsRight] = this.getVisibleBounds();

    // 2px tolerance accounts for sub-pixel rounding from translate3d hardware
    // acceleration and fractional rem sizing of the trigger sentinel.
    const tolerance = 2;

    return rect.top >= boundsTop - tolerance
      && rect.left >= boundsLeft - tolerance
      && rect.bottom <= boundsBottom + tolerance
      && rect.right <= boundsRight + tolerance
      && rect.height > 0;
  }

  /**
   * Returns [top, left, bottom, right] bounds of the scroll container in
   * viewport coordinates. For window this is the viewport rect; for a custom
   * element it's that element's bounding client rect.
   */
  private getVisibleBounds(): [number, number, number, number] {
    const scrollEl = this.resolveScrollElement();
    if (scrollEl instanceof Window) {
      return [0, 0, this.document.documentElement.clientHeight, this.document.documentElement.clientWidth];
    }
    const r = scrollEl.getBoundingClientRect();
    return [r.top, r.left, r.bottom, r.right];
  }

  /**
   * Returns [top, bottom] of the scroll container's visible area in viewport coordinates.
   */
  private getScrollBounds(): [number, number] {
    const b = this.getVisibleBounds();
    return [b[0], b[2]];
  }

  private getScrollMetrics(): {scrollTop: number, clientHeight: number, scrollHeight: number} {
    const scrollEl = this.resolveScrollElement();
    if (scrollEl instanceof Window) {
      const doc = this.document.documentElement;
      const body = this.document.body;
      return {
        scrollTop: doc.scrollTop || body.scrollTop,
        clientHeight: doc.clientHeight || body.clientHeight,
        scrollHeight: Math.max(doc.scrollHeight, body.scrollHeight),
      };
    }

    return {
      scrollTop: scrollEl.scrollTop,
      clientHeight: scrollEl.clientHeight,
      scrollHeight: scrollEl.scrollHeight,
    };
  }

  /**
   * Resolves the actual scroll element. Normalizes `undefined` and `document.body`
   * to `window` so that scroll listeners attach to `document` (where page-level
   * scroll events actually fire) and viewport math uses consistent coordinates.
   */
  private resolveScrollElement(): HTMLElement | Window {
    const ref = this.scrollContainer();
    if (!ref) return window;
    const el = ref instanceof ElementRef ? ref.nativeElement : ref;
    return el === this.document.body ? window : el;
  }

  private isEditableTarget(target: EventTarget | null): boolean {
    if (!(target instanceof HTMLElement)) return false;
    if (target instanceof HTMLInputElement) return true;
    if (target instanceof HTMLTextAreaElement) return true;
    return target.isContentEditable;
  }

  private clearArmTimeout() {
    if (this.armTimeoutId !== null) {
      clearTimeout(this.armTimeoutId);
      this.armTimeoutId = null;
    }
  }

  private clearFireTimeout() {
    if (this.fireTimeoutId !== null) {
      clearTimeout(this.fireTimeoutId);
      this.fireTimeoutId = null;
    }
  }

  private teardownInputListeners() {
    if (this.inputTeardown) {
      this.inputTeardown();
      this.inputTeardown = null;
    }
  }

  private teardown() {
    this.teardownInputListeners();
    this.clearArmTimeout();
    this.clearFireTimeout();
  }
}
