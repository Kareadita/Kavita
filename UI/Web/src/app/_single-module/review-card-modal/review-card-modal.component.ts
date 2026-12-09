import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  inject,
  input,
  viewChild,
  ViewContainerRef,
  ViewEncapsulation
} from '@angular/core';
import {NgOptimizedImage} from '@angular/common';
import {NgbActiveModal} from "@ng-bootstrap/ng-bootstrap";
import {UserReview} from "../../_models/user-review";
import {SpoilerComponent} from "../spoiler/spoiler.component";
import {SafeHtmlPipe} from "../../_pipes/safe-html.pipe";
import {TranslocoDirective} from "@jsverse/transloco";
import {ProviderImagePipe} from "../../_pipes/provider-image.pipe";

@Component({
  selector: 'app-review-card-modal',
  imports: [SafeHtmlPipe, TranslocoDirective, NgOptimizedImage, ProviderImagePipe],
  templateUrl: './review-card-modal.component.html',
  styleUrls: ['./review-card-modal.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  encapsulation: ViewEncapsulation.None
})
export class ReviewCardModalComponent {

  private readonly modal = inject(NgbActiveModal);

  review = input.required<UserReview>();
  container = viewChild.required('container', { read: ViewContainerRef });
  private readonly body = viewChild.required('container', { read: ElementRef });

  constructor() {
    afterNextRender(() => {
      const spoilers = (this.body().nativeElement as HTMLElement).querySelectorAll<HTMLElement>('.spoiler');

      for (let i = 0; i < spoilers.length; i++) {
        const spoiler = spoilers[i];
        const componentRef = this.container().createComponent<SpoilerComponent>(SpoilerComponent, {
          projectableNodes: [[document.createTextNode('')]]
        });
        componentRef.setInput('html', spoiler.innerHTML);
        componentRef.setInput('label', spoiler.title);
        if (spoiler.parentNode != null) {
          spoiler.parentNode.replaceChild(componentRef.location.nativeElement, spoiler);
        }
      }
    });
  }

  close() {
    this.modal.dismiss();
  }
}
