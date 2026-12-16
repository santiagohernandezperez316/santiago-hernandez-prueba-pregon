using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Options;
using Npgsql;
using Pregon.Api.Dominio;
using Pregon.Api.Infraestructura;

namespace Pregon.Api.Features.Prospectos.Registrar;

public sealed record Respuesta(int Status, string Json);

public sealed class RegistrarHandler(
    NpgsqlDataSource db,
    TimeProvider reloj,
    IOptions<PoliticaOptions> politica,
    ILogger<RegistrarHandler> log)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Respuesta> Handle(RegistrarRequest request, string claveIdempotencia, string? asesorId, CancellationToken ct)
    {
        var ahora = reloj.GetUtcNow();
        var hash = Hash(request);

        await using var conexion = await db.OpenConnectionAsync(ct);

        var guardada = await BuscarClave(conexion, claveIdempotencia, null, ct);
        if (guardada is not null) return RespuestaGuardada(guardada, hash);

        var (errores, datos) = RegistrarValidator.Validar(request, HoraColombia.Fecha(ahora), politica.Value.VersionVigente);
        if (datos is null) return Errores(errores);

        await using var tx = await conexion.BeginTransactionAsync(ct);

        var reservada = await conexion.ExecuteAsync(new CommandDefinition("""
            INSERT INTO idempotencia (clave, hash_solicitud, creado_en)
            VALUES (@claveIdempotencia, @hash, @ahora)
            ON CONFLICT (clave) DO NOTHING
            """, new { claveIdempotencia, hash, ahora }, tx, cancellationToken: ct));

        if (reservada == 0)
        {
            var concurrente = await BuscarClave(conexion, claveIdempotencia, tx, ct);
            await tx.RollbackAsync(ct);
            return RespuestaGuardada(concurrente!, hash);
        }

        var campanaExiste = await conexion.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT EXISTS (SELECT 1 FROM campana WHERE codigo = @Campana)", datos, tx, cancellationToken: ct));
        if (!campanaExiste)
        {
            await tx.RollbackAsync(ct);
            return Errores([new("campana", CodigoError.NoExiste, "La campaña no existe")]);
        }

        var (id, insertado) = await conexion.QuerySingleAsync<(long Id, bool Insertado)>(new CommandDefinition("""
            INSERT INTO prospecto (correo_normalizado, nombre_completo, celular, fecha_nacimiento, campana_origen, creado_en, actualizado_en)
            VALUES (@CorreoNormalizado, @NombreCompleto, @Celular, @FechaNacimiento, @Campana, @ahora, @ahora)
            ON CONFLICT (correo_normalizado) DO UPDATE SET
                nombre_completo  = EXCLUDED.nombre_completo,
                celular          = EXCLUDED.celular,
                fecha_nacimiento = EXCLUDED.fecha_nacimiento,
                campana_origen   = EXCLUDED.campana_origen,
                actualizado_en   = EXCLUDED.actualizado_en
            RETURNING id, (xmax = 0)
            """, new
        {
            datos.CorreoNormalizado,
            datos.NombreCompleto,
            datos.Celular,
            FechaNacimiento = datos.FechaNacimiento.ToDateTime(TimeOnly.MinValue),
            datos.Campana,
            ahora,
        }, tx, cancellationToken: ct));

        await conexion.ExecuteAsync(new CommandDefinition("""
            INSERT INTO autorizacion (prospecto_id, finalidad, estado, version_politica, canal, asesor_id)
            VALUES (@id, @fContacto, @estadoContacto, @version, @canal, @asesorId),
                   (@id, @fCorreo,   @estadoCorreo,   @version, @canal, @asesorId)
            """, new
        {
            id,
            fContacto = Finalidad.Contacto,
            estadoContacto = EstadoAutorizacion.DesdeCasilla(datos.Contacto),
            fCorreo = Finalidad.Correo,
            estadoCorreo = EstadoAutorizacion.DesdeCasilla(datos.Correo),
            version = datos.VersionPolitica,
            canal = Canal.CentroContacto,
            asesorId,
        }, tx, cancellationToken: ct));

        var contactable = await conexion.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT contacto_estado = 'OTORGADA' FROM prospecto WHERE id = @id", new { id }, tx, cancellationToken: ct));

        var status = insertado ? StatusCodes.Status201Created : StatusCodes.Status200OK;
        var json = JsonSerializer.Serialize(new RegistrarResponse(IdPublico.Formatear(id), datos.Campana, contactable), Json);

        await conexion.ExecuteAsync(new CommandDefinition("""
            UPDATE idempotencia SET status = @status, respuesta = @json WHERE clave = @claveIdempotencia
            """, new { status, json, claveIdempotencia }, tx, cancellationToken: ct));

        await tx.CommitAsync(ct);

        log.LogInformation("Registro de {ProspectoId}: {Resultado}", IdPublico.Formatear(id), insertado ? "nuevo" : "actualizado");
        return new Respuesta(status, json);
    }

    private sealed record ClaveGuardada(string Hash_Solicitud, int? Status, string? Respuesta);

    private static Task<ClaveGuardada?> BuscarClave(NpgsqlConnection conexion, string clave, NpgsqlTransaction? tx, CancellationToken ct) =>
        conexion.QuerySingleOrDefaultAsync<ClaveGuardada>(new CommandDefinition(
            "SELECT hash_solicitud, status, respuesta FROM idempotencia WHERE clave = @clave",
            new { clave }, tx, cancellationToken: ct));

    private static Respuesta RespuestaGuardada(ClaveGuardada guardada, string hash)
    {
        if (guardada.Status is null || guardada.Respuesta is null)
            throw new InvalidOperationException("Clave de idempotencia confirmada sin respuesta guardada");
        if (guardada.Hash_Solicitud != hash)
            return Errores([new("Idempotency-Key", "CONFLICTO",
                "La clave de idempotencia ya se usó con otros datos")], StatusCodes.Status409Conflict);
        return new Respuesta(guardada.Status.Value, guardada.Respuesta);
    }

    private static Respuesta Errores(IReadOnlyList<ErrorCampo> errores, int status = StatusCodes.Status422UnprocessableEntity) =>
        new(status, JsonSerializer.Serialize(new ErroresResponse(errores), Json));

    private static string Hash(RegistrarRequest request) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request, Json))));
}
