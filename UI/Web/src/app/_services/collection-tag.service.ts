import {HttpClient} from '@angular/common/http';
import {inject, Injectable} from '@angular/core';
import {environment} from '../../environments/environment';
import {UserCollection} from '../_models/collection-tag';
import {CollectionRequest} from '../_models/collection/collection-request';
import {TextResonse} from '../_types/text-response';
import {MalStack} from "../_models/collection/mal-stack";
import {AccountService} from "./account.service";

@Injectable({
  providedIn: 'root'
})
export class CollectionTagService {
  private httpClient = inject(HttpClient);
  private accountService = inject(AccountService);


  baseUrl = environment.apiUrl;

  getCollectionById(collectionId: number) {
    return this.httpClient.get<UserCollection>(this.baseUrl + 'collection/single?collectionId=' + collectionId);
  }

  allCollections(request: CollectionRequest = {}) {
    return this.httpClient.get<UserCollection[]>(this.baseUrl + 'collection', {params: {...request}});
  }

  allCollectionsForSeries(seriesId: number, ownedOnly = false) {
    return this.httpClient.get<UserCollection[]>(this.baseUrl + 'collection/all-series?ownedOnly=' + ownedOnly + '&seriesId=' + seriesId);
  }

  updateTag(tag: UserCollection) {
    return this.httpClient.post<UserCollection>(this.baseUrl + 'collection/update', tag);
  }

  promoteMultipleCollections(tags: Array<number>, promoted: boolean) {
    return this.httpClient.post(this.baseUrl + 'collection/promote-multiple', {collectionIds: tags, promoted}, TextResonse);
  }

  updateSeriesForTag(tag: UserCollection, seriesIdsToRemove: Array<number>) {
    return this.httpClient.post(this.baseUrl + 'collection/update-series', {tag, seriesIdsToRemove}, TextResonse);
  }

  addByMultiple(tagId: number, seriesIds: Array<number>, tagTitle: string = '') {
    return this.httpClient.post(this.baseUrl + 'collection/update-for-series', {collectionTagId: tagId, collectionTagTitle: tagTitle, seriesIds}, TextResonse);
  }

  tagNameExists(name: string) {
    return this.httpClient.get<boolean>(this.baseUrl + 'collection/name-exists?name=' + name);
  }

  deleteTag(tagId: number) {
    return this.httpClient.delete<string>(this.baseUrl + 'collection?tagId=' + tagId, TextResonse);
  }

  deleteMultipleCollections(tags: Array<number>) {
    return this.httpClient.post(this.baseUrl + 'collection/delete-multiple', {collectionIds: tags}, TextResonse);
  }

  getMalStacks() {
    return this.httpClient.get<Array<MalStack>>(this.baseUrl + 'collection/mal-stacks');
  }

  canEdit(collection: UserCollection) {
    return !this.accountService.hasReadOnlyRole() && (this.accountService.hasAdminRole() || this.isOwner(collection));
  }

  /** Unlike a reading list, an admin can promote someone else's collection */
  canPromote(collection: UserCollection) {
    return !this.accountService.hasReadOnlyRole()
      && (this.accountService.hasAdminRole() || (this.accountService.hasPromoteRole() && this.isOwner(collection)));
  }

  /** Not even an admin can delete someone else's collection */
  canDelete(collection: UserCollection) {
    return !this.accountService.hasReadOnlyRole() && this.isOwner(collection);
  }

  private isOwner(collection: UserCollection) {
    return collection.owner === this.accountService.currentUser()?.username;
  }

  importStack(stack: MalStack) {
    return this.httpClient.post(this.baseUrl + 'collection/import-stack', stack, TextResonse);
  }
}
