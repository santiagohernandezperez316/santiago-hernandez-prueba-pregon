using System.Security.Cryptography;
using DotNet.Testcontainers.Containers;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Pregon.Api.Tests.Integracion;

public sealed record BaseDePrueba(string Admin, string App, string Owner);

public sealed class PostgresFixture : IAsyncLifetime
{
    private const string Plantilla = "pregon_plantilla";
    public const string RolApp = "pregon_app";
    public const string RolOwner = "pregon_owner";
    // Credenciales efímeras: se generan en cada corrida y mueren con el contenedor.
    private static readonly string ClaveAdmin = ClaveEfimera();
    private static readonly string ClaveApp = ClaveEfimera();
    private static readonly string ClaveOwner = ClaveEfimera();
    private readonly SemaphoreSlim _crearBase = new(1, 1);

    private static string ClaveEfimera() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    private readonly PostgreSqlContainer _contenedor = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase(Plantilla)
        .WithUsername("postgres")
        .WithPassword(ClaveAdmin)
        .WithEnvironment("PREGON_OWNER_PASSWORD", ClaveOwner)
        .WithEnvironment("PREGON_APP_PASSWORD", ClaveApp)
        .Build();

    public async Task InitializeAsync()
    {
        await _contenedor.StartAsync();
        var resultado = await _contenedor.ExecScriptAsync(await File.ReadAllTextAsync(Rutas.Repositorio("db", "schema.sql")));
        if (resultado.ExitCode != 0 || resultado.Stderr.Contains("ERROR"))
            throw new InvalidOperationException($"schema.sql falló: {resultado.Stderr}");
    }

    public async Task<BaseDePrueba> CrearBaseAsync()
    {
        var nombre = "t_" + Guid.NewGuid().ToString("N");
        var admin = new NpgsqlConnectionStringBuilder(_contenedor.GetConnectionString())
        {
            Database = "postgres",
            Pooling = false,
        };

        await _crearBase.WaitAsync();
        try
        {
            await using var conexion = new NpgsqlConnection(admin.ConnectionString);
            await conexion.OpenAsync();
            await using var cmd = new NpgsqlCommand($"CREATE DATABASE {nombre} TEMPLATE {Plantilla}", conexion);
            await cmd.ExecuteNonQueryAsync();
        }
        finally
        {
            _crearBase.Release();
        }

        string Cadena(string? usuario = null, string? clave = null)
        {
            var b = new NpgsqlConnectionStringBuilder(_contenedor.GetConnectionString())
            {
                Database = nombre,
                MaxPoolSize = 20,
                Timeout = 2,
                CommandTimeout = 2,
            };
            if (usuario is not null) (b.Username, b.Password) = (usuario, clave);
            return b.ConnectionString;
        }

        return new BaseDePrueba(Cadena(), Cadena(RolApp, ClaveApp), Cadena(RolOwner, ClaveOwner));
    }

    public async Task<ExecResult> EjecutarScriptAsync(string cadenaConexion, string rol, params string[] rutaEnRepositorio)
    {
        var baseDeDatos = new NpgsqlConnectionStringBuilder(cadenaConexion).Database!;
        var destino = $"/tmp/{Guid.NewGuid():N}.sql";
        await _contenedor.CopyAsync(await File.ReadAllBytesAsync(Rutas.Repositorio(rutaEnRepositorio)), destino);
        return await _contenedor.ExecAsync(["psql", "-X", "-q", "--csv", "-v", "ON_ERROR_STOP=1", "-U", rol, "-d", baseDeDatos, "-f", destino]);
    }

    public Task DisposeAsync() => _contenedor.DisposeAsync().AsTask();
}

[CollectionDefinition(Nombre)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Nombre = "postgres";
}

public static class Rutas
{
    public static string Repositorio(params string[] partes)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "db", "schema.sql")))
            dir = dir.Parent;
        if (dir is null) throw new DirectoryNotFoundException("No se encontró la raíz del repositorio (db/schema.sql).");
        return Path.Combine([dir.FullName, .. partes]);
    }
}
