using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Pregon.Api.Tests.Dominio;

namespace Pregon.Api.Tests.Integracion;

public sealed class RegistrarTests(PostgresFixture postgres) : IntegracionBase(postgres)
{
    private static object Maria(string correo = "  MFRios@Correo.com ") => new
    {
        campana = "NAV-2026",
        nombreCompleto = "María Fernanda Ríos Gómez",
        correo,
        celular = "3209988776",
        fechaNacimiento = "1994-08-21",
        finalidades = new { CONTACTO = true, CORREO = false },
        versionPolitica = Politica.Vigente,
    };

    private Task<HttpResponseMessage> Registrar(object cuerpo, string? clave = null)
    {
        var mensaje = new HttpRequestMessage(HttpMethod.Post, "/api/v1/prospectos") { Content = JsonContent.Create(cuerpo) };
        mensaje.Headers.Add("Idempotency-Key", clave ?? Guid.NewGuid().ToString());
        return Cliente.SendAsync(mensaje);
    }

    private static async Task<JsonObject> Json(HttpResponseMessage r) =>
        JsonNode.Parse(await r.Content.ReadAsStringAsync())!.AsObject();

    private static async Task<List<(string? Campo, string Codigo)>> Errores(HttpResponseMessage r) =>
        (await Json(r))["errores"]!.AsArray()
            .Select(e => (e!["campo"]?.GetValue<string>(), e["codigo"]!.GetValue<string>())).ToList();

    private sealed record Manifestacion(long Id, string Finalidad, string Estado, string Version_Politica, string Canal, DateTime Recibida_En);

    private async Task<List<Manifestacion>> Historial(long prospectoId)
    {
        await using var c = await AbrirAsync();
        return (await c.QueryAsync<Manifestacion>(
            "SELECT id, finalidad, estado, version_politica, canal, recibida_en FROM autorizacion WHERE prospecto_id = @prospectoId ORDER BY id",
            new { prospectoId })).ToList();
    }

    [Fact]
    public async Task Maria_existente_se_actualiza_con_200_y_conserva_su_historial()
    {
        var antes = await Historial(1001);
        var desde = await ConsultarUnoAsync<DateTime>("SELECT clock_timestamp()");

        var r = await Registrar(Maria());

        var hasta = await ConsultarUnoAsync<DateTime>("SELECT clock_timestamp()");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var cuerpo = await Json(r);
        Assert.Equal("P-1001", cuerpo["id"]!.GetValue<string>());
        Assert.Equal("NAV-2026", cuerpo["campana"]!.GetValue<string>());
        Assert.True(cuerpo["contactable"]!.GetValue<bool>());

        var despues = await Historial(1001);
        Assert.Equal(antes, despues.Take(3));
        var nuevas = despues.Skip(3).ToList();
        Assert.Equal(2, nuevas.Count);
        Assert.Contains(nuevas, m => m is { Finalidad: "CONTACTO", Estado: "OTORGADA" });
        Assert.Contains(nuevas, m => m is { Finalidad: "CORREO", Estado: "NO_OTORGADA" });
        Assert.All(nuevas, m =>
        {
            Assert.Equal("CENTRO_CONTACTO", m.Canal);
            Assert.Equal(Politica.Vigente, m.Version_Politica);
            Assert.InRange(m.Recibida_En, desde, hasta);
        });

        var prospecto = await ConsultarUnoAsync<(string Celular, string Campana, string Estado, long Total)>(
            "SELECT celular, campana_origen, contacto_estado, (SELECT count(*) FROM prospecto) FROM prospecto WHERE id = 1001");
        Assert.Equal(("3209988776", "NAV-2026", "OTORGADA", 2L), prospecto);
    }

    [Fact]
    public async Task Prospecto_nuevo_responde_201_con_el_siguiente_id()
    {
        var r = await Registrar(Maria("nuevo@correo.com"));

        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        Assert.Equal("P-1004", (await Json(r))["id"]!.GetValue<string>());
        Assert.Equal(2, (await Historial(1004)).Count);
    }

