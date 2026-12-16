using Dapper;
using Npgsql;
using Pregon.Api.Dominio;

namespace Pregon.Api.Features.Prospectos.ListarContactables;

public sealed record ProspectoContactable(
    string Id,
    string NombreCompleto,
    string Correo,
    string Celular,
    DateTimeOffset FechaAutorizacionContacto);

public sealed record ListadoResponse(IReadOnlyList<ProspectoContactable> Items, string? SiguienteCursor);

public sealed class ListarHandler(NpgsqlDataSource db)
{
    public const int TamanoPagina = 50;

    private const string SqlPrimeraPagina = """
        SELECT id, nombre_completo, correo_normalizado, celular, contacto_en
          FROM prospecto
         WHERE campana_origen = @campana
           AND contacto_estado = 'OTORGADA'
         ORDER BY contacto_en DESC, id DESC
         LIMIT @limite
        """;

    private const string SqlSiguientePagina = """
        SELECT id, nombre_completo, correo_normalizado, celular, contacto_en
          FROM prospecto
         WHERE campana_origen = @campana
           AND contacto_estado = 'OTORGADA'
           AND (contacto_en, id) < (@contactoEn, @id)
         ORDER BY contacto_en DESC, id DESC
         LIMIT @limite
        """;

    private sealed record Fila(long Id, string Nombre_Completo, string Correo_Normalizado, string Celular, DateTime Contacto_En);

    public async Task<ListadoResponse?> Handle(string campana, DateTime? contactoEn, long? id, CancellationToken ct)
    {
        await using var conexion = await db.OpenConnectionAsync(ct);
        var limite = TamanoPagina + 1;

        var filas = (contactoEn is null
            ? await conexion.QueryAsync<Fila>(new CommandDefinition(SqlPrimeraPagina, new { campana, limite }, cancellationToken: ct))
            : await conexion.QueryAsync<Fila>(new CommandDefinition(SqlSiguientePagina,
                new { campana, contactoEn = DateTime.SpecifyKind(contactoEn.Value, DateTimeKind.Utc), id, limite }, cancellationToken: ct)))
            .ToList();

        if (filas.Count == 0)
        {
            var existe = await conexion.ExecuteScalarAsync<bool>(new CommandDefinition(
                "SELECT EXISTS (SELECT 1 FROM campana WHERE codigo = @campana)", new { campana }, cancellationToken: ct));
            if (!existe) return null;
        }

        var pagina = filas.Take(TamanoPagina).ToList();
        var siguiente = filas.Count > TamanoPagina
            ? Cursor.Codificar(pagina[^1].Contacto_En, pagina[^1].Id)
            : null;

        var items = pagina.Select(f => new ProspectoContactable(
            IdPublico.Formatear(f.Id),
            f.Nombre_Completo,
            Enmascarado.Correo(f.Correo_Normalizado),
            Enmascarado.Celular(f.Celular),
            HoraColombia.Convertir(EnSegundos(f.Contacto_En))))
            .ToList();

        return new ListadoResponse(items, siguiente);
    }

    private static DateTimeOffset EnSegundos(DateTime utc)
    {
        var ticks = utc.Ticks - utc.Ticks % TimeSpan.TicksPerSecond;
        return new DateTimeOffset(new DateTime(ticks, DateTimeKind.Utc));
    }
}
