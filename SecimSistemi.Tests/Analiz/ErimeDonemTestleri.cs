using SecimSistemi.Domain;
using SecimSistemi.Domain.Analiz;

namespace SecimSistemi.Tests.Analiz;

/// <summary>Erime hesabında birim başına taban yılı (karşılaştırılabilir dönem) ve ilçe düzeyi erime.</summary>
public class ErimeDonemTestleri
{
    private static KarneDegeri K(int kod, int yil, long toplam, long? dsp) =>
        new(kod, $"B{kod}", yil, OyTuru.BelediyeMeclisi, toplam, dsp, dsp is not null);

    [Fact]
    public void TabanYili_BirimBasinaKullanilir()
    {
        KarneDegeri[] d =
        [
            K(1, 2009, 100, 10), K(1, 2019, 100, 4), K(1, 2024, 200, 6),   // 2019'da sınırı değişti
            K(2, 2009, 100, 5), K(2, 2019, 100, 4), K(2, 2024, 200, 6),    // 2009'dan beri sabit
        ];

        var r = ErimeHesabi.Hesapla(d, OyTuru.BelediyeMeclisi, [], new Dictionary<int, int> { [1] = 2019, [2] = 2009 });

        var b1 = r.Satirlar.Single(s => s.BirimKod == 1);
        Assert.Equal((2019, 4m, 3m, 0.75m, 8m, 2m), (b1.TabanYili, b1.TabanOrani!.Value, b1.SonOrani!.Value, b1.KorunmaOrani!.Value, b1.BeklenenOy!.Value, b1.KayipOy!.Value));
        var b2 = r.Satirlar.Single(s => s.BirimKod == 2);
        Assert.Equal((2009, 5m), (b2.TabanYili, b2.TabanOrani!.Value));
        Assert.Equal([2, 1], r.Satirlar.Select(s => s.BirimKod)); // önce en uzun dönem (2009), sonra 2019
    }

    [Fact]
    public void KaleAdaylari_YalnizcaVerilenBirimler()
    {
        KarneDegeri[] d = [K(1, 2009, 100, 50), K(2, 2009, 100, 5), K(3, 2009, 100, 4), K(4, 2009, 100, 3), K(5, 2009, 100, 2)];

        Assert.Equal([1], ErimeHesabi.Kaleler(d));
        Assert.Equal([2], ErimeHesabi.Kaleler(d, new HashSet<int> { 2, 3, 4 })); // 1'in sınırı değişti
    }

    [Fact]
    public void IlceErimesi_2009TabaniylaHerSecim()
    {
        KarneDegeri[] d =
        [
            K(1, 2009, 100, 6), K(2, 2009, 100, 4),     // ilçe: 10 / 200 = %5
            K(1, 2024, 300, 3), K(2, 2024, 200, 2),     // ilçe: 5 / 500 = %1
        ];

        var satirlar = ErimeHesabi.IlceErimesi(d, OyTuru.BelediyeMeclisi);

        Assert.Equal([2009, 2024], satirlar.Select(s => s.Yil));
        var son = satirlar[1];
        Assert.Equal((500L, 5L, 1m, -4m, 0.2m, 25m, 20m),
            (son.ToplamOy, son.DspOyu!.Value, son.Oran!.Value, son.PuanFarki!.Value, son.KorunmaOrani!.Value, son.BeklenenOy!.Value, son.KayipOy!.Value));
        Assert.Equal(1m, satirlar[0].KorunmaOrani);
    }

    [Fact]
    public void IlceErimesi_PusuladaOlmayanSecimdeBos()
    {
        var satirlar = ErimeHesabi.IlceErimesi([K(1, 2009, 100, 5), K(1, 2024, 300, null)], OyTuru.BelediyeMeclisi);

        var son = satirlar.Single(s => s.Yil == 2024);
        Assert.Null(son.Oran);
        Assert.Null(son.DspOyu);
        Assert.Null(son.KayipOy);
        Assert.Equal(300, son.ToplamOy);
    }

    // ---------- K46: kapsamı farklı yıl (Kocaeli 2009: köyler belediye seçimine katılmadı) ----------

    private static KarneDegeri B(int kod, int yil, long toplam, long? dsp) =>
        new(kod, $"B{kod}", yil, OyTuru.BuyuksehirBaskani, toplam, dsp, dsp is not null);

