using SecimSistemi.Domain;
using SecimSistemi.Domain.Analiz;

namespace SecimSistemi.Tests.Analiz;

/// <summary>Mahalle grupları: güç (dönem başında, ilçeye göre), eğilim (gürültü eşiğiyle), dört grup.</summary>
public class GrupHesabiTestleri
{
    private static readonly GrupEsikleri E = GrupEsikleri.Varsayilan; // 10 oy, %30

    /// <param name="kayip">Kayıp oy (beklenen − gerçek); eksi değer kazançtır.</param>
    private static ErimeSatiri S(int kod, int taban, decimal? tabanOrani, decimal? sonOrani, decimal? kayip, string? not = null) =>
        new(kod, $"M{kod}", taban, tabanOrani, 1000, 10, sonOrani, 1000, 5, sonOrani - tabanOrani,
            tabanOrani > 0 ? sonOrani / tabanOrani : null, 10m, kayip, false, not);

    private static GrupSonucu Hesapla(params ErimeSatiri[] satirlar) =>
        GrupHesabi.Hesapla(new ErimeRaporu(OyTuru.BelediyeMeclisi, 2009, 2024, satirlar, [], []),
            new Dictionary<int, decimal?> { [2009] = 1.0m, [2019] = 0.3m, [2024] = 0.2m }, E);

    [Fact]
    public void DortGrup()
    {
        var s = Hesapla(
            S(1, 2009, 2.0m, 0.5m, 40m),    // güçlü (2,0 ≥ 1,0), %75 düştü, 40 oy → Erozyon
            S(2, 2009, 2.0m, 1.9m, 3m),     // güçlü, %5 / 3 oy → değişmedi → Kale
            S(3, 2009, 0.5m, 1.0m, -25m),   // zayıf, %100 arttı, 25 oy → Yükselen
            S(4, 2009, 0.5m, 0.2m, 20m),    // zayıf, kaybetti → Zayıf
            S(5, 2019, 0.6m, 0.9m, -12m));  // 2019 tabanı: ilçe 0,3 → güçlü, kazandı → Kale

        Assert.Equal([MahalleGrubu.Erozyon, MahalleGrubu.Kale, MahalleGrubu.Yukselen, MahalleGrubu.Zayif, MahalleGrubu.Kale],
            s.Satirlar.Select(x => x.Grup!.Value));
        Assert.Equal([Egilim.Kaybetti, Egilim.Degismedi, Egilim.Kazandi, Egilim.Kaybetti, Egilim.Kazandi],
            s.Satirlar.Select(x => x.Egilim!.Value));
        Assert.Equal(1, s.DegismeyenSayisi);
        Assert.Equal(2, s.Sayi(MahalleGrubu.Kale));
    }

    [Fact]
    public void Guc_IlceninTabanYilindakiOraninaGore_EsitlikGuclu()
    {
        var s = Hesapla(S(1, 2009, 1.0m, 1.0m, 0m), S(2, 2019, 0.29m, 0.29m, 0m));

        Assert.True(s.Satirlar[0].Gucluydu);   // 1,0 = ilçe 2009 (1,0)
        Assert.False(s.Satirlar[1].Gucluydu);  // 0,29 < ilçe 2019 (0,3)
        Assert.Equal(0m, s.Satirlar[0].DonemBasindakiGuc);
        Assert.Equal(0.8m, s.Satirlar[0].BugunkuGuc);   // 1,0 − ilçe 2024 (0,2)
    }

    [Theory]
    [InlineData(-10, -0.30, Egilim.Kaybetti)]   // ikisi de tam eşikte: değişti
    [InlineData(-9.99, -0.90, Egilim.Degismedi)] // oy yetmiyor
    [InlineData(-500, -0.29, Egilim.Degismedi)]  // oran yetmiyor
    [InlineData(10, 0.30, Egilim.Kazandi)]
    [InlineData(0, 0, Egilim.Degismedi)]
    public void Egilim_IkiEsigideGecmeli(double oy, double goreli, Egilim beklenen) =>
        Assert.Equal(beklenen, GrupHesabi.EgilimBul((decimal)oy, (decimal)goreli, E));

    [Fact]
    public void GoreliEsik_ZayifVeGucluIlcedeAyniIsiGorur()
    {
        // Aynı %50 düşüş: zayıf ilçede 0,4 → 0,2 (0,2 puan), güçlü ilçede 8 → 4 (4 puan). İkisi de "kaybetti".
        Assert.Equal(Egilim.Kaybetti, GrupHesabi.EgilimBul(-20m, 0.2m / 0.4m - 1, E));
        Assert.Equal(Egilim.Kaybetti, GrupHesabi.EgilimBul(-400m, 4m / 8m - 1, E));
    }

