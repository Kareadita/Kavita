import {Injectable, signal} from '@angular/core';

const TickMs = 10_000;

/**
 * One shared "now" for relative times. A value read from it stays the same through a change detection pass
 */
@Injectable({
  providedIn: 'root'
})
export class ClockService {
  private nowMs = signal(Date.now());
  readonly now = this.nowMs.asReadonly();

  constructor() {
    if (typeof window === 'undefined') return;
    window.setInterval(() => this.nowMs.set(Date.now()), TickMs);
  }
}
