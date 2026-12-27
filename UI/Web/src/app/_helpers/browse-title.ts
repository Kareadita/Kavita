import {inject, Signal} from '@angular/core';
import {toObservable, toSignal} from '@angular/core/rxjs-interop';
import {Observable, of, switchMap} from 'rxjs';
import {catchError, map} from 'rxjs/operators';
import {FilterOptionSource} from '../_models/metadata/v3/field-definition';
import {Filter} from '../_models/metadata/v3/filter';
import {FilterEntity} from '../_models/metadata/v3/filter-entity';
import {FilterNodeType} from '../_models/metadata/v3/filter-node-type';
import {FilterRule, FilterRuleComparison} from '../_models/metadata/v3/filter-rule';
import {BrowseTitlePipe} from '../_pipes/browse-title.pipe';
import {FilterV3Service} from '../_services/filter-v3.service';
import {getListValues, getUsableFields} from './filter-tree';

const browseTitlePipe = new BrowseTitlePipe();

/** Names a page after the one genre, tag or person it shows. Empty for any other filter. Call it where inject() works */
export function browseTitle(filter: Signal<Filter>): Signal<string> {
  const filterService = inject(FilterV3Service);
  return toSignal(toObservable(filter).pipe(switchMap(value => loadTitle(filterService, value))), {initialValue: ''});
}

function loadTitle(filterService: FilterV3Service, filter: Filter): Observable<string> {
  const children = filter.root.children;
  const rule = children[0];
  if (children.length !== 1 || rule.type !== FilterNodeType.Rule) return of('');

  const isList = rule.comparison === FilterRuleComparison.Contains && getListValues(rule).length === 1;
  if (!isList && rule.comparison !== FilterRuleComparison.Equal) return of('');
  // Only fields with a browse title are worth a request
  if (browseTitlePipe.transform(rule.field, rule.value) === '') return of('');

  return loadValueLabel(filterService, filter.entity, rule).pipe(
    map(label => label ? browseTitlePipe.transform(rule.field, label) : ''),
    catchError(() => of('')),
  );
}

function loadValueLabel(filterService: FilterV3Service, entity: FilterEntity, rule: FilterRule): Observable<string | undefined> {
  return filterService.getCatalogue().pipe(switchMap(catalogue => {
    const options = getUsableFields(catalogue, entity).get(rule.field)?.options;

    switch (options?.source) {
      case FilterOptionSource.Search:
        return filterService.getOptions({field: rule.field, ids: [rule.value]}).pipe(map(page => page.result[0]?.label));
      case FilterOptionSource.Inline:
        return of(options.values.find(option => option.value === rule.value)?.label);
      default:
        return of(rule.value);
    }
  }));
}
