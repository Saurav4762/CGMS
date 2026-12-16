using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CGMS.API.Security;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class ValidateCsrfAttribute : TypeFilterAttribute
{
    public ValidateCsrfAttribute() : base(typeof(CsrfValidationFilter)) { }
}

internal sealed class CsrfValidationFilter(IAntiforgery antiforgery) : IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        if (!await antiforgery.IsRequestValidAsync(context.HttpContext))
        {
            context.Result = new BadRequestObjectResult(new { Error = "A valid CSRF token is required." });
            return;
        }

        await next();
    }
}
