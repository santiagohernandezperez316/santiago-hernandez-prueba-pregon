using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Npgsql;

namespace Pregon.Api.Tests.Integracion;

public static class Lentitud
{
    public static async Task<NpgsqlConnection> BloquearProspectoAsync(string cadenaConexion)
    {
        var conexion = new NpgsqlConnection(cadenaConexion);
        await conexion.OpenAsync();
        await using var bloqueo = new NpgsqlCommand("BEGIN; LOCK TABLE prospecto IN ACCESS EXCLUSIVE MODE", conexion);
        await bloqueo.ExecuteNonQueryAsync();
        return conexion;
    }

    public static async Task<(string Codigo, string? Campo)> ErrorUnicoAsync(HttpResponseMessage r)
    {
        var error = Assert.Single(JsonNode.Parse(await r.Content.ReadAsStringAsync())!["errores"]!.AsArray())!;
        return (error["codigo"]!.GetValue<string>(), error["campo"]?.GetValue<string>());
    }
}

public sealed class TimeoutsTests(PostgresFixture postgres) : IntegracionBase(postgres)
{
    [Fact]
    public async Task Consulta_bloqueada_responde_504_controlado_antes_del_presupuesto_de_la_API()
    {
        await using var bloqueo = await Lentitud.BloquearProspectoAsync(CadenaConexion);

        var reloj = Stopwatch.StartNew();
        var r = await Cliente.GetAsync("/api/v1/campanas/NAV-2026/prospectos");
        reloj.Stop();

        Assert.Equal(HttpStatusCode.GatewayTimeout, r.StatusCode);
        Assert.Equal(("TIEMPO_AGOTADO", null), await Lentitud.ErrorUnicoAsync(r));
        Assert.Equal("no-store", r.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.InRange(reloj.Elapsed, TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(4.5));
    }

    [Fact]
    public async Task Peticion_cancelada_por_el_cliente_cancela_el_comando_en_la_BD()
    {
        await using var bloqueo = await Lentitud.BloquearProspectoAsync(CadenaConexion);
        using var cancelacion = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Cliente.GetAsync("/api/v1/campanas/NAV-2026/prospectos", cancelacion.Token));

        var limite = Stopwatch.StartNew();
        long activas;
        do
        {
            activas = await ConsultarUnoAsync<long>("""
                SELECT count(*) FROM pg_stat_activity
                 WHERE datname = current_database() AND state = 'active'
                   AND query LIKE '%FROM prospecto%campana_origen%' AND pid <> pg_backend_pid()
                """);
            if (activas > 0) await Task.Delay(50);
        } while (activas > 0 && limite.Elapsed < TimeSpan.FromMilliseconds(1200));

        Assert.Equal(0, activas);
    }
}

public sealed class PresupuestoTests(PostgresFixture postgres) : IntegracionBase(postgres)
{
    protected override void ConfigurarHost(IWebHostBuilder builder) =>
        builder.UseSetting("Api:PresupuestoSegundos", "1");

    private HttpRequestMessage Registro(string clave) => new(HttpMethod.Post, "/api/v1/prospectos")
    {
        Content = JsonContent.Create(new
        {
            campana = "NAV-2026", nombreCompleto = "María Fernanda Ríos Gómez", correo = "  MFRios@Correo.com ",
            celular = "3209988776", fechaNacimiento = "1994-08-21",
            finalidades = new { CONTACTO = true, CORREO = false }, versionPolitica = Politica.Vigente,
        }),
        Headers = { { "Idempotency-Key", clave } },
    };

    [Fact]
    public async Task Registro_que_agota_el_presupuesto_a_mitad_de_la_transaccion_no_deja_nada_y_el_reintento_registra_una_vez()
    {
        await EjecutarAsync("""
            CREATE FUNCTION lentitud_de_prueba() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN PERFORM pg_sleep(1.5); RETURN NULL; END $$;
            CREATE TRIGGER trg_lentitud_de_prueba BEFORE INSERT ON autorizacion
                FOR EACH STATEMENT EXECUTE FUNCTION lentitud_de_prueba();
            """);
        var clave = Guid.NewGuid().ToString();

        var reloj = Stopwatch.StartNew();
        var agotada = await Cliente.SendAsync(Registro(clave));
        reloj.Stop();

        Assert.Equal(HttpStatusCode.GatewayTimeout, agotada.StatusCode);
        Assert.Equal(("TIEMPO_AGOTADO", null), await Lentitud.ErrorUnicoAsync(agotada));
        Assert.True(reloj.Elapsed < TimeSpan.FromSeconds(1.5), $"respondió en {reloj.Elapsed}");
        Assert.Equal(5L, await ConsultarUnoAsync<long>("SELECT count(*) FROM autorizacion"));
        Assert.Equal(0L, await ConsultarUnoAsync<long>("SELECT count(*) FROM idempotencia"));
        Assert.Equal("VERANO-26", await ConsultarUnoAsync<string>("SELECT campana_origen FROM prospecto WHERE id = 1001"));

        await EjecutarAsync("DROP TRIGGER trg_lentitud_de_prueba ON autorizacion");
        var reintento = await Cliente.SendAsync(Registro(clave));
        var repetido = await Cliente.SendAsync(Registro(clave));

        Assert.Equal(HttpStatusCode.OK, reintento.StatusCode);
        Assert.Equal(HttpStatusCode.OK, repetido.StatusCode);
        Assert.Equal(7L, await ConsultarUnoAsync<long>("SELECT count(*) FROM autorizacion"));
        Assert.Equal("NAV-2026", await ConsultarUnoAsync<string>("SELECT campana_origen FROM prospecto WHERE id = 1001"));
    }
}
