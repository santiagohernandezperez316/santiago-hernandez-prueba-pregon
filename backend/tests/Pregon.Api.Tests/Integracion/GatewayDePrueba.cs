using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Pregon.Api.Tests.Integracion;

public static class GatewayDePrueba
{
    public const string Emisor = "https://gateway.pregon.test";
    public const string Audiencia = "pregon-api";
    public const string AsesorPorDefecto = "asesor-pruebas";
    public static readonly SymmetricSecurityKey Llave = new(Encoding.UTF8.GetBytes("llave-de-prueba-de-al-menos-32-bytes!!"));

    public static void Configurar(IWebHostBuilder builder)
    {
        builder.UseSetting("Auth:Authority", Emisor);
        builder.UseSetting("Auth:Audience", Audiencia);
        builder.ConfigureServices(s => s.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o =>
        {
            o.Authority = null;
            o.ConfigurationManager = null;
            o.TokenValidationParameters.ValidIssuer = Emisor;
            o.TokenValidationParameters.IssuerSigningKey = Llave;
        }));
    }

    public static string Token(
        string asesor = AsesorPorDefecto,
        string emisor = Emisor,
        string audiencia = Audiencia,
        SecurityKey? llave = null,
        DateTime? expira = null,
        bool conExpiracion = true)
    {
        var ahora = DateTime.UtcNow;
        var vence = expira ?? ahora.AddMinutes(5);
        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = conExpiracion }.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = emisor,
            Audience = audiencia,
            Subject = new ClaimsIdentity([new Claim("sub", asesor)]),
            IssuedAt = conExpiracion ? vence.AddMinutes(-10) : null,
            NotBefore = conExpiracion ? vence.AddMinutes(-10) : null,
            Expires = conExpiracion ? vence : null,
            SigningCredentials = new SigningCredentials(llave ?? Llave, SecurityAlgorithms.HmacSha256),
        });
    }
}
