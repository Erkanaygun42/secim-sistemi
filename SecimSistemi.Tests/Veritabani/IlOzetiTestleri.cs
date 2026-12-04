using SecimSistemi.Data.Analiz;
using SecimSistemi.Domain;
using SecimSistemi.Domain.Analiz;
using SecimSistemi.Importer;
using SecimSistemi.Importer.Aktarim;
using SecimSistemi.Importer.Eslestirme;
using SecimSistemi.Tests.ImporterTestleri;
using SecimSistemi.Web.Raporlar;

namespace SecimSistemi.Tests.Veritabani;

/// <summary>
/// İl özeti: yüklü ilçeler kendiliğinden görünür, ilçe düzeyi erime ve yüklü ilçelerin toplamı.
/// Esenyurt 2009: DSP 10/100 (%10), 2024: 5/200 (%2,5). Şişli 2009: 4/100 (%4), 2024: 6/100 (%6).
/// </summary>
public sealed class IlOzetiTestleri : VeritabaniTesti, IDisposable
{
    private readonly string _klasor = Path.Combine(Path.GetTempPath(), "secim-il-" + Guid.NewGuid().ToString("N"));

    public IlOzetiTestleri(TestVeritabani veritabani) : base(veritabani) => Directory.CreateDirectory(Path.Combine(_klasor, "raw"));

    public void Dispose() => Directory.Delete(_klasor, recursive: true);

    private Task Yukle(string ad, params object?[][] satirlar) =>
        YukleBaslikla(ad, ["Muhtarlık Id", "Muhtarlık Adı", "Sandık No", "AK PARTİ", "DSP"], satirlar);

    private async Task YukleBaslikla(string ad, object?[] baslik, params object?[][] satirlar)
    {
        var yukleyici = new Yukleyici(Db, BaslikTanimlari.Yukle(), Path.Combine(_klasor, "arsiv"));
        var yol = Path.Combine(_klasor, "raw", ad);
        object?[][] tablo = [baslik, .. satirlar];
        using (var akis = YskDosyaOkuyucuTestleri.Dosya(tablo)) File.WriteAllBytes(yol, akis.ToArray());
        await yukleyici.YukleAsync(yol);
    }

    [Fact]
    public async Task YukluIlcelerKendiligindenGorunur_ToplamVeSiralama()
    {
        await Yukle("2009_yerel_belediye-meclisi_esenyurt.xlsx", [998001, "A MAH.", 1001, 90, 10]);
        await Yukle("2024_yerel_belediye-meclisi_esenyurt.xlsx", [998001, "A MAH.", 1001, 195, 5]);
        await Yukle("2009_yerel_belediye-meclisi_sisli.xlsx", [998101, "B MAH.", 1001, 96, 4]);
        await Yukle("2024_yerel_belediye-meclisi_sisli.xlsx", [998101, "B MAH.", 1001, 94, 6]);

        var o = await IlOzetiHazirlayici.HazirlaAsync(Db, new IlOzetiSorgusu("İSTANBUL", null));

        Assert.Equal("İSTANBUL", o.Il);
        Assert.Equal(OyTuru.BelediyeMeclisi, o.OyTuru);
        // Varsayılan sıra: kayıp oy azalan. Esenyurt: beklenen %10 × 200 = 20, kayıp 15. Şişli: beklenen 4, gerçek 6 → kayıp −2.
        Assert.Equal(["ESENYURT", "ŞİŞLİ"], o.Ilceler.Select(x => x.Ilce.Ad));
        var e = o.Ilceler[0];
        Assert.Equal((2024, 2.5m, 10m, -7.5m, 15m), (e.Son!.Yil, e.Oran!.Value, e.Taban!.Oran!.Value, e.Puan!.Value, e.Kayip!.Value));
        // Toplam: 2009 14/200 = %7; 2024 11/300; beklenen %7 × 300 = 21, kayıp 10.
        Assert.Equal((7m, 10m), (o.ToplamTaban!.Oran!.Value, o.ToplamSon!.KayipOy!.Value));
        Assert.Equal("İSTANBUL: 39 ilçeden yüklü olan 2 ilçe (ESENYURT, ŞİŞLİ). Toplam satırı yalnızca yüklü ilçelerin toplamıdır, il geneli değildir.",
            o.KapsamUyarisi);

        var dsp = await IlOzetiHazirlayici.HazirlaAsync(Db, new IlOzetiSorgusu("İSTANBUL", null, "dsp-orani", null));
        Assert.Equal(["ŞİŞLİ", "ESENYURT"], dsp.Ilceler.Select(x => x.Ilce.Ad)); // %6 > %2,5
    }

