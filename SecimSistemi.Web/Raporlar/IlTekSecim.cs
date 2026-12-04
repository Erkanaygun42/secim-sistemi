using SecimSistemi.Data.Analiz;
using SecimSistemi.Domain.Analiz;

namespace SecimSistemi.Web.Raporlar;

/// <summary>Bir ilçenin bir seçimdeki (yıl, oy türü) toplamı; ilçenin tamamı, karşılaştırma yok.</summary>
/// <param name="DspOyu">DSP pusulada değilse boş.</param>
/// <param name="KapsamFarkli">Seçim ilçenin tamamını kapsamıyor (Kocaeli 2009 belediye seçimleri, K46): gri gösterilir.</param>
public sealed record TekSecimDegeri(long ToplamOy, long? DspOyu, decimal? Oran, bool KapsamFarkli)
{
    public bool Pusulada => DspOyu is not null;
}

/// <summary>Toplam satırının bir yıldaki değeri.</summary>
/// <param name="DspOyu">Dahil ilçelerin hiçbirinde DSP pusulada değilse boş.</param>
/// <param name="IlceSayisi">Toplama giren ilçe sayısı.</param>
/// <param name="KapsamFarkli">Dahil ilçelerden en az birinde seçimin kapsamı farklı.</param>
public sealed record TekSecimToplami(long ToplamOy, long? DspOyu, decimal? Oran, int IlceSayisi, bool KapsamFarkli);

/// <param name="Yillar">Yıl → değer; ilçede o yıl o oy türünde veri yoksa anahtar yoktur.</param>
public sealed record TekSecimIlcesi(IlceSecenegi Ilce, IReadOnlyDictionary<int, TekSecimDegeri> Yillar)
{
    public TekSecimDegeri? Deger(int yil) => Yillar.GetValueOrDefault(yil);
}

/// <summary>
/// İl özetinin "Tek seçim" görünümü: seçilen yıl ve oy türünde ilçe başına toplam oy, DSP oyu ve oranı; altta "Yıllar yan yana".
/// Yıllar arası karşılaştırma olmadığı için toplam, DSP bazı ilçelerde pusulada olmasa da hesaplanır: biri bütün ilçeler
/// (pusulada olmadığı ilçede DSP oyu yok sayılır), biri yalnızca DSP'nin girdiği ilçeler. Erime görünümü ve kuralları
/// bundan etkilenmez.
/// </summary>
/// <param name="Yillar">Oy türünün yüklü yılları, eskiden yeniye.</param>
/// <param name="Yil">Seçilen yıl.</param>
/// <param name="TumIlceler">İlin bütün ilçeleri yüklü mü (değilse "il geneli" yerine "yüklü ilçelerin tamamı" yazılır).</param>
public sealed record TekSecimOzeti(IReadOnlyList<int> Yillar, int Yil, IReadOnlyList<TekSecimIlcesi> Ilceler, bool TumIlceler)
{
    public const string PusuladaDegil = "pusulada değil";
    public const string VeriYok = "veri yok";

    public string IlGeneliAdi => TumIlceler ? "İl geneli (bütün ilçeler)" : "Yüklü ilçelerin tamamı";

    public static string GirdigiAdi(int? ilceSayisi) =>
        ilceSayisi is { } n ? $"DSP'nin girdiği ilçeler ({n} ilçe)" : "DSP'nin girdiği ilçeler";

    /// <summary>Bütün ilçelerin (o yıl verisi olan) toplamı.</summary>
    public TekSecimToplami? IlGeneli(int yil) => Topla(Ilceler.Select(i => i.Deger(yil)).OfType<TekSecimDegeri>(), yalnizGirdigi: false);

    /// <summary>Yalnızca DSP'nin pusulada olduğu ilçelerin toplamı.</summary>
    public TekSecimToplami? Girdigi(int yil) => Topla(Ilceler.Select(i => i.Deger(yil)).OfType<TekSecimDegeri>(), yalnizGirdigi: true);

    /// <summary>Herhangi bir hücrede seçimin kapsamı farklı mı (uyarı notu için).</summary>
    public bool KapsamFarkliVar(int? yil = null) =>
        Ilceler.Any(i => i.Yillar.Any(kv => (yil is null || kv.Key == yil) && kv.Value.KapsamFarkli));

    /// <summary>
    /// Toplam: oylar toplanır, oran = DSP oyu ÷ toplam oy. <paramref name="yalnizGirdigi"/> değilse DSP'nin pusulada olmadığı
    /// ilçelerin toplam oyu da paydaya girer (DSP oyu yok); hiçbir ilçede pusulada değilse DSP oyu ve oran boş.
    /// Dahil ilçe yoksa boş.
    /// </summary>
    public static TekSecimToplami? Topla(IEnumerable<TekSecimDegeri> degerler, bool yalnizGirdigi)
    {
        var l = degerler.Where(d => !yalnizGirdigi || d.Pusulada).ToList();
        if (l.Count == 0) return null;
        long toplam = l.Sum(d => d.ToplamOy);
        long? dsp = l.Any(d => d.Pusulada) ? l.Sum(d => d.DspOyu ?? 0) : null;
        return new TekSecimToplami(toplam, dsp, ErimeHesabi.Oran(toplam, dsp, dsp is not null), l.Count, l.Any(d => d.KapsamFarkli));
    }

    /// <summary>İlçenin erime satırlarından (aynı toplamlar) tek seçim değerleri.</summary>
    public static TekSecimIlcesi Ilce(IlceSecenegi ilce, IEnumerable<IlceErimeSatiri> satirlar) =>
        new(ilce, satirlar.ToDictionary(s => s.Yil, s => new TekSecimDegeri(s.ToplamOy, s.DspOyu, s.Oran, s.KapsamFarkli)));
}