    [Fact]
    public async Task El_mismo_correo_en_NFD_y_en_NFC_es_el_mismo_prospecto_y_el_nombre_se_guarda_en_NFC()
    {
        var descompuesto = new { campana = "NAV-2026", nombreCompleto = "José Pérez", correo = "josé@correo.com",
            celular = "3209988776", fechaNacimiento = "1994-08-21", finalidades = new { CONTACTO = true, CORREO = false }, versionPolitica = Politica.Vigente };
        var compuesto = descompuesto with { correo = "josé@correo.com" };

        var primero = await Registrar(descompuesto);
        var segundo = await Registrar(compuesto);

        Assert.Equal(HttpStatusCode.Created, primero.StatusCode);
        Assert.Equal(HttpStatusCode.OK, segundo.StatusCode);
        Assert.Equal((await Json(primero))["id"]!.GetValue<string>(), (await Json(segundo))["id"]!.GetValue<string>());
        Assert.Equal("José Pérez", await ConsultarUnoAsync<string>("SELECT nombre_completo FROM prospecto WHERE id = 1004"));
        Assert.Equal("josé@correo.com", await ConsultarUnoAsync<string>("SELECT correo_normalizado FROM prospecto WHERE id = 1004"));
    }

    [Theory]
    [MemberData(nameof(CasosValidacion.Todos), MemberType = typeof(CasosValidacion))]
    public async Task Casos_compartidos_por_HTTP(string descripcion)
    {
        var caso = CasosValidacion.Obtener(descripcion);
        Reloj.AdjustTime(new DateTimeOffset(caso.Hoy.ToDateTime(new TimeOnly(15, 0)), TimeSpan.Zero));

        var r = await Registrar(caso.Cuerpo);

        if (caso.Errores.Count == 0)
        {
            Assert.True(r.IsSuccessStatusCode, $"{descripcion}: {r.StatusCode}");
            return;
        }
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Equal(caso.Errores, await Errores(r));
        Assert.Equal(5L, await ConsultarUnoAsync<long>("SELECT count(*) FROM autorizacion"));
    }

    [Fact]
    public async Task Julian_menor_de_edad_responde_422_MENOR_DE_EDAD()
    {
        var r = await Registrar(new
        {
            campana = "NAV-2026", nombreCompleto = "Julián Andrés Pardo Vélez", correo = "julian.pardo@correo.com",
            celular = "3157781203", fechaNacimiento = "2008-12-20",
            finalidades = new { CONTACTO = true, CORREO = true }, versionPolitica = Politica.Vigente,
        });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Equal([("fechaNacimiento", "MENOR_DE_EDAD")], await Errores(r));
    }

    [Fact]
    public async Task Andres_con_celular_de_9_digitos_responde_422_FORMATO()
    {
        var r = await Registrar(new
        {
            campana = "NAV-2026", nombreCompleto = "Andrés Felipe Mora Cano", correo = "amora@correo.com",
            celular = "315778120", fechaNacimiento = "1979-05-02",
            finalidades = new { CONTACTO = false, CORREO = true }, versionPolitica = Politica.Vigente,
        });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        var error = (await Json(r))["errores"]![0]!;
        Assert.Equal("celular", error["campo"]!.GetValue<string>());
        Assert.Equal("FORMATO", error["codigo"]!.GetValue<string>());
        Assert.Equal("El celular debe tener 10 dígitos y empezar por 3", error["mensaje"]!.GetValue<string>());
    }

    [Fact]
    public async Task Version_anterior_de_la_politica_responde_422_VERSION_NO_VIGENTE()
    {
        var cuerpo = JsonSerializer.SerializeToNode(Maria())!.AsObject();
        cuerpo["versionPolitica"] = Politica.Anterior;

        var r = await Registrar(cuerpo);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Equal([("versionPolitica", "VERSION_NO_VIGENTE")], await Errores(r));
    }

