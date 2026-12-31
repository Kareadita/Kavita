import {RedirectCommand, ResolveFn, Router} from "@angular/router";
import {inject} from "@angular/core";
import {catchError, map, of} from "rxjs";
import {PersonService} from "../_services/person.service";
import {Person} from "../_models/metadata/person";

export const personResolver: ResolveFn<Person> = (route, state) => {
  const personService = inject(PersonService);
  const router = inject(Router);

  const redirectHome = new RedirectCommand(router.parseUrl('/home'));

  const personName = route.parent?.paramMap.get('name') || route.paramMap.get('name');

  if (!personName) {
    console.error('Person Name not found in route params');
    return redirectHome;
  }

  return personService.get(personName).pipe(
    map(person => person ?? redirectHome),
    catchError(() => of(redirectHome))
  );
};