    [Fact]
    public async Task Kocaeli2009_KoylerYalnizcaBuyuksehirde_BelediyeSerisindeTaban2014()
    {
        // Kandıra 2009: meclis yalnızca belediye mahallesi; büyükşehir mahalle + köy. 2014: köy mahalle oldu, iki dosyada da var.
        await Yukle("2009_yerel_belediye-meclisi_kandira.xlsx", [997001, "MERKEZ MAH.", 1001, 90, 10]);
        await Yukle("2009_yerel_buyuksehir-baskani_kandira.xlsx", [997001, "MERKEZ MAH.", 1001, 92, 8], [997002, "ÇAM KÖYÜ", 1002, 98, 2]);
        await Yukle("2014_yerel_belediye-meclisi_kandira.xlsx", [997001, "MERKEZ MAH.", 1001, 96, 4], [997003, "ÇAM MAH.", 1002, 98, 2]);
        await Yukle("2014_yerel_buyuksehir-baskani_kandira.xlsx", [997001, "MERKEZ MAH.", 1001, 97, 3], [997003, "ÇAM MAH.", 1002, 99, 1]);

        var m = await IlOzetiHazirlayici.HazirlaAsync(Db, new IlOzetiSorgusu("KOCAELİ", "belediye-meclisi"));
        var k = m.Ilceler.Single();
        Assert.Equal((2014, 3m), (k.Taban!.Yil, k.Taban.Oran!.Value));          // 6 / 200
        Assert.Equal((10m, true), (k.KapsamFarkli2009!.Oran!.Value, k.KapsamFarkli2009.KapsamFarkli)); // gri gösterilir
        Assert.Equal((2014, 0m), (k.Son!.Yil, k.Puan!.Value));
        Assert.Equal(2014, m.ToplamTaban!.Yil);
        Assert.NotNull(m.ToplamKapsamFarkli2009);
        Assert.True(m.TabanFarkliVar);
        Assert.Contains(ErimeHesabi.KapsamUyarisi, m.KapsamNotu);

        var b = await IlOzetiHazirlayici.HazirlaAsync(Db, new IlOzetiSorgusu("KOCAELİ", "buyuksehir-baskani"));
        var kb = b.Ilceler.Single();
        Assert.Equal((2009, 5m), (kb.Taban!.Yil, kb.Taban.Oran!.Value));        // büyükşehirde 2009 tabanı: 10 / 200
        Assert.Null(kb.KapsamFarkli2009);
        Assert.False(b.TabanFarkliVar);

        var belge = RaporBelgeleri.IlOzeti(m, KaynakListesi.Bos, new DateTime(2026, 12, 4));
        var tablo = belge.Bolumler[0];
        Assert.Contains(tablo.Sutunlar, s => s.Baslik == "Taban yılı");
        Assert.True(tablo.Satirlar[0].SolukMu(9));
        Assert.Equal(10m, tablo.Satirlar[0].Degerler[9]);
    }

    [Fact]
    public async Task EksizKoyAdi_KoyOlarakYuklenir_EkiOlmayanAdDurdurur()
    {
        // Kocaeli 2009 büyükşehir dosyalarında bazı köyler eksiz: "CUMAKÖY".
        await Yukle("2009_yerel_buyuksehir-baskani_gebze.xlsx", [996001, "CUMHURİYET MAH.", 1001, 90, 10], [996002, "CUMAKÖY", 1002, 50, 1]);
        var koy = Db.MahalleKoyler.Single(m => m.Kod == 996002);
        Assert.Equal(MahalleKoyTuru.Koy, koy.Tur);

        var hata = await Assert.ThrowsAsync<YuklemeHatasi>(() =>
            Yukle("2014_yerel_buyuksehir-baskani_gebze.xlsx", [996003, "GEBZE CEZAEVİ", 1001, 90, 10]));
        Assert.Contains("adından anlaşılamadı", hata.Message);
    }

