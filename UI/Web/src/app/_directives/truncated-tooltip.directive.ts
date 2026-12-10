import {Directive, ElementRef, inject} from '@angular/core';
import {NgbTooltip} from '@ng-bootstrap/ng-bootstrap';

/**
 * NgbTooltip but only visible if the text gets truncated
 */
@Directive({
  selector: '[appTruncatedTooltip]',
  hostDirectives: [{directive: NgbTooltip, inputs: ['ngbTooltip: appTruncatedTooltip', 'placement']}],
  host: {
    '(mouseenter)': 'onEnter()',
    '(mouseleave)': 'tooltip.close()',
    '(focusin)': 'onEnter()',
    '(focusout)': 'tooltip.close()',
  }
})
export class TruncatedTooltipDirective {

  protected readonly tooltip = inject(NgbTooltip, {self: true});
  private readonly el = inject<ElementRef<HTMLElement>>(ElementRef);

  constructor() {
    // We decide when to open, so disable ngb's own triggers
    this.tooltip.triggers = 'manual';
    this.tooltip.container = 'body';
  }

  protected onEnter() {
    const {scrollWidth, clientWidth} = this.el.nativeElement;
    if (scrollWidth > clientWidth) {
      this.tooltip.open();
    }
  }
}
