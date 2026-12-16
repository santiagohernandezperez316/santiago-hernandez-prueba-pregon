using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Npgsql;

namespace Pregon.Api.Tests.Integracion;

public sealed class CredencialesTests(PostgresFixture postgres) : IntegracionBase(postgres)
{
    private string CadenaAppSinClave() => new NpgsqlConnectionStringBuilder(CadenaConexionApp) { Password = null }.ConnectionString;

    [Fact]
    public async Task La_contrasena_de_pregon_app_se_toma_de_PREGON_APP_PASSWORD_si_la_cadena_no_la_trae()
    {
        var clave = new NpgsqlConnectionStringBuilder(CadenaConexionApp).Password;
        await using var fabrica = CrearFabrica("Testing", b =>
        {
            GatewayDePrueba.Configurar(b);
            b.UseSetting("ConnectionStrings:Pregon", CadenaAppSinClave());
            b.UseSetting("PREGON_APP_PASSWORD", clave);
        });
        using var cliente = fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GatewayDePrueba.Token());

        var r = await cliente.GetAsync("/api/v1/campanas/NAV-2026/prospectos");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Fact]
    public void La_API_no_arranca_sin_contrasena_de_pregon_app()
    {
        using var fabrica = CrearFabrica("Testing", b =>
        {
            GatewayDePrueba.Configurar(b);
            b.UseSetting("ConnectionStrings:Pregon", CadenaAppSinClave());
            b.UseSetting("PREGON_APP_PASSWORD", "");
        });

        var error = Assert.Throws<InvalidOperationException>(() => fabrica.CreateClient());
        Assert.Contains("PREGON_APP_PASSWORD", error.Message);
    }
}
