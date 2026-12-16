using Dapper;
using Npgsql;

namespace Pregon.Api.Tests.Integracion;

public sealed class ReconciliacionTests(PostgresFixture postgres) : IntegracionBase(postgres)
{
    private readonly PostgresFixture _postgres = postgres;

    private sealed record Anomalia(long Autorizacion_Id, long Prospecto_Id, string Estado, DateTime Recibida_En, string Estado_Vigente, DateTime Vigente_Desde);

    private async Task InsertarConFechaComoOwner(string estado, string recibidaEn, long prospectoId = 1003, string finalidad = "CONTACTO")
    {
        await using var conexion = new NpgsqlConnection(CadenaConexionOwner);
        await conexion.OpenAsync();
        await conexion.ExecuteAsync("""
            INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal, recibida_en)
            VALUES (@prospectoId, @finalidad, @estado, 'PT-2026-03', 'LINEA_PRIVACIDAD', @recibidaEn::timestamptz)
            """, new { prospectoId, finalidad, estado, recibidaEn });
    }

    private async Task<List<Anomalia>> Anomalias()
    {
        await using var conexion = await AbrirAsync();
        return (await conexion.QueryAsync<Anomalia>("""
            SELECT autorizacion_id, prospecto_id, estado, recibida_en, estado_vigente, vigente_desde
              FROM manifestacion_fuera_de_orden ORDER BY id
            """)).ToList();
    }

    private async Task<List<string>> Reconciliar()
    {
        var resultado = await _postgres.EjecutarScriptAsync(CadenaConexion, PostgresFixture.RolOwner, "db", "reconciliacion.sql");
        Assert.True(resultado.ExitCode == 0, resultado.Stderr);
        return resultado.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }

    [Fact]
    public async Task Manifestacion_de_CONTACTO_fuera_de_orden_queda_registrada_como_anomalia_sin_cambiar_la_proyeccion()
    {
        await InsertarConFechaComoOwner("REVOCADA", "2026-01-01T12:00:00Z");

        Assert.Equal("OTORGADA", await ConsultarUnoAsync<string>("SELECT contacto_estado FROM prospecto WHERE id = 1003"));
        var anomalia = Assert.Single(await Anomalias());
        Assert.Equal(1003, anomalia.Prospecto_Id);
        Assert.Equal("REVOCADA", anomalia.Estado);
        Assert.Equal(new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc), anomalia.Recibida_En);
        Assert.Equal("OTORGADA", anomalia.Estado_Vigente);
        Assert.Equal(new DateTime(2026, 9, 2, 14, 5, 0, DateTimeKind.Utc), anomalia.Vigente_Desde);
        Assert.Equal(await ConsultarUnoAsync<long>("SELECT max(id) FROM autorizacion"), anomalia.Autorizacion_Id);
    }

    [Theory]
    [InlineData("REVOCADA", "2026-12-01T12:00:00Z", "CONTACTO")]
    [InlineData("REVOCADA", "2026-09-02T14:05:00Z", "CONTACTO")]
    [InlineData("REVOCADA", "2026-01-01T12:00:00Z", "CORREO")]
    public async Task Manifestaciones_en_orden_o_de_otra_finalidad_no_son_anomalias(string estado, string recibidaEn, string finalidad)
    {
        await InsertarConFechaComoOwner(estado, recibidaEn, finalidad: finalidad);

        Assert.Empty(await Anomalias());
    }

    [Fact]
    public async Task La_app_no_puede_leer_ni_borrar_las_anomalias()
    {
        await InsertarConFechaComoOwner("REVOCADA", "2026-01-01T12:00:00Z");
        await using var conexion = new NpgsqlConnection(CadenaConexionApp);
        await conexion.OpenAsync();

        foreach (var sql in new[] { "SELECT * FROM manifestacion_fuera_de_orden", "DELETE FROM manifestacion_fuera_de_orden" })
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => conexion.ExecuteAsync(sql));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        }
        Assert.Single(await Anomalias());
    }

    [Fact]
    public async Task Reconciliacion_sin_discrepancias_no_lista_filas()
    {
        await InsertarConFechaComoOwner("REVOCADA", "2026-01-01T12:00:00Z");
        await InsertarConFechaComoOwner("REVOCADA", "2026-12-01T12:00:00Z", prospectoId: 1001);

        Assert.Equal(["prospecto_id,proyeccion_estado,proyeccion_en,historial_estado,historial_en"], await Reconciliar());
    }

    [Fact]
    public async Task Reconciliacion_lista_la_proyeccion_que_no_coincide_con_el_historial()
    {
        await EjecutarAsync("UPDATE prospecto SET contacto_estado = 'OTORGADA' WHERE id = 1001");
        await EjecutarAsync("UPDATE prospecto SET contacto_estado = NULL, contacto_en = NULL WHERE id = 1003");

        var filas = await Reconciliar();

        Assert.Equal(3, filas.Count);
        Assert.StartsWith("1001,OTORGADA,2026-06-18 21:40:00+00,REVOCADA,2026-06-18 21:40:00+00", filas[1]);
        Assert.StartsWith("1003,,,OTORGADA,2026-09-02 14:05:00+00", filas[2]);
    }

    [Fact]
    public async Task Reconciliacion_solo_corre_como_pregon_owner()
    {
        var resultado = await _postgres.EjecutarScriptAsync(CadenaConexion, PostgresFixture.RolApp, "db", "reconciliacion.sql");

        Assert.NotEqual(0, resultado.ExitCode);
        Assert.Contains("pregon_owner", resultado.Stderr);
    }
}
