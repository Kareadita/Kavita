import {HttpClient, HttpParams} from '@angular/common/http';
import {inject, Injectable} from '@angular/core';
import {map} from 'rxjs/operators';
import {environment} from '../../environments/environment';
import {UtilityService} from '../shared/_services/utility.service';
import {Person, PersonRole} from '../_models/metadata/person';
import {PaginatedResult} from '../_models/pagination';
import {ReadingList, ReadingListCast, ReadingListInfo, ReadingListItem} from '../_models/reading-list/reading-list';
import {TextResonse} from '../_types/text-response';
import {AccountService} from './account.service';

@Injectable({
  providedIn: 'root'
})
export class ReadingListService {
  private httpClient = inject(HttpClient);
  private utilityService = inject(UtilityService);
  private readonly accountService = inject(AccountService);

  baseUrl = environment.apiUrl;

  getReadingList(readingListId: number) {
    return this.httpClient.get<ReadingList | null>(this.baseUrl + 'readinglist?readingListId=' + readingListId);
  }

  getReadingLists(includePromoted: boolean = true, sortByLastModified: boolean = false, pageNum?: number, itemsPerPage?: number) {
    let params = new HttpParams();
    params = this.utilityService.addPaginationIfExists(params, pageNum, itemsPerPage);

    return this.httpClient.post<PaginatedResult<ReadingList[]>>(this.baseUrl + 'readinglist/lists?includePromoted=' + includePromoted
    + '&sortByLastModified=' + sortByLastModified, {}, {observe: 'response', params}).pipe(
      map((response: any) => {
        return this.utilityService.createPaginatedResult(response, new PaginatedResult<ReadingList[]>());
      })
    );
  }

  getReadingListsForSeries(seriesId: number) {
    return this.httpClient.get<ReadingList[]>(this.baseUrl + 'readinglist/lists-for-series?seriesId=' + seriesId);
  }

  getReadingListsForChapter(chapterId: number) {
    return this.httpClient.get<ReadingList[]>(this.baseUrl + 'readinglist/lists-for-chapter?chapterId=' + chapterId);
  }

  getListItems(readingListId: number) {
    return this.httpClient.get<ReadingListItem[]>(this.baseUrl + 'readinglist/items?readingListId=' + readingListId);
  }

  createList(title: string) {
    return this.httpClient.post<ReadingList>(this.baseUrl + 'readinglist/create', {title});
  }

  update(model: {readingListId: number, title?: string, summary?: string, promoted: boolean, tags: string[]}) {
    return this.httpClient.post<ReadingList>(this.baseUrl + 'readinglist/update', model);
  }

  updateByMultiple(readingListId: number, seriesId: number, volumeIds: Array<number>,  chapterIds?: Array<number>) {
    return this.httpClient.post(this.baseUrl + 'readinglist/update-by-multiple', {readingListId, seriesId, volumeIds, chapterIds}, TextResonse);
  }

  updateByMultipleSeries(readingListId: number, seriesIds: Array<number>) {
    return this.httpClient.post(this.baseUrl + 'readinglist/update-by-multiple-series', {readingListId, seriesIds}, TextResonse);
  }

  updateBySeries(readingListId: number, seriesId: number) {
    return this.httpClient.post(this.baseUrl + 'readinglist/update-by-series', {readingListId, seriesId}, TextResonse);
  }

  updateByVolume(readingListId: number, seriesId: number, volumeId: number) {
    return this.httpClient.post(this.baseUrl + 'readinglist/update-by-volume', {readingListId, seriesId, volumeId}, TextResonse);
  }

  updateByChapter(readingListId: number, seriesId: number, chapterId: number) {
    return this.httpClient.post(this.baseUrl + 'readinglist/update-by-chapter', {readingListId, seriesId, chapterId}, TextResonse);
  }

  delete(readingListId: number) {
    return this.httpClient.delete(this.baseUrl + 'readinglist?readingListId=' + readingListId, TextResonse);
  }


  updatePosition(readingListId: number, readingListItemId: number, fromPosition: number, toPosition: number) {
    return this.httpClient.post(this.baseUrl + 'readinglist/update-position', {readingListId, readingListItemId, fromPosition, toPosition}, TextResonse);
  }

  /** Stores a new order for the whole list */
  updateOrder(readingListId: number, readingListItemIds: number[]) {
    return this.httpClient.post<void>(this.baseUrl + 'readinglist/update-order', {readingListId, readingListItemIds});
  }

  deleteItem(readingListId: number, readingListItemId: number) {
    return this.httpClient.post(this.baseUrl + 'readinglist/delete-item', {readingListId, readingListItemId}, TextResonse);
  }

  removeRead(readingListId: number) {
    return this.httpClient.post<string>(this.baseUrl + 'readinglist/remove-read?readingListId=' + readingListId, {}, TextResonse);
  }

  /** An admin can change every list */
  canEdit(readingList: ReadingList) {
    return !this.accountService.hasReadOnlyRole() && (this.accountService.hasAdminRole() || this.isOwner(readingList));
  }

  /** Not even an admin can promote someone else's list */
  canPromote(readingList: ReadingList) {
    return !this.accountService.hasReadOnlyRole() && this.accountService.hasPromoteRole() && this.isOwner(readingList);
  }

  /** Unlike the delete on a single list, delete-multiple only removes the user's own lists, also for an admin */
  canBulkDelete(readingList: ReadingList) {
    return !this.accountService.hasReadOnlyRole() && this.isOwner(readingList);
  }

  private isOwner(readingList: ReadingList) {
    return readingList.ownerUserName === this.accountService.currentUser()?.username;
  }

  nameExists(name: string) {
    return this.httpClient.get<boolean>(this.baseUrl + 'readinglist/name-exists?name=' + name);
  }

  getPeople(readingListId: number, role: PersonRole) {
    return this.httpClient.get<Array<Person>>(this.baseUrl + `readinglist/people?readingListId=${readingListId}&role=${role}`);
  }

  getAllPeople(readingListId: number) {
    return this.httpClient.get<ReadingListCast>(this.baseUrl + `readinglist/all-people?readingListId=${readingListId}`);
  }


  getReadingListInfo(readingListId: number) {
    return this.httpClient.get<ReadingListInfo>(this.baseUrl + `readinglist/info?readingListId=${readingListId}`);
  }


  promoteMultipleReadingLists(listIds: Array<number>, promoted: boolean) {
    return this.httpClient.post(this.baseUrl + 'readinglist/promote-multiple', {readingListIds: listIds, promoted}, TextResonse);
  }

  deleteMultipleReadingLists(listIds: Array<number>) {
    return this.httpClient.post(this.baseUrl + 'readinglist/delete-multiple', {readingListIds: listIds}, TextResonse);
  }

  refreshCover(readingListId: number) {
    return this.httpClient.post(this.baseUrl + 'readinglist/regenerate-cover?readingListId=' + readingListId, {});
  }

}
