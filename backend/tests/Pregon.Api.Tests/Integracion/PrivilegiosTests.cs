using Dapper;
using Npgsql;

namespace Pregon.Api.Tests.Integracion;

public sealed class PrivilegiosTests(PostgresFixture postgres) : IntegracionBase(postgres)
{
    private async Task<PostgresException> FallaComoApp(string sql)
    {
        await using var conexion = new NpgsqlConnection(CadenaConexionApp);
        await conexion.OpenAsync();
        return await Assert.ThrowsAsync<PostgresException>(() => conexion.ExecuteAsync(sql));
    }

    [Fact]
    public async Task La_API_no_se_conecta_como_superusuario_ni_como_duena_de_las_tablas()
    {
        await using var conexion = new NpgsqlConnection(CadenaConexionApp);
        await conexion.OpenAsync();

        var (usuario, superusuario) = await conexion.QuerySingleAsync<(string, bool)>(
            "SELECT current_user::text, rolsuper FROM pg_roles WHERE rolname = current_user");
        var propias = await conexion.ExecuteScalarAsync<long>(
            "SELECT count(*) FROM pg_class WHERE relowner = (SELECT oid FROM pg_roles WHERE rolname = current_user)");

        Assert.Equal(PostgresFixture.RolApp, usuario);
        Assert.False(superusuario);
        Assert.Equal(0, propias);
        Assert.Equal(PostgresFixture.RolOwner, await ConsultarUnoAsync<string>("SELECT tableowner::text FROM pg_tables WHERE tablename = 'autorizacion'"));
    }

    [Theory]
    [InlineData("UPDATE autorizacion SET estado = 'OTORGADA' WHERE id = 3")]
    [InlineData("DELETE FROM autorizacion WHERE id = 3")]
    [InlineData("TRUNCATE autorizacion")]
    [InlineData("ALTER TABLE autorizacion DISABLE TRIGGER trg_autorizacion_append_only")]
    [InlineData("ALTER TABLE autorizacion DISABLE TRIGGER trg_autorizacion_proyeccion")]
    [InlineData("UPDATE prospecto SET contacto_estado = 'OTORGADA' WHERE id = 1001")]
    [InlineData("UPDATE prospecto SET contacto_en = now() WHERE id = 1003")]
    [InlineData("UPDATE prospecto SET correo_normalizado = 'otro@correo.com' WHERE id = 1003")]
    [InlineData("DELETE FROM prospecto WHERE id = 1003")]
    [InlineData("TRUNCATE prospecto CASCADE")]
    [InlineData("DELETE FROM idempotencia")]
    [InlineData("TRUNCATE idempotencia")]
    [InlineData("INSERT INTO campana (codigo, nombre) VALUES ('X', 'X')")]
    [InlineData("INSERT INTO politica (version) VALUES ('PT-9999-01')")]
    [InlineData("DROP TRIGGER trg_autorizacion_append_only ON autorizacion")]
    [InlineData("SELECT nextval('autorizacion_id_seq')")]
    [InlineData("SELECT nextval('manifestacion_fuera_de_orden_id_seq')")]
    public async Task La_app_no_puede_alterar_el_historial_ni_la_proyeccion(string sql)
    {
        var error = await FallaComoApp(sql);

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        Assert.Equal(5L, await ConsultarUnoAsync<long>("SELECT count(*) FROM autorizacion"));
    }

    [Fact]
    public async Task La_app_no_puede_saltarse_los_triggers_con_session_replication_role()
    {
        var error = await FallaComoApp("SET session_replication_role = replica");

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    [Theory]
    [InlineData("CREATE TABLE intrusa (id int)")]
    [InlineData("CREATE FUNCTION intrusa() RETURNS int LANGUAGE sql AS 'SELECT 1'")]
    [InlineData("CREATE VIEW intrusa AS SELECT 1 AS x")]
    public async Task La_app_no_puede_crear_objetos_en_el_esquema(string sql)
    {
        var error = await FallaComoApp(sql);

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    [Fact]
    public async Task La_app_otorga_y_luego_revoca_y_el_prospecto_queda_no_contactable()
    {
        await using var conexion = new NpgsqlConnection(CadenaConexionApp);
        await conexion.OpenAsync();

        foreach (var (estado, canal) in new[] { ("OTORGADA", "CENTRO_CONTACTO"), ("REVOCADA", "LINEA_PRIVACIDAD") })
            await conexion.ExecuteAsync("""
                INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal)
                VALUES (1003, 'CONTACTO', @estado, 'PT-2026-03', @canal)
                """, new { estado, canal });

        Assert.Equal("REVOCADA", await conexion.ExecuteScalarAsync<string>("SELECT contacto_estado FROM prospecto WHERE id = 1003"));
        Assert.Equal(0L, await ConsultarUnoAsync<long>("SELECT count(*) FROM prospecto WHERE contacto_estado = 'OTORGADA'"));
    }

    [Fact]
    public async Task La_app_no_puede_fijar_recibida_en()
    {
        var error = await FallaComoApp("""
            INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal, recibida_en)
            VALUES (1003, 'CONTACTO', 'OTORGADA', 'PT-2026-03', 'CENTRO_CONTACTO', '2026-12-01T12:00:00Z')
            """);

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        Assert.Equal(5L, await ConsultarUnoAsync<long>("SELECT count(*) FROM autorizacion"));
    }

    [Fact]
    public async Task Los_triggers_corren_como_el_dueno_con_search_path_fijo()
    {
        var funciones = (await (await AbrirAsync()).QueryAsync<(string Nombre, bool Definer, string Dueno, string? Config)>("""
            SELECT p.proname::text, p.prosecdef, r.rolname::text, array_to_string(p.proconfig, ',')
              FROM pg_proc p JOIN pg_roles r ON r.oid = p.proowner
             WHERE p.proname IN ('fn_autorizacion_inmutable', 'fn_autorizacion_proyeccion')
            """)).ToList();

        Assert.Equal(2, funciones.Count);
        Assert.All(funciones, f =>
        {
            Assert.True(f.Definer, f.Nombre);
            Assert.Equal(PostgresFixture.RolOwner, f.Dueno);
            Assert.Equal("search_path=public, pg_temp", f.Config);
        });
    }
}
