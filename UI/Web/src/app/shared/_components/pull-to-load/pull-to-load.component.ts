import {
  afterNextRender,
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

/** How long (ms) the user must be idle at the scroll boundary before scroll-driven progress arms. */
const SCROLL_ARM_DELAY_MS = 100;

/** Resting height of the strip before arming. */
const RESTING_HEIGHT_REM = 1.25;

/** Expanded height when armed on desktop, giving the user a scroll-through region. */
const ARMED_HEIGHT_DESKTOP_REM = 18.75;

/** Expanded height when armed on mobile — shorter drag distance for touch. */
const ARMED_HEIGHT_MOBILE_REM = 9.375;

/**
 * Minimum pull progress accepted when the scroll position is pinned at the container edge.
 * On mobile browsers (dynamic toolbars, 100vh vs visual viewport, browser zoom) the
 * layout viewport can sit dozens of px past the visual one, so the trigger sentinel can
 * never become "fully visible" no matter how far the user drags. Pinning at the edge
 * past this fraction of the armed region is unambiguous scroll-through intent.
 */
const TRIGGER_EDGE_PROGRESS = 0.35;

/** How close to the container edge (px) counts as pinned for the edge-fallback trigger. */
const SCROLL_EDGE_TOLERANCE_PX = 16;

/**
 * Pull distance (px) dragged against a scroll position that refuses to move before the
 * stuck-gesture trigger fires. Some mobile browsers (e.g. Opera on certain devices) clamp
 * touch scrolling to the visual viewport, leaving the last stretch of the document
 * unreachable: scrollTop never reaches the scroll range end, so the pinned-edge check can
 * never hold. Dragging hard with scrollTop frozen is physically only possible at a scroll
 * boundary, so continued pull past this distance is the same intent as a full pull-through.
 * Kept well above one frame of fling velocity because main-thread scrollTop reads can lag
 * the compositor by a frame during fast real scrolls; the accumulation survives touchend
 * (only actual scroll progress resets it) so repeated short deliberate drags add up.
 */
const STUCK_GESTURE_MIN_PX = 120;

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
  private scrollListener: (() => void) | null = null;
  private isCompensatingScroll = false;
  /** Accumulated pull distance dragged against a frozen scroll position (stuck-gesture trigger). */
  private stuckPullPx = 0;
  /** Scroll offset the current stuck-pull streak started at, or null when re-baselining. */
  private stuckBaseTop: number | null = null;
  /** Y of the last touchmove, to measure per-move drag deltas. */
  private lastTouchY: number | null = null;

  constructor() {
    effect(() => {
      // Track only scrollContainer — untracked prevents disarm/setup from
      // registering state()/direction() as effect dependencies.
      this.scrollContainer();
      untracked(() => {
        this.disarm();
        this.setupScrollListener();
      });
    });

    this.destroyRef.onDestroy(() => {
      this.teardown();
    });

    afterNextRender(() => this.installProbe(), {manualCleanup: true});
  }

  /**
   * Attaches a single scroll listener that drives the entire state machine:
   * Idle: checks if the resting-height container is fully visible -> arms after delay
   * Armed: tracks scroll-through progress -> fires when sentinel is visible
   * Passive touch/wheel listeners add the stuck-gesture fallback: a drag that keeps pulling
   * while scrollTop is frozen can only happen at a (browser enforced) scroll boundary, so it
   * counts as completed pull-through once past TRIGGER_EDGE_PROGRESS of the armed region.
   */
  private setupScrollListener() {
    this.teardownScrollListener();

    const scrollEl = this.resolveScrollElement();
    const scrollTarget: HTMLElement | Window = scrollEl instanceof Window ? this.document.body : scrollEl;

    const onScroll = () => this.onScroll();
    const onTouchStart = (event: TouchEvent) => {
      this.lastTouchY = event.touches[0]?.clientY ?? null;
    };
    const onTouchMove = (event: TouchEvent) => {
      const y = event.touches[0]?.clientY;
      if (y === undefined) return;
      const prevY = this.lastTouchY ?? y;
      this.lastTouchY = y;
      // 'up' strips pull forward with an upward finger drag, 'down' strips with a downward one
      const pullPx = (this.direction() === 'up' ? prevY - y : y - prevY);
      this.onGestureDelta(Math.max(0, pullPx));
    };
    const onTouchEnd = () => {
      // Only the y anchor resets: stuck accumulation must survive finger lifts so repeated
      // short drags at a frozen scroll edge add up. Actual scroll movement resets it.
      this.lastTouchY = null;
    };
    const onWheel = (event: WheelEvent) => {
      const pullPx = this.direction() === 'up' ? event.deltaY : -event.deltaY;
      this.onGestureDelta(Math.max(0, pullPx));
    };

    scrollTarget.addEventListener('scroll', onScroll, {passive: true});
    scrollTarget.addEventListener('touchstart', onTouchStart, {passive: true});
    scrollTarget.addEventListener('touchmove', onTouchMove, {passive: true});
    scrollTarget.addEventListener('touchend', onTouchEnd, {passive: true});
    scrollTarget.addEventListener('touchcancel', onTouchEnd, {passive: true});
    scrollTarget.addEventListener('wheel', onWheel, {passive: true});

    this.scrollListener = () => {
      scrollTarget.removeEventListener('scroll', onScroll);
      scrollTarget.removeEventListener('touchstart', onTouchStart);
      scrollTarget.removeEventListener('touchmove', onTouchMove);
      scrollTarget.removeEventListener('touchend', onTouchEnd);
      scrollTarget.removeEventListener('touchcancel', onTouchEnd);
      scrollTarget.removeEventListener('wheel', onWheel);
    };
  }

  /**
   * A gesture segment of pullPx px in the trigger direction. While the page still scrolls,
   * every segment just re-baselines; only when scrollTop refuses to move does the pull
   * accumulate, and enough accumulation at real progress fires the trigger.
   */
  private onGestureDelta(pullPx: number) {
    if (pullPx <= 0 || this.disabled() || this.isCompensatingScroll) return;

    if (this.state() !== PullState.Armed) {
      // Overscroll pulls: at a scroll boundary touchmove/wheel stop producing scroll events,
      // so Idle arming — which normally runs from the scroll listener — never gets a tick and
      // the strip stays collapsed no matter how hard the user pulls at the edge (measured at
      // the top of the previous-chapter strip). Arm from the gesture itself; this is a no-op
      // unless the resting strip is already fully visible, i.e. the user is at the trigger
      // edge, so mid-gesture arming cannot change behaviour anywhere else.
      if (this.state() === PullState.Idle) {
        this.checkVisibilityForArming();
      }
      this.resetStuckTracking();
      return;
    }

    const top = this.currentScrollTop();
    if (this.stuckBaseTop === null || Math.abs(top - this.stuckBaseTop) > 1) {
      this.stuckBaseTop = top;
      this.stuckPullPx = 0;
      return;
    }

    this.stuckPullPx += pullPx;
    if (this.stuckPullPx >= STUCK_GESTURE_MIN_PX && this.progress() >= TRIGGER_EDGE_PROGRESS) {
      this.fire();
    }
  }

  private resetStuckTracking() {
    this.stuckPullPx = 0;
    this.stuckBaseTop = null;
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
   *
   * Edge fallback: mobile browsers (dynamic toolbars, 100vh sizing, browser zoom)
   * can keep the bottom of the document tens of px out of sync with the viewport
   * bounds measured here, so the sentinel never becomes fully visible even though
   * the user has dragged to the absolute end of the scroll range. Being pinned at
   * the scroll edge with substantial progress is the same intent, so fire as well.
   */
  private checkTrigger() {
    if (this.isFullyVisible(this.triggerSentinel().nativeElement)) {
      this.fire();
      return;
    }

    // Scroll-through completion: the trigger sentinel is fully inside the scroll container's
    // client box. This is the scroll-mechanical definition of "the strip has been pulled out
    // in full": where the visual viewport is occluded (Android dynamic toolbars) the primary
    // bounds above never let the sentinel read as visible, yet a strip fully exposed inside
    // the scroller means the user has physically scrolled through all of it. On unoccluded
    // geometries this is equivalent to the primary check — desktop behaviour is unchanged.
    const sentinelRect = this.triggerSentinel().nativeElement.getBoundingClientRect();
    const scroller = this.scrollBox();
    if (this.direction() === 'up'
      ? sentinelRect.bottom <= scroller.clientHeight + 2
      : sentinelRect.top >= -2) {
      this.fire();
      return;
    }

    if (this.progress() >= TRIGGER_EDGE_PROGRESS && this.isPinnedToScrollEdge()) {
      this.fire();
    }
  }

  /**
   * The box whose scrollTop actually tracks the reader's scroll. For page scroll this may be
   * documentElement or, in the reader's fixed-height overflow layout, body — whichever one can
   * actually scroll. Reading raw offsets from it is immune to any layout/visual viewport
   * coordinate mismatch.
   */
  private scrollBox(): HTMLElement {
    const scrollEl = this.resolveScrollElement();
    if (!(scrollEl instanceof Window)) return scrollEl;
    const body = this.document.body;
    return body && body.scrollHeight > body.clientHeight ? body : this.document.documentElement;
  }

  private currentScrollTop(): number {
    return this.scrollBox().scrollTop;
  }

  /**
   * True when the scroll position cannot go further in the trigger direction:
   * for 'up' strips pinned at the bottom of the scroll range, for 'down' strips
   * pinned at the top. Reads raw scroll offsets so it is immune to any mismatch
   * between layout/visual viewport coordinate systems.
   */
  private isPinnedToScrollEdge(): boolean {
    const element = this.scrollBox();

    const maxScroll = element.scrollHeight - element.clientHeight;
    if (maxScroll <= 0) return true;

    return this.direction() === 'up'
      ? element.scrollTop >= maxScroll - SCROLL_EDGE_TOLERANCE_PX
      : element.scrollTop <= SCROLL_EDGE_TOLERANCE_PX;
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
    this.triggered.emit();

    // Reset after a brief flash so the component is ready for next use
    this.fireTimeoutId = setTimeout(() => {
      this.progress.set(0);
      this.state.set(PullState.Idle);
    }, 200);
  }

  private disarm() {
    this.clearArmTimeout();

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
      // documentElement.clientHeight goes stale on browsers with dynamic toolbars
      // (measured on the OPPO Find N6 under Opera: html keeps the pre-hide height while the
      // body scroller grows), and the visual viewport can differ from layout metrics on
      // every mobile browser. The scroll container's client box and the visual viewport are
      // the two trustworthy measurements, so the visible bounds are their intersection —
      // otherwise the pull-to-load strip can never fill no matter how far the user drags.
      const scroller = this.scrollBox();
      const vv = window.visualViewport;
      const top = vv ? Math.max(0, vv.offsetTop) : 0;
      const left = vv ? Math.max(0, vv.offsetLeft) : 0;
      const bottom = vv ? Math.min(scroller.clientHeight, vv.height + vv.offsetTop) : scroller.clientHeight;
      const right = vv ? Math.min(scroller.clientWidth, vv.width + vv.offsetLeft) : scroller.clientWidth;
      return [top, left, bottom, right];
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

  private teardownScrollListener() {
    if (this.scrollListener) {
      this.scrollListener();
      this.scrollListener = null;
    }
  }

  private teardown() {
    this.teardownScrollListener();
    this.clearArmTimeout();
    this.clearFireTimeout();
  }

  /**
   * Field instrumentation kept in the shipped bundle (default OFF):
   * window.__ptlProbes is always available for automated tests; the on-screen green panel
   * renders only when the URL hash contains #probe or localStorage['__ptlPanel'] === '1'.
   * Read-only: never alters the state machine.
   */
  private probeTimer: ReturnType<typeof setInterval> | null = null;

  private probeSnapshot(): Record<string, number | boolean | string | null> {
    const sb = this.scrollBox();
    const rect = this.container().nativeElement.getBoundingClientRect();
    const vv = window.visualViewport;
    const [bTop, bBottom] = this.getScrollBounds();
    return {
      dir: this.direction(),
      state: ['Idle', 'Armed', 'Triggered'][this.state()],
      prog: +(this.progress() * 100).toFixed(1),
      stuck: Math.round(this.stuckPullPx),
      sent: this.isFullyVisible(this.triggerSentinel().nativeElement),
      top: Math.round(sb.scrollTop),
      max: sb.scrollHeight - sb.clientHeight,
      rem: Math.round(sb.scrollHeight - sb.clientHeight - sb.scrollTop),
      sh: sb.scrollHeight,
      ch: sb.clientHeight,
      ih: Math.round(window.innerHeight),
      dpr: window.devicePixelRatio,
      vvH: vv ? Math.round(vv.height) : -1,
      vvY: vv ? Math.round(vv.offsetTop) : -1,
      vvS: vv ? +vv.scale.toFixed(2) : -1,
      docCH: this.document.documentElement.clientHeight,
      bTop: Math.round(bTop),
      bBot: Math.round(bBottom),
      stripT: Math.round(rect.top),
      stripB: Math.round(rect.bottom),
      stripH: Math.round(rect.height),
      armedRem: this.armedHeightRem(),
      mob: this.breakpointService.isMobile(),
    };
  }

  /**
   * Field forensics for scroll-height collapse (anchor drift): a ring log of every >=100px
   * scrollHeight change on the real scroller, with scrollTop at the moment of the change.
   * Read-only; window.__geoLog. Exists to catch which layout mutation shrinks the document
   * mid-scroll and where the viewport lands afterwards (observed on the Find N6 outer screen
   * during rapid flinging: reader escaped to the series page).
   */
  private installGeoLog(): void {
    const w = window as unknown as {__geoLog?: Array<Record<string, number>>};
    w.__geoLog = w.__geoLog ?? [];
    if (typeof ResizeObserver === 'undefined') return;

    const sb = this.scrollBox();
    let lastSh = sb.scrollHeight;
    const ro = new ResizeObserver(() => {
      const sh = sb.scrollHeight;
      if (Math.abs(sh - lastSh) >= 100) {
        w.__geoLog!.push({
          t: Math.round(performance.now()),
          dSh: sh - lastSh,
          sh,
          top: Math.round(sb.scrollTop),
          max: sh - sb.clientHeight,
        });
        if (w.__geoLog!.length > 60) w.__geoLog!.shift();
        lastSh = sh;
      }
    });
    ro.observe(sb);
    this.destroyRef.onDestroy(() => ro.disconnect());
  }

  private installProbe() {
    const w = window as unknown as {__ptlProbes?: Array<() => Record<string, unknown>>};
    w.__ptlProbes = w.__ptlProbes ?? [];
    w.__ptlProbes.push(() => this.probeSnapshot());
    if (this.direction() === 'up') {
      this.installGeoLog();
    }
    const panelOn = /#probe/.test(location.hash) || (() => {
      try {
        return this.document.defaultView?.localStorage.getItem('__ptlPanel') === '1';
      } catch {
        return false;
      }
    })();
    if (!panelOn || this.direction() !== 'up') return; // single panel: the bottom (next-chapter) strip

    const panel = this.document.createElement('div');
    panel.setAttribute(
      'style',
      'position:fixed;right:6px;bottom:70px;z-index:2147483647;font:10px monospace;' +
        'color:#0f0;background:rgba(0,0,0,.78);padding:4px 6px;white-space:pre;' +
        'pointer-events:none;line-height:1.35;border-radius:4px;',
    );
    this.document.body.appendChild(panel);
    this.probeTimer = setInterval(() => {
      const s = this.probeSnapshot();
      const geo = (window as unknown as {__geoLog?: Array<Record<string, number>>}).__geoLog ?? [];
      const geoTail = geo
        .slice(-2)
        .map(g => `t${g.t} d${g.dSh} top${g.top}/${g.max}`)
        .join(' | ');
      panel.textContent =
        `PTL ${s.dir} ${s.state} P${s.prog}% stk${s.stuck} sent:${s.sent}\n` +
        `top ${s.top}/${s.max} rem ${s.rem} sh ${s.sh} ch ${s.ch}\n` +
        `ih ${s.ih} dpr ${s.dpr} vv ${s.vvH}/${s.vvY}x${s.vvS} docCH ${s.docCH}\n` +
        `strip ${s.stripT}..${s.stripB} h${s.stripH} bBot ${s.bBot} armed ${s.armedRem}${s.mob ? 'M' : 'D'}\n` +
        (geoTail ? `geo: ${geoTail}` : '');
    }, 150);
    this.destroyRef.onDestroy(() => {
      if (this.probeTimer !== null) {
        clearInterval(this.probeTimer);
        this.probeTimer = null;
      }
      panel.remove();
    });
  }
}
