using System.Text.Json;
using Pregon.Api.Dominio;
using Pregon.Api.Features.Prospectos.Registrar;
using Pregon.Api.Tests.Integracion;

namespace Pregon.Api.Tests.Dominio;

public sealed class EdadTests
{
    [Theory]
    [InlineData("2008-12-20", "2026-12-15", false)]
    [InlineData("2008-12-15", "2026-12-15", true)]
    [InlineData("2008-02-29", "2026-02-28", false)]
    [InlineData("2008-02-29", "2026-03-01", true)]
    [InlineData("2008-02-29", "2028-02-29", true)]
    [InlineData("1988-02-29", "2026-12-15", true)]
    public void Mayor_de_edad(string nacimiento, string hoy, bool esperado) =>
        Assert.Equal(esperado, Edad.EsMayor(DateOnly.Parse(nacimiento), DateOnly.Parse(hoy)));
}

public sealed class HoraColombiaTests
{
    [Fact]
    public void A_las_3_UTC_en_Colombia_aun_es_el_dia_anterior() =>
        Assert.Equal(new DateOnly(2026, 12, 14), HoraColombia.Fecha(new DateTimeOffset(2026, 12, 15, 3, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void Offset_de_Colombia_es_menos_5() =>
        Assert.Equal(TimeSpan.FromHours(-5), HoraColombia.Convertir(DateTimeOffset.UtcNow).Offset);
}

public sealed class NormalizacionTests
{
    [Fact]
    public void Correo_se_normaliza_con_trim_y_minusculas() =>
        Assert.Equal("mfrios@correo.com", Normalizacion.Correo("  MFRios@Correo.com "));
}

public sealed class EnmascaradoTests
{
    [Theory]
    [InlineData("locampo@correo.com", "l•••••@correo.com")]
    [InlineData("a@b.co", "a•••••@b.co")]
    public void Correo(string entrada, string esperado) => Assert.Equal(esperado, Enmascarado.Correo(entrada));

    [Fact]
    public void Celular() => Assert.Equal("••••••4567", Enmascarado.Celular("3001234567"));
}

public sealed class RegistrarValidatorTests
{
    [Theory]
    [MemberData(nameof(CasosValidacion.Todos), MemberType = typeof(CasosValidacion))]
    public void Casos_compartidos(string descripcion)
    {
        var caso = CasosValidacion.Obtener(descripcion);
        if (caso.SoloServidor) return;

        var request = caso.Cuerpo.Deserialize<RegistrarRequest>(CasosValidacion.Web)!;
        var (errores, datos) = RegistrarValidator.Validar(request, caso.Hoy, CasosValidacion.VersionVigente);

        Assert.Equal(caso.Errores, errores.Select(e => (e.Campo, e.Codigo)).ToList());
        Assert.Equal(caso.Errores.Count == 0, datos is not null);
    }

    [Fact]
    public void Datos_validos_quedan_normalizados()
    {
        var request = new RegistrarRequest(" NAV-2026 ", " María ", "  MFRios@Correo.com ", "3209988776",
            "1994-08-21", new FinalidadesRequest(true, false), Politica.Vigente);

        var (_, datos) = RegistrarValidator.Validar(request, new DateOnly(2026, 12, 15), Politica.Vigente);

        Assert.Equal(new RegistroValido("NAV-2026", "María", "mfrios@correo.com", "3209988776",
            new DateOnly(1994, 8, 21), true, false, Politica.Vigente), datos);
    }
}
