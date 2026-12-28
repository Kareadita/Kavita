import {ChapterFieldKey} from '../_models/metadata/v3/chapter-field-key';
import {FieldCatalogue, FilterSortOption} from '../_models/metadata/v3/field-catalogue';
import {FieldDefinition, FilterValueType} from '../_models/metadata/v3/field-definition';
import {Filter, FilterSort} from '../_models/metadata/v3/filter';
import {FilterEntity} from '../_models/metadata/v3/filter-entity';
import {FilterGroup, FilterNode, FilterOperator} from '../_models/metadata/v3/filter-group';
import {FilterNodeType} from '../_models/metadata/v3/filter-node-type';
import {FilterRule, FilterRuleComparison} from '../_models/metadata/v3/filter-rule';
import {FilterSortKey} from '../_models/metadata/v3/filter-sort-key';
import {SeriesFieldKey} from '../_models/metadata/v3/series-field-key';

export interface ConvertedFilter {
  filter: Filter;
  /** Rules that now check the other entity's version of their field */
  moved: number;
  /** Rules the new entity cannot use. They stay in the tree until dropUnusableRules */
  unusable: number;
}

const comparisonsWithoutValue: FilterRuleComparison[] = [FilterRuleComparison.IsEmpty, FilterRuleComparison.IsNotEmpty];
const listTypes: FilterValueType[] = [FilterValueType.IdList, FilterValueType.EnumList, FilterValueType.TextList];
const multiValueComparisons: FilterRuleComparison[] = [FilterRuleComparison.Contains, FilterRuleComparison.MustContains, FilterRuleComparison.NotContains];

/** The sort the server uses when a filter has none */
const defaultSortFields: Record<FilterEntity, FilterSortKey> = {
  [FilterEntity.Series]: FilterSortKey.SeriesSortName,
  [FilterEntity.Chapter]: FilterSortKey.ChapterNumber,
  [FilterEntity.ReadingList]: FilterSortKey.ReadingListTitle,
  [FilterEntity.Person]: FilterSortKey.PersonName,
  [FilterEntity.Annotation]: FilterSortKey.AnnotationCreated,
};

/** Fields that mean the same on a series and an issue under different names */
const renamedFields: Record<string, string> = {
  [SeriesFieldKey.Languages]: ChapterFieldKey.Language,
  [ChapterFieldKey.Language]: SeriesFieldKey.Languages,
};

let nextId = 1;

export function createRule(field: string, comparison: FilterRuleComparison, value: string = ''): FilterRule {
  return {id: nextId++, type: FilterNodeType.Rule, field, comparison, value};
}

export function createGroup(op: FilterOperator = FilterOperator.And, children: FilterNode[] = []): FilterGroup {
  return {id: nextId++, type: FilterNodeType.Group, op, children};
}

export function createFilter<E extends FilterEntity>(entity: E, rules: FilterNode[] = []): Filter<E> {
  return {v: 3, entity, root: createGroup(FilterOperator.And, rules), limit: 0};
}

/** Gives every node a new id, for a filter from the server or a copy */
export function withNewIds<T extends FilterNode>(node: T): T {
  return node.type === FilterNodeType.Group
    ? {...node, id: nextId++, children: node.children.map(child => withNewIds(child))}
    : {...node, id: nextId++};
}

export function withoutIds(node: FilterNode): object {
  const {id: _, ...rest} = node;
  return rest.type === FilterNodeType.Group ? {...rest, children: rest.children.map(withoutIds)} : rest;
}

export function addNode(root: FilterGroup, groupId: number, node: FilterNode): FilterGroup {
  if (root.id === groupId) return {...root, children: [...root.children, node]};

  return editNode(root, groupId, group => group.type === FilterNodeType.Group
    ? [{...group, children: [...group.children, node]}]
    : [group]);
}

export function replaceNode(root: FilterGroup, id: number, node: FilterNode): FilterGroup {
  return editNode(root, id, () => [node]);
}

export function removeNode(root: FilterGroup, id: number): FilterGroup {
  return editNode(root, id, () => []);
}

export function duplicateNode(root: FilterGroup, id: number): FilterGroup {
  return editNode(root, id, node => [node, withNewIds(node)]);
}

/** The new group joins the other way to its parent, since a group that joins the same way changes nothing */
export function wrapInGroup(root: FilterGroup, id: number): FilterGroup {
  return editNode(root, id, (node, parent) => [createGroup(parent.op === FilterOperator.And ? FilterOperator.Or : FilterOperator.And, [node])]);
}

export function ungroup(root: FilterGroup, id: number): FilterGroup {
  return editNode(root, id, node => node.type === FilterNodeType.Group ? node.children : [node]);
}

export function countRules(node: FilterNode): number {
  return node.type === FilterNodeType.Rule ? 1 : node.children.reduce((total, child) => total + countRules(child), 0);
}

