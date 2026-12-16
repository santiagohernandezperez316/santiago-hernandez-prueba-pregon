using Pregon.Api.Features.Prospectos.ListarContactables;
using Pregon.Api.Features.Prospectos.Registrar;
using Pregon.Api.Infraestructura;

var builder = WebApplication.CreateBuilder(args);
if (builder.Environment.IsDevelopment())
    builder.Configuration.AddArchivoEnv(builder.Environment.ContentRootPath);

builder.WebHost.ConfigureKestrel(o => o.AddServerHeader = false);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.Configure<PoliticaOptions>(builder.Configuration.GetSection(PoliticaOptions.Seccion));
builder.Services.AddPersistencia();
builder.Services.AddHostedService<VerificacionPolitica>();
builder.Services.AddPresupuestoApi(builder.Configuration);
builder.Services.AddAutenticacionGateway(builder.Configuration, builder.Environment);
builder.Services.AddScoped<RegistrarHandler>();
builder.Services.AddScoped<ListarHandler>();

var app = builder.Build();

app.UseManejoErrores();
app.UseEncabezadosDeRespuesta();
app.UsePresupuestoApi();
app.UseAutenticacionGateway();

app.MapRegistrarProspecto();
app.MapListarContactables();

app.Run();

public partial class Program;