    [Fact]
    public async Task DspBirIlcedePusuladaDegilse_ToplamHesaplanmaz_AciklamaVeIlGeneliBuyuksehir()
    {
        // 2024 meclis: Derince'de DSP listesi var, Gebze'de yok (DSP sütunu yok). Büyükşehir başkanında ikisinde de var.
        await Yukle("2024_yerel_belediye-meclisi_derince.xlsx", [995001, "A MAH.", 1001, 98, 2]);
        await YukleBaslikla("2024_yerel_belediye-meclisi_gebze.xlsx", ["Muhtarlık Id", "Muhtarlık Adı", "Sandık No", "AK PARTİ"], [995101, "B MAH.", 1001, 100]);
        await Yukle("2009_yerel_buyuksehir-baskani_derince.xlsx", [995001, "A MAH.", 1001, 95, 5]);
        await Yukle("2009_yerel_buyuksehir-baskani_gebze.xlsx", [995101, "B MAH.", 1001, 95, 5]);
        await Yukle("2024_yerel_buyuksehir-baskani_derince.xlsx", [995001, "A MAH.", 1001, 99, 1]);
        await Yukle("2024_yerel_buyuksehir-baskani_gebze.xlsx", [995101, "B MAH.", 1001, 99, 1]);

        var o = await IlOzetiHazirlayici.HazirlaAsync(Db, new IlOzetiSorgusu("KOCAELİ", "belediye-meclisi"));

        Assert.Null(o.ToplamSon!.Oran);
        Assert.Equal("DSP 1 ilçede pusulada değildi, il toplamı hesaplanmadı (2024: GEBZE)", o.ToplamSonAciklamasi);
        // İl geneli: büyükşehir başkanı, 2 ilçe; 2009 10/200 = %5, 2024 2/200 = %1; beklenen 10, kayıp 8.
        Assert.Equal((2, 2009, 5m, 2024, 1m, 8m),
            (o.IlGeneli!.IlceSayisi, o.IlGeneli.Taban!.Yil, o.IlGeneli.Taban.Oran!.Value, o.IlGeneli.Son!.Yil, o.IlGeneli.Son.Oran!.Value, o.IlGeneli.Son.KayipOy!.Value));
        Assert.StartsWith("İl geneli ölçüsü · büyükşehir başkanı (bütün ilçeleri kapsar, 2 ilçe) · 2024: DSP 2 oy (%1,00)", o.IlGeneliMetni);

        var b = RaporBelgeleri.IlOzeti(o, KaynakListesi.Bos, new DateTime(2026, 12, 4));
        var tablo = b.Bolumler[0];
        var toplam = tablo.Satirlar[^1];
        Assert.Equal("hesaplanmadı", toplam.Degerler[5]);  // DSP oyu
        Assert.Contains(tablo.Notlar, n => n.Contains("DSP 1 ilçede pusulada değildi, il toplamı hesaplanmadı"));
        Assert.StartsWith("İl geneli ölçüsü", tablo.Aciklama);
    }

