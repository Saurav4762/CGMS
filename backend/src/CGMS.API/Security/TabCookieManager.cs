using Microsoft.AspNetCore.Authentication.Cookies;
using CGMS.Infrastructure.Persistence;

namespace CGMS.API.Security;

internal sealed class TabCookieManager : ICookieManager
{
    internal const string TabKey = "cgmsTab";
    private readonly ChunkingCookieManager cookies = new();

    internal static string? Normalize(string? value) =>
        Guid.TryParseExact(value, "N", out var id) ? id.ToString("N") : null;

    private static string? Tab(HttpContext context) =>
        context.Items.TryGetValue(TabKey, out var callbackTab) ? callbackTab as string :
        context.Request.Headers.TryGetValue("X-CGMS-Tab", out var header) ? Normalize(header.ToString()) :
        Normalize(context.Request.Query[TabKey].ToString());

    private static string Name(HttpContext context, string name)
    {
        if (context.RequestServices.GetRequiredService<OrganizationScope>().Slug is { } slug)
            name = $"{name}.org-{slug}";
        return Tab(context) is { } tab ? $"{name}.{tab}" : name;
    }

    public string? GetRequestCookie(HttpContext context, string key) => cookies.GetRequestCookie(context, Name(context, key));

    public void AppendResponseCookie(HttpContext context, string key, string? value, CookieOptions options)
    {
        if (Tab(context) is not null) options.MaxAge = AccountSession.IdleTimeout;
        cookies.AppendResponseCookie(context, Name(context, key), value, options);
    }

    public void DeleteCookie(HttpContext context, string key, CookieOptions options) =>
        cookies.DeleteCookie(context, Name(context, key), options);
}
