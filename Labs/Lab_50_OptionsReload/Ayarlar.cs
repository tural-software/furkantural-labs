using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Lab_50_OptionsReload;

public sealed class ApiAyarlari
{
    [Required, Url]
    public string TabanAdres { get; set; } = "";
}

public sealed class DegisenKaynak : ConfigurationProvider, IConfigurationSource
{
    public DegisenKaynak(IReadOnlyDictionary<string, string?> ilk)
    {
        foreach (var (anahtar, deger) in ilk)
            Data[anahtar] = deger;
    }

    public IConfigurationProvider Build(IConfigurationBuilder builder) => this;

    public void Degistir(string anahtar, string? deger)
    {
        Data[anahtar] = deger;
        OnReload();
    }
}

public sealed class SonGecerliAyar
{
    private ApiAyarlari _son;

    public SonGecerliAyar(IOptionsMonitor<ApiAyarlari> izleyici)
    {
        _son = izleyici.CurrentValue;
        izleyici.OnChange(yeni => _son = yeni);
    }

    public ApiAyarlari Deger => _son;
}
