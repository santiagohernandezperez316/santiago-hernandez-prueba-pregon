using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.IdentityModel.Tokens;

namespace Pregon.Api.Tests.Integracion;

public sealed class AutenticacionTests(PostgresFixture postgres) : IntegracionBase(postgres)
{
    private static HttpRequestMessage Registro(string? token)
    {
        var m = new HttpRequestMessage(HttpMethod.Post, "/api/v1/prospectos")
        {
            Content = JsonContent.Create(new
            {
                campana = "NAV-2026", nombreCompleto = "Nuevo Prospecto", correo = "nuevo@correo.com",
                celular = "3209988776", fechaNacimiento = "1994-08-21",
                finalidades = new { CONTACTO = true, CORREO = true }, versionPolitica = Politica.Vigente,
            }),
        };
        m.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        m.Headers.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
        return m;
    }

    private async Task AssertRechazado(string? token)
    {
        using var cliente = ClienteSinToken();
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.SendAsync(Registro(token))).StatusCode);
        var listado = new HttpRequestMessage(HttpMethod.Get, "/api/v1/campanas/NAV-2026/prospectos");
        listado.Headers.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.SendAsync(listado)).StatusCode);
        Assert.Equal(5L, await ConsultarUnoAsync<long>("SELECT count(*) FROM autorizacion"));
    }

    [Fact]
    public Task Sin_token_responde_401() => AssertRechazado(null);

    [Fact]
    public Task Token_de_otro_emisor_responde_401() => AssertRechazado(GatewayDePrueba.Token(emisor: "https://otro.emisor.test"));

    [Fact]
    public Task Token_para_otra_audiencia_responde_401() => AssertRechazado(GatewayDePrueba.Token(audiencia: "otra-api"));

    [Fact]
    public Task Token_con_firma_invalida_responde_401() => AssertRechazado(GatewayDePrueba.Token(
        llave: new SymmetricSecurityKey(Encoding.UTF8.GetBytes("otra-llave-distinta-de-al-menos-32-bytes"))));

    [Fact]
    public Task Token_vencido_responde_401() => AssertRechazado(GatewayDePrueba.Token(expira: DateTime.UtcNow.AddMinutes(-5)));

    [Fact]
    public Task Token_sin_vencimiento_responde_401() => AssertRechazado(GatewayDePrueba.Token(conExpiracion: false));

    [Fact]
    public Task Token_sin_firma_responde_401() => AssertRechazado(
        string.Join('.', GatewayDePrueba.Token().Split('.')[..2]) + ".");

    [Fact]
    public async Task Con_token_valido_guarda_el_id_del_asesor_en_cada_manifestacion()
    {
        var r = await Cliente.SendAsync(Registro(GatewayDePrueba.Token("CC-114")));

        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        Assert.Equal(2L, await ConsultarUnoAsync<long>(
            "SELECT count(*) FROM autorizacion WHERE prospecto_id = 1004 AND asesor_id = 'CC-114'"));
    }

    [Theory]
    [InlineData("Production", "", "")]
    [InlineData("Testing", "", "")]
    [InlineData("Production", "https://gateway.pregon.test", "")]
    [InlineData("Production", "", "pregon-api")]
    [InlineData("Development", "https://gateway.pregon.test", "")]
    public void Fuera_de_Development_o_con_configuracion_incompleta_la_API_no_arranca(string entorno, string authority, string audience)
    {
        using var fabrica = CrearFabrica(entorno, b =>
        {
            b.UseSetting("Auth:Authority", authority);
            b.UseSetting("Auth:Audience", audience);
        });

        var error = Assert.Throws<InvalidOperationException>(() => fabrica.CreateClient());
        Assert.Contains("Auth:Authority", error.Message);
        Assert.Contains("Auth:Audience", error.Message);
    }

    [Fact]
    public async Task En_Development_sin_configuracion_arranca_sin_exigir_token()
    {
        using var fabrica = CrearFabrica("Development", b =>
        {
            b.UseSetting("Auth:Authority", "");
            b.UseSetting("Auth:Audience", "");
        });
        using var cliente = fabrica.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/api/v1/campanas/VERANO-26/prospectos")).StatusCode);
    }
}