/** @param scope Rules the page applies itself */
export function getSort(filter: Filter, scope: FilterRule[] = []): FilterSort {
  if (filter.sort) return filter.sort;

  const isOneList = filter.entity === FilterEntity.Chapter && namesOneValue(filter.root, scope, ChapterFieldKey.ReadingLists);
  return {field: isOneList ? FilterSortKey.ChapterReadingListOrder : defaultSortFields[filter.entity], isAscending: true};
}

/** The sorts this filter can use. Reading list order needs a rule that puts every result in one list */
export function getUsableSorts(filter: Filter, catalogue: FieldCatalogue, scope: FilterRule[]): FilterSortOption[] {
  const sorts = catalogue.entities.find(e => e.value === filter.entity)?.sorts ?? [];
  return sorts.filter(sort => !sort.requiresField || namesOneValue(filter.root, scope, sort.requiresField));
}

/** Goes back to the default sort when the rule the sort needs is gone */
export function dropUnusableSort<E extends FilterEntity>(filter: Filter<E>, catalogue: FieldCatalogue, scope: FilterRule[]): Filter<E> {
  if (!filter.sort || getUsableSorts(filter, catalogue, scope).some(sort => sort.value === filter.sort!.field)) return filter;
  return {...filter, sort: null};
}

/** Whether the sort only works beside the page's scope. The server refuses to store or link such a filter without it */
export function needsScopeToSort(filter: Filter): boolean {
  return filter.sort?.field === FilterSortKey.ChapterReadingListOrder && !namesOneValue(filter.root, [], ChapterFieldKey.ReadingLists);
}

// Mirrors FilterV3Validator.OrderingReadingListId on the server
function namesOneValue(root: FilterGroup, scope: FilterRule[], field: string): boolean {
  const rootRules = root.op === FilterOperator.And ? root.children.filter(child => child.type === FilterNodeType.Rule) : [];

  const values = [...scope, ...rootRules]
    .filter(rule => rule.field === field && (rule.comparison === FilterRuleComparison.Contains || rule.comparison === FilterRuleComparison.Equal))
    .flatMap(getListValues);
  return new Set(values).size === 1;
}

export function getListValues(rule: FilterRule): string[] {
  return rule.value.split(',').map(value => value.trim()).filter(value => value !== '');
}

export function needsValue(comparison: FilterRuleComparison): boolean {
  return !comparisonsWithoutValue.includes(comparison);
}

/** "At least Teen" or "starts with en" read one value of a list, where "is any of" reads them all */
export function takesManyValues(comparison: FilterRuleComparison): boolean {
  return multiValueComparisons.includes(comparison);
}

export function isComplete(rule: FilterRule): boolean {
  return !needsValue(rule.comparison) || rule.value.trim() !== '';
}

/** The fields a filter of this entity can use. An issue filter also takes every series field */
export function getUsableFields(catalogue: FieldCatalogue, entity: FilterEntity): Map<string, FieldDefinition> {
  const entities: FilterEntity[] = entity === FilterEntity.Chapter ? [FilterEntity.Series, FilterEntity.Chapter] : [entity];

  return new Map(catalogue.entities
    .filter(e => entities.includes(e.value))
    .flatMap(e => e.fields)
    .map(field => [field.key, field]));
}

/** An issue filter can hold both "Genres" of the issue and "Genres" of its series */
export function sharesLabelWithIssueField(catalogue: FieldCatalogue, field: FieldDefinition): boolean {
  const issueFields = catalogue.entities.find(e => e.value === FilterEntity.Chapter)?.fields ?? [];
  return issueFields.some(other => other.key !== field.key && other.label === field.label);
}

/** Leaves out rules with no value yet, rules the entity cannot use, and groups left with nothing in them */
export function dropUnusableRules<E extends FilterEntity>(filter: Filter<E>, catalogue: FieldCatalogue): Filter<E> {
  const fields = getUsableFields(catalogue, filter.entity);
  const isUsable = (rule: FilterRule) => fields.has(rule.field) && isComplete(rule);

  const prune = (group: FilterGroup): FilterGroup => ({
    ...group,
    children: group.children
      .map(child => child.type === FilterNodeType.Group ? prune(child) : child)
      .filter(child => child.type === FilterNodeType.Group ? child.children.length > 0 : isUsable(child)),
  });

  return {...filter, root: prune(filter.root)};
}

/**
 * Whether both filters give the same results in the same order. Ignores the name
 * @param scope Rules the page applies itself, which can change the default sort
 */
export function isSameFilter(a: Filter, b: Filter, scope: FilterRule[] = []): boolean {
  return JSON.stringify(toComparable(a, scope)) === JSON.stringify(toComparable(b, scope));
}

/** Whether the filter holds every rule of a page's scope, where they apply to all results */
export function includesScope(filter: Filter, scope: FilterRule[]): boolean {
  return filter.root.op === FilterOperator.And && scope.every(rule => filter.root.children.some(child => isSameRule(child, rule)));
}

