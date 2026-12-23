using AlephMapper;
using Kavita.Models.DTOs.Person;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Person;

namespace Kavita.Models.Mappers;

internal static partial class ChapterPeopleMapper
{
    public static PersonDto ChapterToPersonDto(ChapterPeople chapterPeople) =>
        chapterPeople.Person.ToPersonDto();

    [Projectable]
    public static PersonWithRoleInternalDto ChapterPeopleToPersonWithRole(ChapterPeople chapterPeople) =>
        new PersonWithRoleInternalDto
        {
            Person = chapterPeople.Person.ToPersonDto(),
            Role = chapterPeople.Role
        };

    internal class PersonWithRoleInternalDto
    {
        public PersonDto Person { get; set; } = null!;
        public PersonRole Role { get; set; }
    }
}