    [Fact]
    public void TabanOraniSifir_YalnizcaOyEsigi()
    {
        var s = Hesapla(S(1, 2009, 0m, 0.4m, -40m, not: "taban seçiminde (2009) oran 0; korunma oranı hesaplanamaz"),
                        S(2, 2009, 0m, 0.05m, -5m));

        Assert.Null(s.Satirlar[0].GoreliDegisim);
        Assert.Equal((MahalleGrubu.Yukselen, (string?)null), (s.Satirlar[0].Grup!.Value, s.Satirlar[0].Not));
        Assert.Equal(MahalleGrubu.Zayif, s.Satirlar[1].Grup);   // 5 oy < 10: değişmedi
    }

    [Fact]
    public void PusuladaDegilse_GrupYokNotVar()
    {
        var s = Hesapla(S(1, 2009, null, 0.4m, null, not: "taban seçiminde (2009) DSP pusulada değil"),
                        S(2, 2014, 0.5m, 0.2m, 10m));   // ilçenin 2014 oranı yok

        Assert.Equal((null, "taban seçiminde (2009) DSP pusulada değil"), (s.Satirlar[0].Grup, s.Satirlar[0].Not));
        Assert.Null(s.Satirlar[1].Grup);
        Assert.Equal("ilçenin 2014 oranı yok (DSP pusulada değil)", s.Satirlar[1].Not);
        Assert.Equal(0, s.DegismeyenSayisi);
    }

    /// <summary>Taban ve son DSP oyu verilen satır (Az oy kuralı için).</summary>
    private static ErimeSatiri Oylu(int kod, int taban, long tabanToplam, long tabanDsp, long sonToplam, long sonDsp)
    {
        decimal tabanOrani = 100m * tabanDsp / tabanToplam, sonOrani = 100m * sonDsp / sonToplam;
        var beklenen = tabanOrani / 100m * sonToplam;
        return new(kod, $"M{kod}", taban, tabanOrani, tabanToplam, tabanDsp, sonOrani, sonToplam, sonDsp, sonOrani - tabanOrani,
            tabanOrani > 0 ? sonOrani / tabanOrani : null, beklenen, beklenen - sonDsp, false, null);
    }

    [Fact]
    public void DerinceTahtali_2014te2Oy_2024te0Oy_KaleDegilAzOy()
    {
        // Derince/Tahtalı (belediye meclisi, dönem 2014–2024): 2014'te 2 oy (%0,46), ilçe %0,18 → eski kuralla "güçlüydü";
        // 2024'te 0 oy, kayıp 2 oy eşiğin (10) altında → "değişmedi" → Kale. Yeni kural: ikisi de 10'un altında → Az oy.
        var tahtali = Oylu(130983, 2014, 435, 2, 450, 0);
        var s = GrupHesabi.Hesapla(new ErimeRaporu(OyTuru.BelediyeMeclisi, 2009, 2024, [tahtali], [], []),
            new Dictionary<int, decimal?> { [2014] = 0.18m, [2024] = 0.17m }, E);

        var t = Assert.Single(s.Satirlar);
        Assert.Equal(MahalleGrubu.AzOy, t.Grup);
        Assert.Null(t.Gucluydu);    // güçlü ya da zayıf sayılmaz
        Assert.Null(t.Egilim);      // eğilim ölçülmez
        Assert.Null(t.Not);
        Assert.Equal((2L, 0L), (t.TabanDspOyu!.Value, t.SonDspOyu!.Value));
        Assert.Equal(0, s.Sayi(MahalleGrubu.Kale));
        Assert.Equal(1, s.Sayi(MahalleGrubu.AzOy));
        Assert.Equal(0, s.DegismeyenSayisi);
    }

    [Fact]
    public void AzOy_IkiOyDaEsiginAltindaOlmali_EsikteOlanNormalGruplanir()
    {
        var s = Hesapla(
            Oylu(1, 2009, 500, 10, 500, 0),    // taban tam eşikte (10): normal kural → güçlü, 10 oy ve %100 kayıp → Erozyon
            Oylu(2, 2009, 2000, 9, 1000, 12),  // son 12 oy: normal kural → zayıf (0,45 < 1,0), +7,5 oy eşiğin altında → Zayıf
            Oylu(3, 2009, 500, 9, 500, 9));    // ikisi de 9 → Az oy

        Assert.Equal([MahalleGrubu.Erozyon, MahalleGrubu.Zayif, MahalleGrubu.AzOy], s.Satirlar.Select(x => x.Grup!.Value));
    }

    [Fact]
    public void AzOy_EsikAyardanOkunur()
    {
        var s = GrupHesabi.Hesapla(new ErimeRaporu(OyTuru.BelediyeMeclisi, 2009, 2024, [Oylu(1, 2009, 500, 9, 500, 0)], [], []),
            new Dictionary<int, decimal?> { [2009] = 1.0m, [2024] = 0.2m }, new GrupEsikleri(5m, 0.30m));

        Assert.Equal(MahalleGrubu.Erozyon, s.Satirlar[0].Grup);   // eşik 5: 9 oy az oy değil
    }

    [Theory]
    [InlineData(-1, 0.3)]
    [InlineData(10, 1)]
    [InlineData(10, -0.1)]
    public void GecersizEsik(double oy, double goreli) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new GrupEsikleri((decimal)oy, (decimal)goreli).Dogrula());
}
