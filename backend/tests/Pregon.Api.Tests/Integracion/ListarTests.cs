using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pregon.Api.Features.Prospectos.ListarContactables;

namespace Pregon.Api.Tests.Integracion;

public sealed class ListarTests(PostgresFixture postgres) : IntegracionBase(postgres)
{
    private async Task<JsonObject> Pagina(string campana, string? cursor = null)
    {
        var url = $"/api/v1/campanas/{campana}/prospectos" + (cursor is null ? "" : $"?cursor={Uri.EscapeDataString(cursor)}");
        var r = await Cliente.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return JsonNode.Parse(await r.Content.ReadAsStringAsync())!.AsObject();
    }

    private static List<string> Ids(JsonObject pagina) =>
        pagina["items"]!.AsArray().Select(i => i!["id"]!.GetValue<string>()).ToList();

    private Task CrearContactables(int cantidad) => EjecutarAsync("""
        INSERT INTO prospecto (id, correo_normalizado, nombre_completo, celular, fecha_nacimiento, campana_origen)
        SELECT 5000 + n, 'p' || n || '@correo.com', 'Prospecto ' || n, '3' || lpad(n::text, 9, '0'), DATE '1990-01-01', 'NAV-2026'
          FROM generate_series(1, @cantidad) AS n;
        INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal, recibida_en)
        SELECT 5000 + n, 'CONTACTO', 'OTORGADA', 'PT-2026-03', 'CENTRO_CONTACTO',
               TIMESTAMPTZ '2026-12-01 13:00:00+00' + ((n / 3) * INTERVAL '1 minute')
          FROM generate_series(1, @cantidad) AS n;
        """, new { cantidad });

    [Fact]
    public async Task Seed_VERANO26_lista_solo_a_Luisa_enmascarada_y_en_hora_Colombia()
    {
        var pagina = await Pagina("VERANO-26");

        var item = Assert.Single(pagina["items"]!.AsArray())!;
        Assert.Equal("P-1003", item["id"]!.GetValue<string>());
        Assert.Equal("Luisa Ocampo Restrepo", item["nombreCompleto"]!.GetValue<string>());
        Assert.Equal("l•••••@correo.com", item["correo"]!.GetValue<string>());
        Assert.Equal("••••••4567", item["celular"]!.GetValue<string>());
        Assert.Equal("2026-09-02T09:05:00-05:00", item["fechaAutorizacionContacto"]!.GetValue<string>());
        Assert.Null(pagina["siguienteCursor"]);
    }

    [Fact]
    public async Task El_listado_no_contiene_correo_ni_celular_completos()
    {
        await CrearContactables(60);

        foreach (var campana in new[] { "VERANO-26", "NAV-2026" })
        {
            var cuerpo = await (await Cliente.GetAsync($"/api/v1/campanas/{campana}/prospectos")).Content.ReadAsStringAsync();
            Assert.DoesNotContain("locampo@correo.com", cuerpo);
            Assert.DoesNotContain("3001234567", cuerpo);
            Assert.DoesNotMatch(@"[a-z0-9]{2,}@", cuerpo);
            Assert.DoesNotMatch(@"3[0-9]{9}", cuerpo);
        }
    }

    [Fact]
    public async Task Revocacion_insertada_directamente_en_la_BD_saca_al_prospecto_del_listado()
    {
        var mensaje = new HttpRequestMessage(HttpMethod.Post, "/api/v1/prospectos")
        {
            Content = JsonContent.Create(new
            {
                campana = "NAV-2026", nombreCompleto = "María Fernanda Ríos Gómez", correo = "  MFRios@Correo.com ",
                celular = "3209988776", fechaNacimiento = "1994-08-21",
                finalidades = new { CONTACTO = true, CORREO = false }, versionPolitica = Politica.Vigente,
            }),
        };
        mensaje.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        (await Cliente.SendAsync(mensaje)).EnsureSuccessStatusCode();
        Assert.Equal(["P-1001"], Ids(await Pagina("NAV-2026")));

        await EjecutarAsync("""
            INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal)
            VALUES (1001, 'CONTACTO', 'REVOCADA', 'PT-2026-03', 'LINEA_PRIVACIDAD')
            """);

        Assert.Empty(Ids(await Pagina("NAV-2026")));
    }

