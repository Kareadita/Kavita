using System;
using System.Threading.Tasks;
using Kavita.API.Services;
using Kavita.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kavita.Server.Attributes;

/// <summary>
/// Returns a localized 400 when a smart filter is invalid, too large, or not supported
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public class SmartFilterErrorsAttribute : ExceptionFilterAttribute
{
    public override async Task OnExceptionAsync(ExceptionContext context)
    {
        var key = context.Exception switch
        {
            KavitaException ex => ex.Message,
            // System.Text.Json throws this, not JsonException, for a rule or group sent without "type"
            NotSupportedException => "smart-filter-invalid",
            _ => null,
        };
        if (key == null) return;

        if (context.Exception is NotSupportedException)
        {
            context.HttpContext.RequestServices.GetRequiredService<ILogger<SmartFilterErrorsAttribute>>()
                .LogWarning(context.Exception, "Smart filter request could not be read");
        }

        var localizationService = context.HttpContext.RequestServices.GetRequiredService<ILocalizationService>();
        context.Result = new BadRequestObjectResult(await localizationService.TranslateAsync(key));
        context.ExceptionHandled = true;
    }
}
