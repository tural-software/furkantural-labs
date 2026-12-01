using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;

namespace Lab_38_ConfigurationMerge;

public sealed class CorsAyarlari
{
    public int OnbellekSaniye { get; set; }

    public List<string> IzinliAdresler { get; set; } = [];
}

public sealed class VarsayilanliCorsAyarlari
{
    public int OnbellekSaniye { get; set; }

    public List<string> IzinliAdresler { get; set; } = ["https://localhost:5001"];
}

public sealed class GeciciYapilandirma : IDisposable
{
    private const string Onek = "LAB38_";
    private const string DegiskenAdi = Onek + "Cors__IzinliAdresler__0";

    private readonly string _klasor;

    public GeciciYapilandirma(string temel, string? ortam, string? ortamDegiskeni)
    {
        _klasor = Directory.CreateTempSubdirectory("Lab_38_").FullName;
        File.WriteAllText(Path.Combine(_klasor, "appsettings.json"), temel);

        var kurucu = new ConfigurationBuilder()
            .SetBasePath(_klasor)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false);

        if (ortam is not null)
        {
            File.WriteAllText(Path.Combine(_klasor, "appsettings.Production.json"), ortam);
            kurucu.AddJsonFile("appsettings.Production.json", optional: false, reloadOnChange: false);
        }

        if (ortamDegiskeni is not null)
        {
            Environment.SetEnvironmentVariable(DegiskenAdi, ortamDegiskeni);
            kurucu.AddEnvironmentVariables(Onek);
        }

        Kok = kurucu.Build();
    }

    public IConfigurationRoot Kok { get; }

    public void OrtamDosyasiniYenidenYukle() =>
        Kok.Providers.OfType<JsonConfigurationProvider>().Last().Load();

    public void Dispose()
    {
        (Kok as IDisposable)?.Dispose();
        Environment.SetEnvironmentVariable(DegiskenAdi, null);
        Directory.Delete(_klasor, recursive: true);
    }
}
