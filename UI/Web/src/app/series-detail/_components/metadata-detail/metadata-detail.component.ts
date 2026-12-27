import {ChangeDetectionStrategy, Component, contentChild, inject, input, TemplateRef} from '@angular/core';
import {NgTemplateOutlet} from '@angular/common';
import {BadgeExpanderComponent} from "../../../shared/badge-expander/badge-expander.component";
import {BreakpointService} from "../../../_services/breakpoint.service";

@Component({
  selector: 'app-metadata-detail',
  imports: [BadgeExpanderComponent, NgTemplateOutlet],
  templateUrl: './metadata-detail.component.html',
  styleUrls: ['./metadata-detail.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class MetadataDetailComponent<T> {

  protected readonly breakpointService = inject(BreakpointService);

  items = input.required<T[]>();
  heading = input.required<string>();
  includeComma = input(true);

  readonly itemTemplate = contentChild.required<TemplateRef<any>>('itemTemplate');
}
