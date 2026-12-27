import {createRule} from '../../_helpers/filter-tree';
import {ChapterFieldKey} from '../../_models/metadata/v3/chapter-field-key';
import {FilterEntity} from '../../_models/metadata/v3/filter-entity';
import {FilterRuleComparison} from '../../_models/metadata/v3/filter-rule';
import {SeriesFieldKey} from '../../_models/metadata/v3/series-field-key';

/** What limits each list on a person's page to that person, in any role */
export function personScopes(personId: number) {
  return {
    [FilterEntity.Series]: [createRule(SeriesFieldKey.People, FilterRuleComparison.Contains, `${personId}`)],
    [FilterEntity.Chapter]: [createRule(ChapterFieldKey.People, FilterRuleComparison.Contains, `${personId}`)],
  };
}