    [Fact]
    public void KapsamFarkliYillar_KarsilastirmaSerisindeFazlaBirimOlanYil()
    {
        // 2009: meclis yalnızca 1 (mahalle), büyükşehir 1 ve 2 (köy). 2014: ikisi de 1 ve 2.
        KarneDegeri[] meclis = [K(1, 2009, 100, 5), K(1, 2014, 100, 4), K(2, 2014, 100, 1)];
        KarneDegeri[] bs = [B(1, 2009, 100, 5), B(2, 2009, 50, 1), B(1, 2014, 100, 4), B(2, 2014, 100, 1)];

        Assert.Equal([2009], ErimeHesabi.KapsamFarkliYillar(meclis, bs));
    }

    [Fact]
    public void KapsamFarkliYillar_AyniBirimlerdeBos_EsenyurtGibi()
    {
        KarneDegeri[] meclis = [K(1, 2009, 100, 5), K(2, 2009, 100, 5), K(1, 2024, 100, 4)];
        KarneDegeri[] bs = [B(1, 2009, 100, 5), B(2, 2009, 100, 5), B(1, 2024, 100, 4)];

        Assert.Empty(ErimeHesabi.KapsamFarkliYillar(meclis, bs));
    }

    [Fact]
    public void KapsamKarsilastirmasi_YalnizcaBelediyeSerileri()
    {
        Assert.Equal(OyTuru.BuyuksehirBaskani, ErimeHesabi.KapsamKarsilastirmasi(OyTuru.BelediyeMeclisi));
        Assert.Equal(OyTuru.BuyuksehirBaskani, ErimeHesabi.KapsamKarsilastirmasi(OyTuru.BelediyeBaskani));
        Assert.Null(ErimeHesabi.KapsamKarsilastirmasi(OyTuru.BuyuksehirBaskani)); // büyükşehirde 2009 tabanı geçerli
    }

    [Fact]
    public void IlceErimesi_2009KapsamiFarkliysaTaban2014_2009GorunurAmaKarsilastirilmaz()
    {
        KarneDegeri[] d =
        [
            K(1, 2009, 100, 10),                        // %10, yalnızca belediye sınırı
            K(1, 2014, 100, 3), K(2, 2014, 100, 1),     // %2
            K(1, 2024, 200, 2), K(2, 2024, 200, 2),     // %1
        ];

        var satirlar = ErimeHesabi.IlceErimesi(d, OyTuru.BelediyeMeclisi, new HashSet<int> { 2009 });

        Assert.All(satirlar, s => Assert.Equal(2014, s.TabanYili));
        var s09 = satirlar[0];
        Assert.True(s09.KapsamFarkli);
        Assert.Equal(10m, s09.Oran);                    // değer görünür
        Assert.Null(s09.PuanFarki);                     // ama tabanla karşılaştırılmaz
        Assert.Null(s09.KorunmaOrani);
        Assert.Null(s09.KayipOy);
        var s14 = satirlar[1];
        Assert.False(s14.KapsamFarkli);
        Assert.True(s14.TabanMi);
        Assert.Equal((0m, 1m), (s14.PuanFarki!.Value, s14.KorunmaOrani!.Value));
        var s24 = satirlar[2];                          // %1, tabana (%2) göre: −1 puan, korunma 0,5, beklenen 8, kayıp 4
        Assert.Equal((-1m, 0.5m, 8m, 4m), (s24.PuanFarki!.Value, s24.KorunmaOrani!.Value, s24.BeklenenOy!.Value, s24.KayipOy!.Value));
    }

    [Fact]
    public void IlceErimesi_KapsamVerilmezseEskisiGibi2009Tabani()
    {
        KarneDegeri[] d = [K(1, 2009, 100, 10), K(1, 2014, 100, 2)];

        var kapsamsiz = ErimeHesabi.IlceErimesi(d, OyTuru.BelediyeMeclisi);
        var bosKapsam = ErimeHesabi.IlceErimesi(d, OyTuru.BelediyeMeclisi, new HashSet<int>());

        Assert.Equal(kapsamsiz, bosKapsam);
        Assert.All(kapsamsiz, s => Assert.Equal((2009, false), (s.TabanYili, s.KapsamFarkli)));
        Assert.Equal(-8m, kapsamsiz[1].PuanFarki);
    }
}