    [Fact]
    public async Task Misma_clave_dos_veces_crea_un_solo_juego_de_manifestaciones()
    {
        var clave = Guid.NewGuid().ToString();

        var primera = await Registrar(Maria("nuevo@correo.com"), clave);
        var segunda = await Registrar(Maria("nuevo@correo.com"), clave);

        Assert.Equal(HttpStatusCode.Created, primera.StatusCode);
        Assert.Equal(HttpStatusCode.Created, segunda.StatusCode);
        Assert.Equal(await primera.Content.ReadAsStringAsync(), await segunda.Content.ReadAsStringAsync());
        Assert.Equal(7L, await ConsultarUnoAsync<long>("SELECT count(*) FROM autorizacion"));
    }

    [Fact]
    public async Task Misma_clave_en_paralelo_crea_un_solo_juego_de_manifestaciones()
    {
        var clave = Guid.NewGuid().ToString();

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Registrar(Maria("nuevo@correo.com"), clave)));

        Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        Assert.Equal(7L, await ConsultarUnoAsync<long>("SELECT count(*) FROM autorizacion"));
    }

    [Fact]
    public async Task Reintento_con_la_misma_clave_devuelve_la_respuesta_guardada_aunque_cambie_la_version_vigente()
    {
        var clave = Guid.NewGuid().ToString();
        var primera = await Registrar(Maria("nuevo@correo.com"), clave);
        Assert.Equal(HttpStatusCode.Created, primera.StatusCode);

        var siguiente = Politica.Vigente + "-SIGUIENTE";
        await EjecutarAsync("INSERT INTO politica (version, texto_corto) VALUES (@siguiente, @siguiente)", new { siguiente });
        await using var fabrica = CrearFabrica("Testing", b =>
        {
            GatewayDePrueba.Configurar(b);
            b.UseSetting("Politica:VersionVigente", siguiente);
        });
        using var cliente = fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GatewayDePrueba.Token());
        HttpRequestMessage Mensaje(string idempotencia)
        {
            var m = new HttpRequestMessage(HttpMethod.Post, "/api/v1/prospectos") { Content = JsonContent.Create(Maria("nuevo@correo.com")) };
            m.Headers.Add("Idempotency-Key", idempotencia);
            return m;
        }

        var reintento = await cliente.SendAsync(Mensaje(clave));
        var nueva = await cliente.SendAsync(Mensaje(Guid.NewGuid().ToString()));

        Assert.Equal(HttpStatusCode.Created, reintento.StatusCode);
        Assert.Equal(await primera.Content.ReadAsStringAsync(), await reintento.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, nueva.StatusCode);
        Assert.Equal(7L, await ConsultarUnoAsync<long>("SELECT count(*) FROM autorizacion"));
    }

    [Fact]
    public async Task Clave_guardada_sin_respuesta_es_un_estado_imposible_y_responde_500()
    {
        var clave = Guid.NewGuid().ToString();
        await EjecutarAsync("INSERT INTO idempotencia (clave, hash_solicitud) VALUES (@clave, 'otro')", new { clave });

        var r = await Registrar(Maria("nuevo@correo.com"), clave);

        Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
        Assert.Equal([((string?)null, "ERROR_INTERNO")], await Errores(r));
        Assert.Equal(5L, await ConsultarUnoAsync<long>("SELECT count(*) FROM autorizacion"));
    }

    [Fact]
    public async Task Misma_clave_con_otros_datos_responde_409()
    {
        var clave = Guid.NewGuid().ToString();
        await Registrar(Maria("nuevo@correo.com"), clave);

        var r = await Registrar(Maria("otro@correo.com"), clave);

        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        Assert.Equal(7L, await ConsultarUnoAsync<long>("SELECT count(*) FROM autorizacion"));
    }

    [Fact]
    public async Task Dos_asesores_registran_a_la_misma_persona_a_la_vez_sin_duplicar()
    {
        var respuestas = await Task.WhenAll(Registrar(Maria("nuevo@correo.com")), Registrar(Maria("NUEVO@correo.com ")));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Created], respuestas.Select(r => r.StatusCode).Order());
        Assert.Equal(1L, await ConsultarUnoAsync<long>("SELECT count(*) FROM prospecto WHERE correo_normalizado = 'nuevo@correo.com'"));
        var id = await ConsultarUnoAsync<long>("SELECT id FROM prospecto WHERE correo_normalizado = 'nuevo@correo.com'");
        Assert.Equal(4, (await Historial(id)).Count);
    }

    [Fact]
    public async Task Sin_clave_de_idempotencia_responde_400()
    {
        var r = await Cliente.PostAsJsonAsync("/api/v1/prospectos", Maria());

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal(5L, await ConsultarUnoAsync<long>("SELECT count(*) FROM autorizacion"));
    }

    [Fact]
    public async Task Finalidad_que_no_es_booleano_responde_400_con_el_campo()
    {
        var cuerpo = JsonSerializer.SerializeToNode(Maria())!.AsObject();
        cuerpo["finalidades"] = new JsonObject { ["CONTACTO"] = "si", ["CORREO"] = false };

        var r = await Registrar(cuerpo);

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal([("finalidades.CONTACTO", "FORMATO")], await Errores(r));
        Assert.Equal(5L, await ConsultarUnoAsync<long>("SELECT count(*) FROM autorizacion"));
    }

    [Fact]
    public async Task Fecha_con_tipo_numerico_responde_400_con_el_campo()
    {
        var cuerpo = JsonSerializer.SerializeToNode(Maria())!.AsObject();
        cuerpo["fechaNacimiento"] = 19940821;

        var r = await Registrar(cuerpo);

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal([("fechaNacimiento", "FORMATO")], await Errores(r));
    }

    [Theory]
    [InlineData("{\"campana\":")]
    [InlineData("no es json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("")]
    public async Task Cuerpo_ilegible_responde_400_con_campo_cuerpo(string texto)
    {
        var mensaje = new HttpRequestMessage(HttpMethod.Post, "/api/v1/prospectos")
        {
            Content = new StringContent(texto, Encoding.UTF8, "application/json"),
        };
        mensaje.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        var r = await Cliente.SendAsync(mensaje);

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal([("cuerpo", "FORMATO")], await Errores(r));
        Assert.Equal("no-store", r.Headers.CacheControl?.ToString());
        Assert.Equal(0L, await ConsultarUnoAsync<long>("SELECT count(*) FROM idempotencia"));
    }

    [Fact]
    public async Task Cuerpo_que_no_es_json_responde_415_con_campo_cuerpo()
    {
        var mensaje = new HttpRequestMessage(HttpMethod.Post, "/api/v1/prospectos")
        {
            Content = new StringContent("campana=NAV-2026", Encoding.UTF8, "application/x-www-form-urlencoded"),
        };
        mensaje.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        var r = await Cliente.SendAsync(mensaje);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, r.StatusCode);
        Assert.Equal([("cuerpo", "FORMATO")], await Errores(r));
    }

    [Fact]
    public async Task Campana_inexistente_no_consume_la_clave()
    {
        var clave = Guid.NewGuid().ToString();
        var cuerpo = JsonSerializer.SerializeToNode(Maria())!.AsObject();
        cuerpo["campana"] = "NO-EXISTE";

        var r = await Registrar(cuerpo, clave);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Equal(0L, await ConsultarUnoAsync<long>("SELECT count(*) FROM idempotencia"));
    }

    [Fact]
    public async Task Respuesta_lleva_no_store()
    {
        var r = await Registrar(Maria());

        Assert.Equal("no-store", r.Headers.CacheControl?.ToString());
    }
}