    [Fact]
    public async Task Keyset_recorre_todas_las_paginas_sin_duplicados_ni_faltantes()
    {
        await CrearContactables(120);

        var vistos = new List<string>();
        var tamanos = new List<int>();
        string? cursor = null;
        do
        {
            var pagina = await Pagina("NAV-2026", cursor);
            var ids = Ids(pagina);
            vistos.AddRange(ids);
            tamanos.Add(ids.Count);
            cursor = pagina["siguienteCursor"]?.GetValue<string>();
        } while (cursor is not null);

        Assert.Equal([50, 50, 20], tamanos);
        Assert.Equal(120, vistos.Distinct().Count());
        var esperado = Enumerable.Range(1, 120)
            .OrderByDescending(n => n / 3).ThenByDescending(n => n)
            .Select(n => $"P-{5000 + n}");
        Assert.Equal(esperado, vistos);
    }

    [Fact]
    public async Task La_fecha_sale_en_segundos_y_el_cursor_conserva_los_microsegundos()
    {
        await EjecutarAsync("""
            INSERT INTO prospecto (id, correo_normalizado, nombre_completo, celular, fecha_nacimiento, campana_origen)
            SELECT 5000 + n, 'p' || n || '@correo.com', 'Prospecto ' || n, '3' || lpad(n::text, 9, '0'), DATE '1990-01-01', 'NAV-2026'
              FROM generate_series(1, 60) AS n;
            INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal, recibida_en)
            SELECT 5000 + n, 'CONTACTO', 'OTORGADA', 'PT-2026-03', 'CENTRO_CONTACTO',
                   TIMESTAMPTZ '2026-12-15 15:00:00.123+00' + n * INTERVAL '1 microsecond'
              FROM generate_series(1, 60) AS n;
            """);

        var primera = await Pagina("NAV-2026");
        var segunda = await Pagina("NAV-2026", primera["siguienteCursor"]!.GetValue<string>());

        var fechas = primera["items"]!.AsArray().Concat(segunda["items"]!.AsArray())
            .Select(i => i!["fechaAutorizacionContacto"]!.GetValue<string>()).Distinct();
        Assert.Equal(["2026-12-15T10:00:00-05:00"], fechas);
        Assert.Equal(Enumerable.Range(1, 60).Reverse().Select(n => $"P-{5000 + n}"), Ids(primera).Concat(Ids(segunda)));
    }

    [Fact]
    public async Task Exactamente_50_contactables_no_devuelve_cursor_siguiente()
    {
        await CrearContactables(50);

        var pagina = await Pagina("NAV-2026");

        Assert.Equal(50, Ids(pagina).Count);
        Assert.Null(pagina["siguienteCursor"]);
    }

    [Fact]
    public async Task Campana_inexistente_responde_404()
    {
        var r = await Cliente.GetAsync("/api/v1/campanas/NO-EXISTE/prospectos");
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Theory]
    [InlineData("basura!!")]
    [InlineData("MTIz")]
    public async Task Cursor_invalido_responde_400(string cursor)
    {
        var r = await Cliente.GetAsync($"/api/v1/campanas/NAV-2026/prospectos?cursor={cursor}");
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Theory]
    [InlineData("/api/v1/campanas/VERANO-26/prospectos")]
    [InlineData("/api/v1/campanas/NO-EXISTE/prospectos")]
    [InlineData("/api/v1/campanas/VERANO-26/prospectos?cursor=no-es-un-cursor")]
    [InlineData("/no-existe")]
    public async Task Toda_respuesta_lleva_no_store_y_nosniff(string ruta)
    {
        var r = await Cliente.GetAsync(ruta);

        Assert.Equal("no-store", r.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public void Kestrel_no_envia_el_encabezado_Server()
    {
        using var fabrica = CrearFabrica("Testing", GatewayDePrueba.Configurar);

        Assert.False(fabrica.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value.AddServerHeader);
    }
}

public sealed class CursorTests
{
    [Fact]
    public void Ida_y_vuelta_exacta_en_microsegundos()
    {
        var fecha = new DateTime(2026, 12, 15, 15, 0, 0, DateTimeKind.Utc).AddTicks(1234560);
        Assert.True(Cursor.TryDecodificar(Cursor.Codificar(fecha, 1003), out var en, out var id));
        Assert.Equal((fecha, 1003L), (en, id));
    }
}
