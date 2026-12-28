import {CdkDrag, CdkDragDrop, CdkDragHandle, CdkDropList, moveItemInArray} from '@angular/cdk/drag-drop';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  contentChild,
  inject,
  input,
  linkedSignal,
  output,
  TemplateRef,
  TrackByFunction
} from '@angular/core';
import {VirtualScrollerComponent} from '@kareadita/ngx-virtual-scroller';
import {NgClass, NgTemplateOutlet} from '@angular/common';
import {TranslocoDirective} from "@jsverse/transloco";
import {BulkSelectionEntityDataSource, BulkSelectionService} from "../../../cards/bulk-selection.service";

export interface DraggableOrderedItem {
  id: number;
  order: number;
  title?: string;
}

export interface IndexUpdateEvent<T extends DraggableOrderedItem> {
  fromPosition: number;
  toPosition: number;
  item: T;
  fromAccessibilityMode: boolean;
}

export interface ItemRemoveEvent<T extends DraggableOrderedItem> {
  position: number;
  item: T;
}

@Component({
  selector: 'app-draggable-ordered-list',
  templateUrl: './draggable-ordered-list.component.html',
  styleUrls: ['./draggable-ordered-list.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [VirtualScrollerComponent, NgTemplateOutlet, CdkDropList, CdkDrag,
    CdkDragHandle, TranslocoDirective, NgClass]
})
export class DraggableOrderedListComponent<T extends DraggableOrderedItem> {

  protected readonly bulkSelectionService = inject(BulkSelectionService);

  readonly bulkDataSource = input<BulkSelectionEntityDataSource>('sideNavStream');
  readonly items = input<Array<T>>([]);
  /**
   * Optional filter function applied to items before rendering. Useful for search/filter UIs.
   */
  filterFn = input<((item: T) => boolean) | null>(null);
  protected readonly localItems = linkedSignal(() => [...this.items()]);
  protected readonly filteredItems = computed(() => {
    const fn = this.filterFn();
    const all = this.localItems();
    return fn ? all.filter(fn) : all;
  });
  /**
   * After this many elements, drag and drop is disabled, and we use a virtualized list instead
   */
  virtualizeAfter = input(100);
  accessibilityMode = input(false);
  /**
   * Shows the remove button on the list item
   */
  showRemoveButton = input(true);
  /**
   * Parent scroll for virtualize pagination
   */
  parentScroll = input<Element | Window>();
  /**
   * Disables drag and drop functionality. Useful if a filter is present which will skew actual index.
   */
  disabled = input(false);
  /**
   * Disables remove button
   */
  disableRemove = input(false);
  /**
   * When enabled, draggability is disabled and a checkbox renders instead of order box or drag handle
   */
  bulkMode = input(false);
  trackByIdentity = input<TrackByFunction<T>>((index: number, item: T) => `${item.id}_${item.order}_${item.title}`);

  /**
   * After an item is re-ordered, you MUST reload from backend the new data. This is because accessibility mode will use item.order which needs to be in sync.
   */
  orderUpdated = output<IndexUpdateEvent<T>>();
  itemRemove = output<ItemRemoveEvent<T>>();

  itemTemplate = contentChild.required<TemplateRef<any>>('draggableItem');

  protected readonly bufferAmount = computed(() => Math.floor(Math.min(this.filteredItems().length / 20, 20)));
  protected readonly selectionSignal = this.bulkSelectionService.selectionSignal;

  drop(event: CdkDragDrop<string[]>) {
    if (event.previousIndex === event.currentIndex) return;
    this.localItems.update(arr => {
      moveItemInArray(arr, event.previousIndex, event.currentIndex);
      return [...arr];
    });
    this.orderUpdated.emit({
      fromPosition: event.previousIndex,
      toPosition: event.currentIndex,
      item: event.item.data,
      fromAccessibilityMode: false
    });
  }

  updateIndex(previousIndex: number, item: T) {
    const inputElem = document.querySelector<HTMLInputElement>('#reorder-' + previousIndex);
    if (!inputElem) return;

    const place = parseInt(inputElem.value, 10);
    const newIndex = Math.max(place, 1) - 1;

    if (isNaN(place) || item.order === newIndex) {
      inputElem.value = `${item.order + 1}`;
      return;
    }

    this.localItems.update(arr => {
      moveItemInArray(arr, item.order, newIndex);
      return [...arr];
    });
    this.orderUpdated.emit({
      fromPosition: item.order,
      toPosition: newIndex,
      item,
      fromAccessibilityMode: true
    });
  }

  removeItem(item: T, position: number) {
    this.itemRemove.emit({
      position: item!.order,
      item
    });
  }

  selectItem(updatedVal: Event, index: number) {
    const checked = (updatedVal.target as HTMLInputElement).checked;
    this.bulkSelectionService.handleCardSelection(this.bulkDataSource(), index, this.localItems().length, !checked);
  }

  protected isItemSelected(index: number) {
    this.selectionSignal(); // Ensure we re-render when a deselect occurs elsewhere
    return this.bulkSelectionService.isCardSelected(this.bulkDataSource(), index);
  }
}
