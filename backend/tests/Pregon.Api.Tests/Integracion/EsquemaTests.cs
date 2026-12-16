using Dapper;
using Npgsql;

namespace Pregon.Api.Tests.Integracion;

public sealed class EsquemaTests(PostgresFixture postgres) : IntegracionBase(postgres)
{
    [Fact]
    public async Task Seed_calcula_la_proyeccion_de_contacto()
    {
        Assert.Equal("REVOCADA", await ConsultarUnoAsync<string>("SELECT contacto_estado FROM prospecto WHERE id = 1001"));
        Assert.Equal("OTORGADA", await ConsultarUnoAsync<string>("SELECT contacto_estado FROM prospecto WHERE id = 1003"));
        Assert.Equal(1004L, await ConsultarUnoAsync<long>("SELECT nextval('prospecto_id_seq')"));
    }

    [Theory]
    [InlineData("UPDATE autorizacion SET estado = 'OTORGADA' WHERE prospecto_id = 1001")]
    [InlineData("DELETE FROM autorizacion WHERE prospecto_id = 1001")]
    [InlineData("TRUNCATE autorizacion CASCADE")]
    public async Task Autorizacion_es_append_only_aun_para_un_superusuario_por_el_trigger(string sql)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(sql));
        Assert.Contains("append-only", ex.MessageText);
        Assert.Equal(5L, await ConsultarUnoAsync<long>("SELECT count(*) FROM autorizacion"));
    }

    [Fact]
    public async Task Revocacion_insertada_por_otro_sistema_actualiza_la_proyeccion()
    {
        await EjecutarAsync("""
            INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal, recibida_en)
            VALUES (1003, 'CONTACTO', 'REVOCADA', 'PT-2026-03', 'LINEA_PRIVACIDAD', '2026-12-01T12:00:00Z')
            """);

        Assert.Equal("REVOCADA", await ConsultarUnoAsync<string>("SELECT contacto_estado FROM prospecto WHERE id = 1003"));
    }

    [Fact]
    public async Task Manifestacion_con_fecha_anterior_no_pisa_la_vigente()
    {
        await EjecutarAsync("""
            INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal, recibida_en)
            VALUES (1003, 'CONTACTO', 'REVOCADA', 'PT-2026-03', 'LINEA_PRIVACIDAD', '2026-01-01T12:00:00Z')
            """);

        Assert.Equal("OTORGADA", await ConsultarUnoAsync<string>("SELECT contacto_estado FROM prospecto WHERE id = 1003"));
    }

    [Theory]
    [InlineData(PostgresFixture.RolOwner)]
    [InlineData("postgres")]
    public async Task Manifestacion_con_fecha_futura_se_rechaza_para_cualquier_escritor(string rol)
    {
        await using var conexion = new NpgsqlConnection(rol == PostgresFixture.RolOwner ? CadenaConexionOwner : CadenaConexion);
        await conexion.OpenAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => conexion.ExecuteAsync("""
            INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal, recibida_en)
            VALUES (1003, 'CONTACTO', 'OTORGADA', 'PT-2026-03', 'CENTRO_CONTACTO', now() + INTERVAL '1 hour')
            """));

        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        Assert.Equal(5L, await ConsultarUnoAsync<long>("SELECT count(*) FROM autorizacion"));
    }

    [Fact]
    public async Task El_dueno_no_puede_insertar_una_otorgada_un_minuto_en_el_futuro()
    {
        await using var conexion = new NpgsqlConnection(CadenaConexionOwner);
        await conexion.OpenAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => conexion.ExecuteAsync("""
            INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal, recibida_en)
            VALUES (1003, 'CONTACTO', 'OTORGADA', 'PT-2026-03', 'CENTRO_CONTACTO', clock_timestamp() + INTERVAL '1 minute')
            """));

        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        Assert.Equal(5L, await ConsultarUnoAsync<long>("SELECT count(*) FROM autorizacion"));
    }

    [Fact]
    public async Task Una_revocacion_posterior_a_una_otorgada_del_dueno_deja_al_prospecto_no_contactable()
    {
        await using var dueno = new NpgsqlConnection(CadenaConexionOwner);
        await dueno.OpenAsync();
        await Assert.ThrowsAsync<PostgresException>(() => dueno.ExecuteAsync("""
            INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal, recibida_en)
            VALUES (1003, 'CONTACTO', 'OTORGADA', 'PT-2026-03', 'CENTRO_CONTACTO', clock_timestamp() + INTERVAL '4 minutes')
            """));
        await dueno.ExecuteAsync("""
            INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal, recibida_en)
            VALUES (1003, 'CONTACTO', 'OTORGADA', 'PT-2026-03', 'CENTRO_CONTACTO', now())
            """);

        await using var app = new NpgsqlConnection(CadenaConexionApp);
        await app.OpenAsync();
        await app.ExecuteAsync("""
            INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal)
            VALUES (1003, 'CONTACTO', 'REVOCADA', 'PT-2026-03', 'LINEA_PRIVACIDAD')
            """);

        Assert.Equal("REVOCADA", await ConsultarUnoAsync<string>("SELECT contacto_estado FROM prospecto WHERE id = 1003"));
        Assert.Equal(0L, await ConsultarUnoAsync<long>("SELECT count(*) FROM manifestacion_fuera_de_orden"));
    }

    [Fact]
    public async Task Manifestacion_de_correo_no_cambia_la_proyeccion_de_contacto()
    {
        await EjecutarAsync("""
            INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal, recibida_en)
            VALUES (1003, 'CORREO', 'REVOCADA', 'PT-2026-03', 'LINEA_PRIVACIDAD', '2026-12-01T12:00:00Z')
            """);

        Assert.Equal("OTORGADA", await ConsultarUnoAsync<string>("SELECT contacto_estado FROM prospecto WHERE id = 1003"));
    }
}
