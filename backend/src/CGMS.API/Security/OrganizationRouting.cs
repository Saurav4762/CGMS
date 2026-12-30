using System.Text.RegularExpressions;
using CGMS.Infrastructure.Persistence;

namespace CGMS.API.Security;

internal static partial class OrganizationRouting
{
    [GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex SlugPattern();

    internal static bool IsValidSlug(string slug) => slug.Length is >= 2 and <= 48 && SlugPattern().IsMatch(slug);

    internal static async Task RouteAsync(HttpContext context, RequestDelegate next)
    {
        if (!context.Request.Path.StartsWithSegments("/api/org", out var remaining))
        {
            await next(context);
            return;
        }

        var path = remaining.Value ?? "";
        var separator = path.Length > 1 ? path.IndexOf('/', 1) : -1;
        var slug = separator > 1 ? path[1..separator] : "";
        var destination = separator > 1 ? new PathString(path[separator..]) : PathString.Empty;
        if (!IsValidSlug(slug) || destination.StartsWithSegments("/auth/university", out var universityPath) && universityPath.HasValue ||
            destination.StartsWithSegments("/demo") || destination.StartsWithSegments("/super-admin"))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var registry = context.RequestServices.GetRequiredService<OrganizationRegistry>();
        var organization = await registry.FindAsync(slug, context.RequestAborted);
        if (organization is not { Ready: true })
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        context.RequestServices.GetRequiredService<OrganizationScope>()
            .Set(organization.Slug, organization.Name, organization.DatabaseName);
        context.Request.Path = new PathString("/api").Add(destination);
        await next(context);
    }
}
