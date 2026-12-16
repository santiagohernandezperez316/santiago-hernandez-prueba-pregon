using System.Net.Http.Headers;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace Pregon.Api.Tests.Integracion;

[Collection(PostgresCollection.Nombre)]
public abstract class IntegracionBase(PostgresFixture postgres) : IAsyncLifetime
{
    public static readonly DateTimeOffset AhoraPorDefecto = new(2026, 12, 15, 15, 0, 0, TimeSpan.Zero);

    protected FakeTimeProvider Reloj { get; } = new(AhoraPorDefecto);
    protected string CadenaConexion { get; private set; } = "";
    protected string CadenaConexionApp { get; private set; } = "";
    protected string CadenaConexionOwner { get; private set; } = "";
    protected HttpClient Cliente { get; private set; } = null!;
    private WebApplicationFactory<Program>? _fabrica;

    public async Task InitializeAsync()
    {
        var baseDePrueba = await postgres.CrearBaseAsync();
        (CadenaConexion, CadenaConexionApp, CadenaConexionOwner) = (baseDePrueba.Admin, baseDePrueba.App, baseDePrueba.Owner);
        _fabrica = CrearFabrica("Testing", b =>
        {
            GatewayDePrueba.Configurar(b);
            ConfigurarHost(b);
        });
        Cliente = _fabrica.CreateClient();
        Cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GatewayDePrueba.Token());
    }

    protected virtual void ConfigurarHost(IWebHostBuilder builder) { }

    protected HttpClient ClienteSinToken() => _fabrica!.CreateClient();

    protected WebApplicationFactory<Program> CrearFabrica(string entorno, Action<IWebHostBuilder> configurar) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment(entorno);
            b.UseSetting("ConnectionStrings:Pregon", CadenaConexionApp);
            b.ConfigureServices(s =>
            {
                s.RemoveAll<TimeProvider>();
                s.AddSingleton<TimeProvider>(Reloj);
            });
            configurar(b);
        });

    public async Task DisposeAsync()
    {
        Cliente.Dispose();
        if (_fabrica is not null) await _fabrica.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
    }

    protected async Task<NpgsqlConnection> AbrirAsync()
    {
        var conexion = new NpgsqlConnection(CadenaConexion);
        await conexion.OpenAsync();
        return conexion;
    }

    protected async Task<T> ConsultarUnoAsync<T>(string sql, object? parametros = null)
    {
        await using var conexion = await AbrirAsync();
        return await conexion.QuerySingleAsync<T>(sql, parametros);
    }

    protected async Task<int> EjecutarAsync(string sql, object? parametros = null)
    {
        await using var conexion = await AbrirAsync();
        return await conexion.ExecuteAsync(sql, parametros);
    }
}
