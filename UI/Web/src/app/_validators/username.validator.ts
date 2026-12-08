import {pattern, SchemaPathTree} from '@angular/forms/signals';

// Must match AccountService.AllowedUsernameRegexAttr and Identity's AllowedUserNameCharacters on the server
export const allowedUsernameCharacters = 'abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._@+/';
const allowedUsernameRegex = /^[a-zA-Z0-9\-._@+/]*$/;

/**
 * Username may only contain allowedUsernameCharacters. Exports kind `pattern`
 * @param field
 */
export function usernameValidator(field: SchemaPathTree<string>) {
  pattern(field, allowedUsernameRegex);
}