    [Fact]
    public async Task TekSecim_PusuladaOlmayanIlceBos_IkiToplamHesaplanir_ErimeDegismez()
    {
        // 2024 meclis: Derince'de DSP 2/100, Gebze'de DSP listesi yok. 2009 meclis Derince'de köysüz (kapsam farklı), Gebze'de DSP 6/100.
        await Yukle("2009_yerel_belediye-meclisi_derince.xlsx", [995001, "A MAH.", 1001, 90, 10]);
        await Yukle("2009_yerel_buyuksehir-baskani_derince.xlsx", [995001, "A MAH.", 1001, 95, 5], [995002, "B KÖYÜ", 1002, 99, 1]);
        await Yukle("2009_yerel_belediye-meclisi_gebze.xlsx", [995101, "C MAH.", 1001, 94, 6]);
        await Yukle("2024_yerel_belediye-meclisi_derince.xlsx", [995001, "A MAH.", 1001, 98, 2]);
        await YukleBaslikla("2024_yerel_belediye-meclisi_gebze.xlsx", ["Muhtarlık Id", "Muhtarlık Adı", "Sandık No", "AK PARTİ"], [995101, "C MAH.", 1001, 300]);

        var erime = await IlOzetiHazirlayici.HazirlaAsync(Db, new IlOzetiSorgusu("KOCAELİ", "belediye-meclisi"));
        var o = await IlOzetiHazirlayici.HazirlaAsync(Db, new IlOzetiSorgusu("KOCAELİ", "belediye-meclisi", Gorunum: "tek-secim"));

        // Erime görünümünün değerleri görünümden bağımsız.
        Assert.Equal(erime.Ilceler.Select(x => (x.Ilce.Ad, x.Oran, x.Kayip)), o.Ilceler.Select(x => (x.Ilce.Ad, x.Oran, x.Kayip)));
        Assert.Equal(erime.ToplamSonAciklamasi, o.ToplamSonAciklamasi);
        Assert.Null(erime.Sorgu.Gorunum);
        Assert.Equal(("tek-secim", "2024"), (o.Sorgu.Gorunum, o.Sorgu.Yil));   // yıl verilmezse en son yıl

        var ts = o.TekSecim!;
        Assert.Equal([2009, 2024], ts.Yillar);
        Assert.Equal(["DERİNCE", "GEBZE"], ts.Ilceler.Select(x => x.Ilce.Ad));
        var gebze = ts.Ilceler[1].Deger(2024)!;
        Assert.Equal((300L, (long?)null, (decimal?)null, false), (gebze.ToplamOy, gebze.DspOyu, gebze.Oran, gebze.Pusulada));
        // Bütün ilçeler: 2 / 400 = %0,5 (2 ilçe); DSP'nin girdiği: 2 / 100 = %2 (1 ilçe).
        Assert.Equal((400L, 2L, 0.5m, 2), (ts.IlGeneli(2024)!.ToplamOy, ts.IlGeneli(2024)!.DspOyu!.Value, ts.IlGeneli(2024)!.Oran!.Value, ts.IlGeneli(2024)!.IlceSayisi));
        Assert.Equal((100L, 2m, 1), (ts.Girdigi(2024)!.ToplamOy, ts.Girdigi(2024)!.Oran!.Value, ts.Girdigi(2024)!.IlceSayisi));
        // 2009: Derince kapsamı farklı (gri); toplam da kapsamı farklı sayılır.
        Assert.True(ts.Ilceler[0].Deger(2009)!.KapsamFarkli);
        Assert.False(ts.Ilceler[1].Deger(2009)!.KapsamFarkli);
        Assert.Equal((8m, true), (ts.IlGeneli(2009)!.Oran!.Value, ts.IlGeneli(2009)!.KapsamFarkli));   // 16 / 200

        var b = RaporBelgeleri.IlTekSecim(o, KaynakListesi.Bos, new DateTime(2026, 12, 4));
        Assert.Equal(2, b.Bolumler.Count);
        var t1 = b.Bolumler[0];
        Assert.Equal(TekSecimOzeti.PusuladaDegil, t1.Satirlar[1].Degerler[3]);     // Gebze DSP oyu
        Assert.Equal("Yüklü ilçelerin tamamı · 2 ilçe", t1.Satirlar[2].Degerler[1]); // 12 ilçeden 2'si yüklü
        Assert.Equal("DSP'nin girdiği ilçeler (1 ilçe)", t1.Satirlar[3].Degerler[1]);
        Assert.Equal(0.5m, t1.Satirlar[2].Degerler[4]);
        var t2 = b.Bolumler[1];
        Assert.Equal(["#", "İlçe", "2009 DSP %", "2024 DSP %"], t2.Sutunlar.Select(s => s.Baslik));
        Assert.True(t2.Satirlar[0].SolukMu(2));            // Derince 2009 gri
        Assert.Null(t2.Satirlar[1].Degerler[3]);            // Gebze 2024 pusulada değil → —
        Assert.Equal(1, t2.Satirlar[^1].Degerler[3]);       // DSP'nin girdiği ilçe sayısı 2024
        Assert.Contains(t2.Notlar, n => n.Contains(ErimeHesabi.KapsamUyarisi));
        Assert.Equal("il_KOCAELİ_belediye-meclisi_tek-secim_2024", b.DosyaAdi);

        // Yıl seçimi
        var o2009 = await IlOzetiHazirlayici.HazirlaAsync(Db, new IlOzetiSorgusu("KOCAELİ", "belediye-meclisi", Gorunum: "tek-secim", Yil: "2009"));
        Assert.Equal(2009, o2009.TekSecim!.Yil);
    }

