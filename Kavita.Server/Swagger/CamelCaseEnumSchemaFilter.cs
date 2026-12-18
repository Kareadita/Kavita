using System;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Kavita.Models.Helpers;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Kavita.Server.Swagger;

/// <summary>
/// Documents properties that use <see cref="CamelCaseEnumConverter{TEnum}"/> as the strings they send.
/// Swashbuckle ignores a converter set on a property and would list the enum's integers
/// </summary>
public class CamelCaseEnumSchemaFilter : ISchemaFilter
{
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema is not OpenApiSchema { Properties: not null } concrete) return;

        foreach (var property in context.Type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var converter = property.GetCustomAttribute<JsonConverterAttribute>()?.ConverterType;
            if (converter is not { IsGenericType: true }) continue;

            var definition = converter.GetGenericTypeDefinition();
            var isList = definition == typeof(CamelCaseEnumListConverter<>);
            if (definition != typeof(CamelCaseEnumConverter<>) && !isList) continue;

            var name = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            if (!concrete.Properties.TryGetValue(name, out var existing)) continue;

            var names = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Enum = Enum.GetNames(converter.GetGenericArguments()[0])
                    .Select(member => (JsonNode) JsonNamingPolicy.CamelCase.ConvertName(member))
                    .ToList(),
            };

            concrete.Properties[name] = isList
                ? new OpenApiSchema { Type = JsonSchemaType.Array, Items = names, Description = existing.Description }
                : new OpenApiSchema { Type = names.Type, Enum = names.Enum, Description = existing.Description };
        }
    }
}
