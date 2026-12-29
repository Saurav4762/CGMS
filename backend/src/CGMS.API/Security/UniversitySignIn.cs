using CGMS.Application.Features.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace CGMS.API.Security;

internal sealed class UniversitySignIn
{
    public const string Scheme = "University";
    private const string FailurePath = "/?universitySignIn=failed";
    public bool Enabled { get; init; }
    public string Authority { get; init; } = "";
    public string Issuer { get; init; } = "";
    public string ClientId { get; init; } = "";
    public string ClientSecret { get; init; } = "";
    public string EligibilityClaim { get; init; } = "";
    public string EligibilityValue { get; init; } = "";

    public static UniversitySignIn Read(IConfiguration configuration)
    {
        var settings = configuration.GetSection("UniversitySso").Get<UniversitySignIn>() ?? new();
        if (settings.Enabled && (!IsHttpsUrl(settings.Authority) || !IsHttpsUrl(settings.Issuer) ||
            settings.Issuer.Length > 500 || string.IsNullOrWhiteSpace(settings.ClientId) ||
            string.IsNullOrWhiteSpace(settings.ClientSecret) || string.IsNullOrWhiteSpace(settings.EligibilityClaim) ||
            string.IsNullOrWhiteSpace(settings.EligibilityValue)))
        {
            throw new InvalidOperationException("Configure UniversitySso with HTTPS authority and issuer, client credentials, and an eligibility claim and value.");
        }
        return settings;
    }

    public void Configure(OpenIdConnectOptions options)
    {
        options.Authority = Authority;
        options.ClientId = ClientId;
        options.ClientSecret = ClientSecret;
        options.CallbackPath = "/api/auth/university/callback";
        options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.ResponseType = OpenIdConnectResponseType.Code;
        options.UsePkce = true;
        options.MapInboundClaims = false;
        options.RequireHttpsMetadata = true;
        options.Scope.Add("email");

        options.Events.OnTokenValidated = context =>
        {
            if (context.SecurityToken.Issuer != Issuer ||
                context.Principal?.HasClaim(EligibilityClaim, EligibilityValue) != true)
            {
                context.Fail("University eligibility could not be verified.");
            }
            return Task.CompletedTask;
        };
        // Provision only after the remote handler finishes validating the complete sign-in response.
        options.Events.OnTicketReceived = async context =>
        {
            var subject = context.Principal?.FindFirst("sub")?.Value;
            var email = context.Principal?.FindFirst("email")?.Value;
            var displayName = context.Principal?.FindFirst("name")?.Value;
            if (subject is not { Length: > 0 and <= 255 } || subject.Contains('\0') ||
                context.Principal?.FindAll("email_verified").Any(claim =>
                    !string.Equals(claim.Value, "true", StringComparison.OrdinalIgnoreCase)) == true)
            {
                context.HandleResponse();
                context.Response.Redirect(FailurePath);
                return;
            }

            var service = context.HttpContext.RequestServices.GetRequiredService<UniversityProvisioningService>();
            var account = await service.SignInAsync(Issuer, subject, email, displayName, context.HttpContext.RequestAborted);
            if (account is null)
            {
                context.HandleResponse();
                context.Response.Redirect(FailurePath);
                return;
            }

            if (context.Properties?.Items.TryGetValue(TabCookieManager.TabKey, out var tab) == true)
                context.HttpContext.Items[TabCookieManager.TabKey] = TabCookieManager.Normalize(tab);
            context.Principal = AccountSession.CreatePrincipal(account, university: true);
        };
        options.Events.OnRemoteFailure = context =>
        {
            context.HandleResponse();
            context.Response.Redirect(FailurePath);
            return Task.CompletedTask;
        };
    }

    private static bool IsHttpsUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment);
}
