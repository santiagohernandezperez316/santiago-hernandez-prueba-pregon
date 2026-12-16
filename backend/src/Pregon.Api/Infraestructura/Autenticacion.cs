using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace Pregon.Api.Infraestructura;

public static class Autenticacion
{
    public const string ClaveAuthority = "Auth:Authority";
    public const string ClaveAudience = "Auth:Audience";
    public static readonly TimeSpan ToleranciaDeReloj = TimeSpan.FromSeconds(30);

    public static bool Activa(IConfiguration configuracion) =>
        !string.IsNullOrWhiteSpace(configuracion[ClaveAuthority]);

    public static IServiceCollection AddAutenticacionGateway(
        this IServiceCollection services, IConfiguration configuracion, IHostEnvironment entorno)
    {
        var authority = configuracion[ClaveAuthority];
        var audience = configuracion[ClaveAudience];
        var completa = !string.IsNullOrWhiteSpace(authority) && !string.IsNullOrWhiteSpace(audience);
        var vacia = string.IsNullOrWhiteSpace(authority) && string.IsNullOrWhiteSpace(audience);

        if (vacia && entorno.IsDevelopment()) return services;
        if (!completa)
            throw new InvalidOperationException(
                $"La API no arranca sin autenticación: configure {ClaveAuthority} y {ClaveAudience} " +
                $"(variables Auth__Authority y Auth__Audience). Solo en Development pueden quedar ambas vacías. Entorno: {entorno.EnvironmentName}.");

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.Authority = authority;
                o.Audience = audience;
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidAudience = audience,
                    ValidateIssuerSigningKey = true,
                    RequireSignedTokens = true,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    ClockSkew = ToleranciaDeReloj,
                };
            });
        services.AddAuthorization(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        return services;
    }

    public static WebApplication UseAutenticacionGateway(this WebApplication app)
    {
        if (!Activa(app.Configuration)) return app;
        app.UseAuthentication();
        app.UseAuthorization();
        return app;
    }
}
