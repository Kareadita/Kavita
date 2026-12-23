import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  Injector,
  input,
  output,
  signal,
  viewChild
} from '@angular/core';
import {TranslocoDirective} from '@jsverse/transloco';
import {NgbDropdown, NgbDropdownItem, NgbDropdownMenu, NgbDropdownToggle} from '@ng-bootstrap/ng-bootstrap';
import {TranslocoSlotDirective} from '../../_directives/transloco-slot.directive';
import {
  addNode,
  createGroup,
  createRule,
  duplicateNode,
  getUsableFields,
  removeNode,
  replaceNode,
  ungroup,
  wrapInGroup
} from '../../_helpers/filter-tree';
import {ChapterFieldKey} from '../../_models/metadata/v3/chapter-field-key';
import {FieldCatalogue} from '../../_models/metadata/v3/field-catalogue';
import {FieldDefinition} from '../../_models/metadata/v3/field-definition';
import {FilterEntity} from '../../_models/metadata/v3/filter-entity';
import {FilterGroup, FilterNode, FilterOperator} from '../../_models/metadata/v3/filter-group';
import {FilterNodeType} from '../../_models/metadata/v3/filter-node-type';
import {FilterRule} from '../../_models/metadata/v3/filter-rule';
import {SeriesFieldKey} from '../../_models/metadata/v3/series-field-key';
import {BreakpointService} from '../../_services/breakpoint.service';
import {TranslocoInjectComponent} from '../../shared/_components/transloco-inject/transloco-inject.component';
import {filterDropdownConfig} from '../filter-dropdown-config';
import {FilterFieldPickerComponent} from '../filter-field-picker/filter-field-picker.component';
import {FilterRuleComponent, getInitialValue} from '../filter-rule/filter-rule.component';

/** The drawer stops offering new groups here. A deeper filter made through the API still shows */
const maxDepth = 3;

enum SuggestionName {
  Unread = 'unread',
  Writer = 'writer',
  Genre = 'genre',
  Library = 'library',
}

/** The empty state offers these. Other entities have none */
const suggestedFields: Partial<Record<FilterEntity, {name: SuggestionName, key: string, value?: string}[]>> = {
  [FilterEntity.Series]: [
    {name: SuggestionName.Unread, key: SeriesFieldKey.ReadProgress, value: '100'},
    {name: SuggestionName.Writer, key: SeriesFieldKey.Writers},
    {name: SuggestionName.Genre, key: SeriesFieldKey.Genres},
    {name: SuggestionName.Library, key: SeriesFieldKey.Libraries},
  ],
  [FilterEntity.Chapter]: [
    {name: SuggestionName.Unread, key: ChapterFieldKey.ReadProgress, value: '100'},
    {name: SuggestionName.Writer, key: ChapterFieldKey.Writers},
    {name: SuggestionName.Genre, key: ChapterFieldKey.Genres},
    {name: SuggestionName.Library, key: SeriesFieldKey.Libraries},
  ],
};

/** Draws itself again for each nested group */
@Component({
  selector: 'app-filter-group',
  imports: [TranslocoDirective, TranslocoInjectComponent, TranslocoSlotDirective, NgbDropdown, NgbDropdownToggle, NgbDropdownMenu,
    NgbDropdownItem, FilterFieldPickerComponent, FilterRuleComponent],
  providers: [filterDropdownConfig],
  templateUrl: './filter-group.component.html',
  styleUrl: './filter-group.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FilterGroupComponent {
  private readonly injector = inject(Injector);
  protected readonly breakpointService = inject(BreakpointService);

  group = input.required<FilterGroup>();
  catalogue = input.required<FieldCatalogue>();
  entity = input.required<FilterEntity>();
  /** 0 is the filter itself, which cannot be removed */
  depth = input(0);
  /** Set on a group the user just added, so they can go straight on to its first rule */
  autoOpen = input(false);

  edited = output<GroupEdit>();
  duplicated = output<void>();
  ungrouped = output<void>();
  removed = output<void>();

  private readonly addButton = viewChild.required<ElementRef<HTMLElement>>('addButton');
  private readonly addDropdown = viewChild.required('addDropdown', {read: NgbDropdown});

  /** The rule or group added last */
  protected newNodeId = signal<number | undefined>(undefined);

  protected readonly canNest = computed(() => this.depth() < maxDepth);
  protected readonly isEmptyFilter = computed(() => this.depth() === 0 && this.group().children.length === 0);

  protected readonly suggestions = computed<Suggestion[]>(() => {
    const fields = getUsableFields(this.catalogue(), this.entity());

    return (suggestedFields[this.entity()] ?? []).flatMap(({name, key, value}) => {
      const field = fields.get(key);
      return field ? [{name, field, value}] : [];
    });
  });

  constructor() {
    afterNextRender(() => {
      if (this.autoOpen()) {
        this.addDropdown().open();
      }
    });
  }

  protected setOperator(op: FilterOperator) {
    this.emit({...this.group(), op});
  }

  protected addRule(field: FieldDefinition, value: string = getInitialValue(field)) {
    this.addDropdown().close();
    this.add(createRule(field.key, field.comparisons[0].value, value));
  }

  protected addGroup() {
    this.add(createGroup(this.group().op === FilterOperator.And ? FilterOperator.Or : FilterOperator.And));
  }

  protected changeRule(rule: FilterRule) {
    this.emit(replaceNode(this.group(), rule.id, rule));
  }

  protected changeGroup(edit: GroupEdit) {
    this.edited.emit({...edit, group: replaceNode(this.group(), edit.group.id, edit.group)});
  }

  protected duplicate(node: FilterNode) {
    this.emit(duplicateNode(this.group(), node.id));
  }

  protected wrap(node: FilterNode) {
    this.emit(wrapInGroup(this.group(), node.id));
    this.focusAddButton();
  }

  protected ungroupChild(node: FilterNode) {
    this.emit(ungroup(this.group(), node.id));
    this.focusAddButton();
  }

  protected remove(node: FilterNode) {
    this.edited.emit({group: removeNode(this.group(), node.id), removed: node.type});
    this.focusAddButton();
  }

  private add(node: FilterNode) {
    this.newNodeId.set(node.id);
    this.emit(addNode(this.group(), this.group().id, node));
  }

  private emit(group: FilterGroup) {
    this.edited.emit({group});
  }

  /** The button that had focus is gone with its row */
  private focusAddButton() {
    afterNextRender(() => this.addButton().nativeElement.focus({preventScroll: true}), {injector: this.injector});
  }

  protected readonly FilterOperator = FilterOperator;
  protected readonly FilterNodeType = FilterNodeType;
  protected readonly SuggestionName = SuggestionName;
}

export interface GroupEdit {
  group: FilterGroup;
  /** What the edit took out, so it can be offered back */
  removed?: FilterNodeType;
}

interface Suggestion {
  name: SuggestionName;
  field: FieldDefinition;
  value?: string;
}
