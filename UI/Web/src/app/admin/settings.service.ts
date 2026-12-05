import {HttpClient, httpResource} from '@angular/common/http';
import {inject, Injectable, Signal} from '@angular/core';
import {map, of} from 'rxjs';
import {environment} from '../../environments/environment';
import {TextResonse} from '../_types/text-response';
import {ServerSettings} from './_models/server-settings';
import {MetadataSettings} from "./_models/metadata-settings";
import {MetadataMappingsExport} from "./manage-metadata-mappings/manage-metadata-mappings.component";
import {FieldMappingsImportResult, ImportSettings} from "../_models/import-field-mappings";
import {AuthorityValidationResult, OidcPublicConfig} from "./_models/oidc-config";
import {RunMetadataMappingsRequest} from "../_models/metadata/run-metadata-mappings-request";
import {KepubifyStatus} from "./_models/kepubify-status";
import {KoboServerDefaults} from "../_models/kobo/kobo-server-defaults";

/**
 * Used only for the Test Email Service call
 */
export interface EmailTestResult {
  successful: boolean;
  errorMessage: string;
  emailAddress: string;
}

@Injectable({
  providedIn: 'root'
})
export class SettingsService {
  private http = inject(HttpClient);


  baseUrl = environment.apiUrl;

  getHostname() {
    return this.http.get<string>(`${this.baseUrl}settings/hostname`, TextResonse);
  }

  getServerSettings() {
    return this.http.get<ServerSettings>(this.baseUrl + 'settings');
  }

  getPublicOidcConfig() {
    return this.http.get<OidcPublicConfig>(this.baseUrl + "settings/oidc");
  }

  getMetadataSettings() {
    return this.http.get<MetadataSettings>(this.baseUrl + 'settings/metadata-settings');
  }
  updateMetadataSettings(model: MetadataSettings) {
    return this.http.post<MetadataSettings>(this.baseUrl + 'settings/metadata-settings', model);
  }

  runMetadataMappings(request: RunMetadataMappingsRequest) {
    return this.http.post(this.baseUrl + 'settings/run-metadata-mappings', request);
  }

  importFieldMappings(data: MetadataMappingsExport, settings: ImportSettings) {
    const body = {
      data: data,
      settings: settings,
    }
    return this.http.post<FieldMappingsImportResult>(this.baseUrl + 'settings/import-field-mappings', body);
  }

  updateServerSettings(model: ServerSettings) {
    return this.http.post<ServerSettings>(this.baseUrl + 'settings', model);
  }

  resetServerSettings() {
    return this.http.post<ServerSettings>(this.baseUrl + 'settings/reset', {});
  }

  resetIPAddressesSettings() {
    return this.http.post<ServerSettings>(this.baseUrl + 'settings/reset-ip-addresses', {});
  }

  resetBaseUrl() {
    return this.http.post<ServerSettings>(this.baseUrl + 'settings/reset-base-url', {});
  }

  testEmailServerSettings() {
    return this.http.post<EmailTestResult>(this.baseUrl + 'settings/test-email-url', {});
  }

  isEmailSetup(forDevice: boolean = false) {
    return this.http.get<string>(this.baseUrl + 'settings/is-email-setup?forDevice=' + forDevice, TextResonse).pipe(map(d => d == "true"));
  }

  getTaskFrequencies() {
    return this.http.get<string[]>(this.baseUrl + 'settings/task-frequencies');
  }

  getLoggingLevels() {
    return this.http.get<string[]>(this.baseUrl + 'settings/log-levels');
  }

  getLibraryTypes() {
    return this.http.get<string[]>(this.baseUrl + 'settings/library-types');
  }

  getOpdsEnabledResource() {
    return httpResource<boolean>(() => this.baseUrl + 'settings/opds-enabled').asReadonly();
  }

  getKoboEnabledResource() {
    return httpResource<boolean>(() => this.baseUrl + 'settings/kobo-enabled').asReadonly();
  }

  getKepubifyStatus() {
    return this.http.get<KepubifyStatus>(this.baseUrl + 'settings/kepubify-supported');
  }

  /**
   * Returns Checking at once. The result comes as a kepubify-checked event
   */
  updateKepubify(enabled: boolean) {
    return this.http.post<KepubifyStatus>(this.baseUrl + 'settings/kepubify', {enabled});
  }

  getKoboDefaults() {
    return this.http.get<KoboServerDefaults>(this.baseUrl + 'settings/kobo-defaults');
  }

  updateKoboDefaults(defaults: KoboServerDefaults) {
    return this.http.post<KoboServerDefaults>(this.baseUrl + 'settings/kobo-defaults', defaults);
  }

  getKoboImageProcessingResource() {
    return httpResource<boolean>(() => this.baseUrl + 'settings/kobo-image-processing').asReadonly();
  }

  clearExternalIds() {
    return this.http.post(this.baseUrl + 'settings/reset-external-ids', {})
  }

  isValidCronExpression(val: string) {
    if (val === '' || val === undefined || val === null) return of(false);
    return this.http.get<string>(this.baseUrl + 'settings/is-valid-cron?cronExpression=' + val, TextResonse).pipe(map(d => d === 'true'));
  }

  validAuthorityRsc(authority: Signal<string | null | undefined>) {
    return httpResource.text(() => ({
      url: this.baseUrl + 'settings/is-valid-authority',
      method: 'POST',
      body: {
        authority: authority()
      },
    }), {
      parse: (value) => parseInt(value) as AuthorityValidationResult,
    }).asReadonly();
  }

}
