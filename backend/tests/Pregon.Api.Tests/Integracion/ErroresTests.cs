using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Pregon.Api.Tests.Integracion;

public sealed class ErroresTests(PostgresFixture postgres) : IntegracionBase(postgres)
{
    private static HttpRequestMessage RegistroDeMaria() => new(HttpMethod.Post, "/api/v1/prospectos")
    {
        Content = JsonContent.Create(new
        {
            campana = "NAV-2026", nombreCompleto = "María Fernanda Ríos Gómez", correo = "mfrios@correo.com",
            celular = "3209988776", fechaNacimiento = "1994-08-21",
            finalidades = new { CONTACTO = true, CORREO = false }, versionPolitica = Politica.Vigente,
        }),
        Headers = { { "Idempotency-Key", Guid.NewGuid().ToString() } },
    };

    private static async Task AssertErrorInterno(HttpResponseMessage r)
    {
        Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
        Assert.Equal("no-store", r.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("application/json", r.Content.Headers.ContentType?.MediaType);

        var texto = await r.Content.ReadAsStringAsync();
        var error = Assert.Single(JsonNode.Parse(texto)!["errores"]!.AsArray())!;
        Assert.Null(error["campo"]);
        Assert.Equal("ERROR_INTERNO", error["codigo"]!.GetValue<string>());
        Assert.False(string.IsNullOrWhiteSpace(error["mensaje"]!.GetValue<string>()));

        Assert.DoesNotContain("mfrios", texto);
        Assert.DoesNotContain("3209988776", texto);
        Assert.DoesNotContain("prospecto", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Exception", texto);
    }

    [Fact]
    public async Task Error_inesperado_en_el_listado_responde_500_controlado_y_no_store()
    {
        await EjecutarAsync("ALTER TABLE prospecto RENAME TO prospecto_fuera_de_servicio");

        await AssertErrorInterno(await Cliente.GetAsync("/api/v1/campanas/NAV-2026/prospectos"));
    }

    [Fact]
    public async Task Error_inesperado_en_el_registro_responde_500_sin_datos_personales()
    {
        await EjecutarAsync("ALTER TABLE prospecto RENAME TO prospecto_fuera_de_servicio");

        await AssertErrorInterno(await Cliente.SendAsync(RegistroDeMaria()));
    }
}
