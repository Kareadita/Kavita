import {FieldCatalogue} from '../_models/metadata/v3/field-catalogue';
import {FieldDefinition, FilterValueType} from '../_models/metadata/v3/field-definition';
import {Filter} from '../_models/metadata/v3/filter';
import {FilterEntity} from '../_models/metadata/v3/filter-entity';
import {FilterGroup, FilterNode} from '../_models/metadata/v3/filter-group';
import {FilterRule, FilterRuleComparison} from '../_models/metadata/v3/filter-rule';

export interface ConvertedFilter {
  filter: Filter;
  /** Rules that now check the other entity's version of their field */
  moved: number;
  /** Rules the new entity cannot use. They stay in the tree until dropUnusableRules */
  unusable: number;
}

const comparisonsWithoutValue: FilterRuleComparison[] = ['isEmpty', 'isNotEmpty'];
const listTypes: FilterValueType[] = ['idList', 'enumList', 'textList'];

/** Fields that mean the same on a series and an issue under different names */
const renamedFields: Record<string, string> = {
  'series.languages': 'chapter.language',
  'chapter.language': 'series.languages',
};

let nextId = 1;

export function createRule(field: string, comparison: FilterRuleComparison, value: string = ''): FilterRule {
  return {id: nextId++, type: 'rule', field, comparison, value};
}

export function createGroup(op: FilterGroup['op'] = 'and', children: FilterNode[] = []): FilterGroup {
  return {id: nextId++, type: 'group', op, children};
}

export function createFilter<E extends FilterEntity>(entity: E, rules: FilterNode[] = []): Filter<E> {
  return {v: 3, entity, root: createGroup('and', rules), limit: 0};
}

/** Gives every node a new id, for a filter from the server or a copy */
export function withNewIds<T extends FilterNode>(node: T): T {
  return node.type === 'group'
    ? {...node, id: nextId++, children: node.children.map(child => withNewIds(child))}
    : {...node, id: nextId++};
}

export function withoutIds(node: FilterNode): object {
  const {id: _, ...rest} = node;
  return rest.type === 'group' ? {...rest, children: rest.children.map(withoutIds)} : rest;
}

export function addNode(root: FilterGroup, groupId: number, node: FilterNode): FilterGroup {
  if (root.id === groupId) return {...root, children: [...root.children, node]};

  return editNode(root, groupId, group => group.type === 'group'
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
  return editNode(root, id, (node, parent) => [createGroup(parent.op === 'and' ? 'or' : 'and', [node])]);
}

export function ungroup(root: FilterGroup, id: number): FilterGroup {
  return editNode(root, id, node => node.type === 'group' ? node.children : [node]);
}

export function countRules(node: FilterNode): number {
  return node.type === 'rule' ? 1 : node.children.reduce((total, child) => total + countRules(child), 0);
}

/** The fields a filter of this entity can use. An issue filter also takes every series field */
export function getUsableFields(catalogue: FieldCatalogue, entity: FilterEntity): Map<string, FieldDefinition> {
  const entities: FilterEntity[] = entity === 'chapter' ? ['series', 'chapter'] : [entity];

  return new Map(catalogue.entities
    .filter(e => entities.includes(e.value))
    .flatMap(e => e.fields)
    .map(field => [field.key, field]));
}

/** Leaves out rules with no value yet, rules the entity cannot use, and groups left with nothing in them */
export function dropUnusableRules<E extends FilterEntity>(filter: Filter<E>, catalogue: FieldCatalogue): Filter<E> {
  const fields = getUsableFields(catalogue, filter.entity);
  const isUsable = (rule: FilterRule) => fields.has(rule.field)
    && (comparisonsWithoutValue.includes(rule.comparison) || rule.value.trim() !== '');

  const prune = (group: FilterGroup): FilterGroup => ({
    ...group,
    children: group.children
      .map(child => child.type === 'group' ? prune(child) : child)
      .filter(child => child.type === 'group' ? child.children.length > 0 : isUsable(child)),
  });

  return {...filter, root: prune(filter.root)};
}

/** Whether both filters give the same results in the same order. Ignores the name */
export function isSameFilter(a: Filter, b: Filter): boolean {
  return JSON.stringify(toComparable(a)) === JSON.stringify(toComparable(b));
}

/**
 * Switches a filter between series and issues. Each rule moves to the same field on the other side when there is one.
 * The sort goes back to the default, because the two sides do not share sorts
 */
export function convertEntity(filter: Filter, entity: 'series' | 'chapter', catalogue: FieldCatalogue): ConvertedFilter {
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
    if (comparison === 'equal') return 'contains';
    if (comparison === 'notEqual') return 'notContains';
  }
  if (valueType === 'date' || valueType === 'year') {
    if (comparison === 'greaterThan') return 'isAfter';
    if (comparison === 'lessThan') return 'isBefore';
  }
  if (valueType === 'days') {
    if (comparison === 'isAfter') return 'greaterThan';
    if (comparison === 'isBefore') return 'lessThan';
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
    if (child.type === 'rule') return [child];

    const edited = editNode(child, id, edit);
    changed ||= edited !== child;
    return [edited];
  });

  return changed ? {...group, children} : group;
}

function mapRules(group: FilterGroup, map: (rule: FilterRule) => FilterRule): FilterGroup {
  return {...group, children: group.children.map(child => child.type === 'group' ? mapRules(child, map) : map(child))};
}

function toComparable(filter: Filter) {
  const node = (n: FilterNode): unknown => n.type === 'group'
    ? [n.op, n.children.map(node)]
    : [n.field, n.comparison, n.value];

  return [
    filter.entity,
    node(filter.root),
    filter.sort ? [filter.sort.field, filter.sort.isAscending] : null,
    filter.limit,
    filter.collapseSeriesRelationships ?? null,
  ];
}
