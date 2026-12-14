using Microsoft.AspNetCore.Antiforgery;

namespace CGMS.API.Security;

internal sealed class CsrfValidationFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (!await antiforgery.IsRequestValidAsync(context.HttpContext))
        {
            return TypedResults.BadRequest(new { Error = "A valid CSRF token is required." });
        }

        return await next(context);
    }
}