/** Puts a page's scope in the filter itself, so it gives the same results on every page */
export function withScope<E extends FilterEntity>(filter: Filter<E>, scope: FilterRule[]): Filter<E> {
  if (scope.length === 0 || includesScope(filter, scope)) return filter;

  const {root} = filter;
  // withoutScope takes a group left alone as the old root, so a root that only holds a group has to go in whole
  const isLoneGroup = root.children.length === 1 && root.children[0].type === FilterNodeType.Group;
  const rules = root.op === FilterOperator.And && !isLoneGroup ? root.children : [root];

  return {...filter, root: createGroup(FilterOperator.And, [...scope.map(withNewIds), ...rules])};
}

/** Takes the page's scope out of a filter that holds it, as the page applies it anyway. Undoes withScope */
export function withoutScope<E extends FilterEntity>(filter: Filter<E>, scope: FilterRule[]): Filter<E> {
  if (scope.length === 0 || !includesScope(filter, scope)) return filter;

  const children = filter.root.children.filter(child => !scope.some(rule => isSameRule(child, rule)));
  const [first] = children;
  const root = children.length === 1 && first.type === FilterNodeType.Group ? first : {...filter.root, children};

  return {...filter, root};
}

/**
 * Switches a filter between series and issues. Each rule moves to the same field on the other side when there is one.
 * The sort goes back to the default, because the two sides do not share sorts
 */
export function convertEntity(filter: Filter, entity: FilterEntity.Series | FilterEntity.Chapter, catalogue: FieldCatalogue): ConvertedFilter {
  if (filter.entity === entity) return {filter, moved: 0, unusable: 0};

  const fields = getUsableFields(catalogue, entity);
  let moved = 0;
  let unusable = 0;

  const root = mapRules(filter.root, rule => {
    if (rule.field.startsWith(`${entity}.`)) return rule;

    const target = fields.get(renamedFields[rule.field] ?? `${entity}.${rule.field.split('.')[1]}`);
    if (!target) {
      if (!fields.has(rule.field)) {
        unusable++;
      }
      return rule;
    }

    moved++;
    const isOffered = target.comparisons.some(c => c.value === rule.comparison);
    return {...rule, field: target.key, comparison: isOffered ? rule.comparison : target.comparisons[0].value};
  });

  return {filter: {...filter, entity, root, sort: null}, moved, unusable};
}

/** Old filters can hold a comparison the catalogue no longer lists because another one gives the same results */
export function withOfferedComparisons(filter: Filter, catalogue: FieldCatalogue): Filter {
  const fields = getUsableFields(catalogue, filter.entity);

  return {
    ...filter,
    root: mapRules(filter.root, rule => {
      const field = fields.get(rule.field);
      if (!field) return rule;

      const comparison = getOfferedComparison(field.valueType, rule.comparison);
      return comparison === rule.comparison ? rule : {...rule, comparison};
    }),
  };
}

// Mirrors FilterComparisonSets.Offered on the server
function getOfferedComparison(valueType: FilterValueType, comparison: FilterRuleComparison): FilterRuleComparison {
  if (listTypes.includes(valueType)) {
    if (comparison === FilterRuleComparison.Equal) return FilterRuleComparison.Contains;
    if (comparison === FilterRuleComparison.NotEqual) return FilterRuleComparison.NotContains;
  }
  if (valueType === FilterValueType.Date || valueType === FilterValueType.Year) {
    if (comparison === FilterRuleComparison.GreaterThan) return FilterRuleComparison.IsAfter;
    if (comparison === FilterRuleComparison.LessThan) return FilterRuleComparison.IsBefore;
  }
  if (valueType === FilterValueType.Days) {
    if (comparison === FilterRuleComparison.IsAfter) return FilterRuleComparison.GreaterThan;
    if (comparison === FilterRuleComparison.IsBefore) return FilterRuleComparison.LessThan;
  }

  return comparison;
}

/** Untouched rules and groups keep their object, so an OnPush row only redraws when it was edited */
function editNode(group: FilterGroup, id: number, edit: (node: FilterNode, parent: FilterGroup) => FilterNode[]): FilterGroup {
  let changed = false;

  const children = group.children.flatMap(child => {
    if (child.id === id) {
      changed = true;
      return edit(child, group);
    }
    if (child.type === FilterNodeType.Rule) return [child];

    const edited = editNode(child, id, edit);
    changed ||= edited !== child;
    return [edited];
  });

  return changed ? {...group, children} : group;
}

function mapRules(group: FilterGroup, map: (rule: FilterRule) => FilterRule): FilterGroup {
  return {...group, children: group.children.map(child => child.type === FilterNodeType.Group ? mapRules(child, map) : map(child))};
}

function isSameRule(node: FilterNode, rule: FilterRule): boolean {
  return node.type === FilterNodeType.Rule && node.field === rule.field && node.comparison === rule.comparison && node.value === rule.value;
}

function toComparable(filter: Filter, scope: FilterRule[]) {
  const sort = getSort(filter, scope);
  const node = (n: FilterNode): unknown => n.type === FilterNodeType.Group
    ? [n.children.length > 0 ? n.op : null, n.children.map(node)]
    : [n.field, n.comparison, n.value];

  return [
    filter.entity,
    node(filter.root),
    [sort.field, sort.isAscending],
    filter.limit,
    filter.collapseSeriesRelationships ?? null,
  ];
}