    [Fact]
    public void TekSecimToplami_HicPusuladaDegilse_DspBos_DahilIlceYoksaToplamYok()
    {
        TekSecimDegeri[] yok = [new(100, null, null, false), new(50, null, null, false)];
        var t = TekSecimOzeti.Topla(yok, yalnizGirdigi: false)!;
        Assert.Equal((150L, (long?)null, (decimal?)null, 2), (t.ToplamOy, t.DspOyu, t.Oran, t.IlceSayisi));
        Assert.Null(TekSecimOzeti.Topla(yok, yalnizGirdigi: true));
        Assert.Null(TekSecimOzeti.Topla([], yalnizGirdigi: false));
    }

    private static IlceOzeti Oz(string ad, decimal? oran, decimal? kayip) =>
        new(new IlceSecenegi(0, $"34-{ad}", ad, "İSTANBUL"), null,
            new IlceErimeSatiri(2024, 100, 1, oran, null, null, null, kayip), 1, 0);

    [Fact]
    public void Sirala_BoslarSonda_EsitlikteAd()
    {
        IlceOzeti[] l = [Oz("ŞİŞLİ", 1m, null), Oz("ADALAR", 2m, 10m), Oz("BAKIRKÖY", 1m, 10m), Oz("ESENYURT", null, 5m)];

        Assert.Equal(["ADALAR", "BAKIRKÖY", "ESENYURT", "ŞİŞLİ"], IlOzetiHazirlayici.Sirala(l, IlSiraAlani.Kayip, true).Select(x => x.Ilce.Ad));
        Assert.Equal(["BAKIRKÖY", "ŞİŞLİ", "ADALAR", "ESENYURT"], IlOzetiHazirlayici.Sirala(l, IlSiraAlani.DspOrani, false).Select(x => x.Ilce.Ad));
        Assert.Equal(["ADALAR", "BAKIRKÖY", "ESENYURT", "ŞİŞLİ"], IlOzetiHazirlayici.Sirala(l, IlSiraAlani.Ad, false).Select(x => x.Ilce.Ad));
    }

    [Fact]
    public void Belge_ToplamSatiriUyariVeGrafik()
    {
        var o = new IlOzeti(["İSTANBUL"], "İSTANBUL", [OyTuru.BelediyeMeclisi], OyTuru.BelediyeMeclisi,
            [Oz("ESENYURT", 0.21m, 3564m) with { SupheliMahalle = 3 }], null,
            new IlceErimeSatiri(2024, 463488, 975, 0.21m, -0.77m, 0.21m, 4539m, 3564m), IlSiraAlani.Kayip, true,
            new IlOzetiSorgusu("İSTANBUL", "belediye-meclisi"));

        var b = RaporBelgeleri.IlOzeti(o, KaynakListesi.Bos, new DateTime(2026, 11, 25));

        Assert.StartsWith("İSTANBUL: 39 ilçeden yüklü olan 1 ilçe (ESENYURT).", b.Uyari);
        var t = Assert.Single(b.Bolumler);
        Assert.Equal(SatirTuru.Uyari, t.Satirlar[0].Tur);            // şüpheli mahalle var
        Assert.Equal(SatirTuru.Toplam, t.Satirlar[^1].Tur);
        Assert.Equal("Yüklü ilçelerin toplamı", t.Satirlar[^1].Degerler[1]);
        Assert.IsType<CubukGrafigi>(Assert.Single(t.GrafikListesi));
        Assert.Equal("il_İSTANBUL_belediye-meclisi", b.DosyaAdi);
    }
}
