using Microsoft.AspNetCore.Hosting;
using Pregon.Api.Tests.Dominio;

namespace Pregon.Api.Tests.Integracion;

public sealed class VersionPoliticaTests(PostgresFixture postgres) : IntegracionBase(postgres)
{
    [Fact]
    public void Los_vectores_compartidos_usan_la_version_vigente_de_la_configuracion()
    {
        Assert.Equal(Politica.Vigente, CasosValidacion.VersionVigente);
        Assert.Equal(Politica.Vigente, CasosValidacion.Obtener("valido: base").Cuerpo["versionPolitica"]!.GetValue<string>());
        Assert.NotEqual(Politica.Anterior, Politica.Vigente);
    }

    [Fact]
    public async Task El_seed_tiene_la_version_vigente_con_su_texto_corto()
    {
        var texto = await ConsultarUnoAsync<string?>(
            "SELECT texto_corto FROM politica WHERE version = @version", new { version = Politica.Vigente });

        Assert.NotNull(texto);
        Assert.EndsWith(Politica.Vigente, texto);
    }

    [Fact]
    public void La_API_no_arranca_si_la_version_vigente_no_existe_en_la_tabla_politica()
    {
        using var fabrica = CrearFabrica("Testing", b =>
        {
            GatewayDePrueba.Configurar(b);
            b.UseSetting("Politica:VersionVigente", "PT-NO-EXISTE");
        });

        var error = Assert.Throws<InvalidOperationException>(() => fabrica.CreateClient());
        Assert.Contains("PT-NO-EXISTE", error.Message);
        Assert.Contains("tabla politica", error.Message);
    }
}
