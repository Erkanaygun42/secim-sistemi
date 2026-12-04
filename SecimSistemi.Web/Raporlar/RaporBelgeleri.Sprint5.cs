using SecimSistemi.Domain.Analiz;
using Soz = SecimSistemi.Web.Raporlar.SutunSozlugu;

namespace SecimSistemi.Web.Raporlar;

/// <summary>Mahalle grupları, öncelik listesi ve meclis hesaplayıcısının Excel/PDF belgeleri (sayfalarla aynı hazırlayıcılardan).</summary>
public static partial class RaporBelgeleri
{
    // ---------------- Mahalle grupları ----------------

    public static RaporBelgesi Gruplar(GrupSonuclari s, KaynakListesi kaynaklar, DateTime uretim)
    {
        var ilce = s.Ilce ?? throw new ArgumentException("İlçe yok.", nameof(s));
        var g = s.Gruplar ?? throw new ArgumentException("Grup yok.", nameof(s));
        var bolumler = new List<TabloBolumu>();

        Sutun[] ozetSutunlari = [new(Soz.Grup), new("Tanım"), new("Mahalle", HucreTuru.Tamsayi), new("Son toplam oy", HucreTuru.Tamsayi)];
        var ozet = Enum.GetValues<MahalleGrubu>().Select(x => new RaporSatiri(
            [Metinler.Ad(x), Metinler.Tanim(x), g.Sayi(x), g.Satirlar.Where(m => m.Grup == x).Sum(m => m.SonToplamOy ?? 0)])).ToList();
        bolumler.Add(new TabloBolumu("Gruplar", "Gruplar",
            $"Bu eşikle ({GrupAyarlari.Metin(g.Esikler)}) {g.DegismeyenSayisi} mahalle \"değişmedi\" sayıldı." +
            (g.Satirlar.Count(m => m.Grup is null) is > 0 and var grupsuz ? $" {grupsuz} mahallenin grubu hesaplanamadı." : ""),
            ozetSutunlari, ozet, []));

        Sutun[] kareSutunlari = [new("Kare"), new(Soz.BugunkuGuc), new(Soz.Egilim), new("Mahalle", HucreTuru.Tamsayi), new("Son toplam oy", HucreTuru.Tamsayi), new("Mahalleler")];
        var kareler = s.Kareler().Select(k => new RaporSatiri(
        [
            k.Ad, k.Guclu ? "ilçenin üstünde" : "ilçenin altında", k.Yukseldi ? "korudu ya da yükseldi (puan farkı ≥ 0)" : "geriledi (puan farkı < 0)",
            k.Sayi, k.ToplamOy, string.Join(", ", k.Mahalleler.Select(m => m.BirimAdi)),
        ])).ToList();
        bolumler.Add(new TabloBolumu("Bugünkü güç × eğilim", "2x2",
            "Bugünkü güç: son oran ilçenin son oranının üstünde mi. Eğilim: dönem içi puan farkı. Gruplar ise dönem başındaki güce göredir.",
            kareSutunlari, kareler, [], RaporGrafikleri.GucEgilim(s) is { } dg ? [dg] : null));

        Sutun[] sutunlar =
        [
            new(Soz.Kod, HucreTuru.Kod), new(Soz.Mahalle), new(Soz.Donem), new(Soz.Grup), new(Soz.DonemBasindakiGuc, HucreTuru.Puan),
            new(Soz.BugunkuGuc, HucreTuru.Puan), new("Puan farkı", HucreTuru.Puan, Soz.PuanTabana), new(Soz.OyDegisimi, HucreTuru.Tamsayi),
            new($"{Soz.GoreliDegisim.Ad} %", HucreTuru.Puan, Soz.GoreliDegisim), new(Soz.Egilim), new(Soz.Uyari),
        ];
        var satirlar = g.Satirlar.Select(m =>
        {
            var uyari = s.Erime.Uyari(m.BirimKod);
            return new RaporSatiri(
            [
                m.BirimKod, m.BirimAdi, s.Erime.Sinir?.Birim(m.BirimKod)?.Donem, m.Grup is { } gr ? Metinler.Ad(gr) : m.Not,
                m.DonemBasindakiGuc, m.BugunkuGuc, m.PuanFarki, m.OyDegisimi, m.GoreliDegisim * 100,
                m.Egilim is { } e ? Metinler.Ad(e) : null, uyari,
            ], uyari is null ? SatirTuru.Normal : SatirTuru.Uyari);
        }).ToList();
        bolumler.Add(new TabloBolumu("Mahalleler", "Mahalleler", null, sutunlar, satirlar, []));

        return new RaporBelgesi("Mahalle grupları", s.FiltreOzeti, kaynaklar, uretim, bolumler,
            [.. GrupNotlari, .. OrtakNotlar(s.Erime.Sinir?.Esikler)], $"gruplar_{ilce.Kod}_{Metinler.Kod(s.Erime.OyTuru)}");
    }

    // ---------------- Öncelik listesi ----------------

    public static RaporBelgesi Oncelik(GrupSonuclari s, KaynakListesi kaynaklar, DateTime uretim)
    {
        var ilce = s.Ilce ?? throw new ArgumentException("İlçe yok.", nameof(s));
        Sutun[] sutunlar =
        [
            new("#", HucreTuru.Kod), new(Soz.Kod, HucreTuru.Kod), new(Soz.Mahalle), new(Soz.Grup), new(Soz.Kayip, HucreTuru.Tamsayi),
            new("Toplam oy", HucreTuru.Tamsayi, Soz.SonToplam), new(Soz.Buyukluk, HucreTuru.Kod), new(Soz.Neden),
        ];
        var bolumler = s.SuzulmusOncelik().Select(l => new TabloBolumu(
            $"Dönem {l.Donem} · {l.Satirlar.Count} mahalle", $"Dönem {l.Donem}", null, sutunlar,
            l.Satirlar.Select(x => new RaporSatiri(
            [
                x.Sira, x.Grup.BirimKod, x.Grup.BirimAdi, x.Grup.Grup is { } g ? Metinler.Ad(g) : null, x.KayipOy, x.Grup.SonToplamOy,
                x.BuyuklukSirasi, OncelikCumlesi.Yaz(x),
            ], x.SupheliYillar.Count > 0 ? SatirTuru.Uyari : SatirTuru.Normal)).ToList(),
            s.Sorgu.GrupSecimi is null ? [] : ["Grup süzgeci açık: # sütunu mahallenin süzülmemiş dönem listesindeki sırasıdır."])).ToList();

        var ek = (s.Sorgu.Grup is { } gk ? $"_{gk}" : "") + (s.Sorgu.Donem is { } d ? $"_{d}" : "");
        return new RaporBelgesi("Öncelik listesi", $"{s.FiltreOzeti} · süzgeç: {s.SuzgecOzeti}", kaynaklar, uretim, bolumler,
            [.. OncelikNotlari, .. OrtakNotlar(s.Erime.Sinir?.Esikler)], $"oncelik_{ilce.Kod}_{Metinler.Kod(s.Erime.OyTuru)}{ek}");
    }

    // ---------------- Meclis hesaplayıcısı ----------------

    public static RaporBelgesi Meclis(MeclisSonuclari m, KaynakListesi kaynaklar, DateTime uretim)
    {
        var ilce = m.Ilce ?? throw new ArgumentException("İlçe yok.", nameof(m));
        var secim = m.Secim ?? throw new ArgumentException("Seçim yok.", nameof(m));
        var mevcut = m.Mevcut ?? throw new ArgumentException("Meclis sonucu yok.", nameof(m));
        var bolumler = new List<TabloBolumu>();

        var senaryo = m.Senaryo;
        Sutun[] sutunlar =
        [
            new(Soz.Liste), new(Soz.MeclisOyu, HucreTuru.Tamsayi), new("%", HucreTuru.Oran, Soz.DspOrani), new(Soz.Baraj),
            new(Soz.KalanOy, HucreTuru.Tamsayi), new(Soz.Bolmeyle, HucreTuru.Kod), new(Soz.KontenjanUye, HucreTuru.Kod), new(Soz.ToplamUye, HucreTuru.Kod),
            .. senaryo is null ? Array.Empty<Sutun>() : [new Sutun($"+{Metinler.Oy(m.EkOy)} oyla üye", HucreTuru.Kod)],
        ];
        var satirlar = mevcut.Listeler.Where(l => l.Toplam > 0 || l.Ad == MeclisSonuclari.Hedef || l.Oran >= 1).Select(l => new RaporSatiri(
        [
            l.Ad, l.Oy, l.Oran, l.BarajiGecti ? "geçti" : null, l.BarajiGecti ? l.KalanOy : null, l.Koltuk, l.Kontenjan, l.Toplam,
            .. senaryo is null ? Array.Empty<object?>() : [senaryo.Koltuk(l.Ad)],
        ], l.Ad == MeclisSonuclari.Hedef ? SatirTuru.Vurgu : SatirTuru.Normal)).ToList();
        var notlar = new List<string>();
        if (mevcut.KuraListeleri.Count > 0)
            notlar.Add($"Son üyelikte eşit paylar var ({string.Join(", ", mevcut.KuraListeleri)}): kanuna göre kura çekilir; hesap üyeliği toplam oyu fazla olana verdi.");
        if (m.Hata is not null) notlar.Add(m.Hata);
        bolumler.Add(new TabloBolumu($"{ilce.Ad} · {secim.Yil} · belediye meclisi", "Dağılım",
            $"{mevcut.UyeSayisi} üye ({mevcut.KontenjanSayisi} kontenjan{(mevcut.KontenjanAlan is { } ka ? $", {ka}" : "")}) · geçerli oy {Metinler.Oy(mevcut.GecerliOy)} · " +
            $"baraj {Metinler.Oy(mevcut.BarajOyu)} oyun üstü. DSP satırı kalın.",
            sutunlar, satirlar, notlar));

        if (m.DspVar)
        {
            var dsp = mevcut.Liste(MeclisSonuclari.Hedef)!;
            Sutun[] esikSutunlari = [new("Hedef"), new(Soz.EkOy, HucreTuru.Tamsayi), new("DSP'nin oyu", HucreTuru.Tamsayi)];
            var esik = new List<RaporSatiri>
            {
                new(["Barajı geçmek", m.BarajIcin, m.BarajIcin is { } b ? dsp.Oy + b : null]),
            };
            esik.AddRange(m.Esikler.Select(e => new RaporSatiri([$"{e.Koltuk} üye", e.EkOy, dsp.Oy + e.EkOy])));
            bolumler.Add(new TabloBolumu("DSP kaç oy daha alsaydı?", "DSP için ek oy",
                $"DSP {Metinler.Oy(dsp.Oy)} oy (%{Metinler.Oran(dsp.Oran)}), {dsp.Toplam} üye. Ek oy " +
                $"{(m.Kaynak == EkOyKaynagi.YeniSecmen ? "yeni seçmenden geliyor (geçerli oy toplamı da artar)" : "en büyük partiden alınıyor (toplam değişmez)")}.",
                esikSutunlari, esik, m.Esikler.Count == 0 ? ["Bu kaynakla bir sonraki üyeliğe ulaşılamıyor."] : []));
        }

        var dosya = $"meclis_{ilce.Kod}_{secim.Yil}_{m.UyeSayisi}" + (m.EkOy > 0 ? $"_ek{m.EkOy}" : "");
        return new RaporBelgesi("Belediye meclisi hesaplayıcı", m.FiltreOzeti, kaynaklar, uretim, bolumler,
            [.. MeclisNotlari, $"Veri kaynağı: {Metinler.VeriKaynagi}."], dosya, m.UyeUyarisi);
    }

    // ---------------- İl özeti ----------------

    public static readonly string[] IlNotlari =
    [
        "Değerler her ilçenin tamamı içindir (erime raporundaki ilçe tablosuyla aynı hesap). Taban 2009; son seçim, DSP'nin o oy türünde pusulada olduğu en son yerel seçim.",
        "İlçe sınırlarının 2009'dan beri değişmediği varsayılır (doğrulanmadı).",
        "Toplam satırı yalnızca yüklü ilçelerin toplamıdır; il geneli değildir.",
    ];

    /// <param name="tabanFarkli">2009 kapsamı farklı satır varsa (K46) taban yılı ve gri 2009 sütunları eklenir.</param>
    public static Sutun[] IlSutunlari(bool tabanFarkli = false) =>
    [
        new("#", HucreTuru.Kod), new(Soz.Ilce), new(Soz.MahalleSayisi, HucreTuru.Kod), new(Soz.SonYil, HucreTuru.Kod),
        new(Soz.ToplamOy, HucreTuru.Tamsayi), new(Soz.DspOyu, HucreTuru.Tamsayi), new(Soz.DspOrani, HucreTuru.Oran),
        tabanFarkli ? new("Taban DSP %", HucreTuru.Oran, Soz.TabanOraniIlce) : new(Soz.TabanOraniIlce, HucreTuru.Oran),
        .. tabanFarkli ? (Sutun[])[new("Taban yılı", HucreTuru.Kod), new($"2009 % ({ErimeHesabi.KapsamUyarisi})", HucreTuru.Oran)] : [],
        new(tabanFarkli ? "Puan (tabana göre)" : $"Puan ({Metinler.Yonelme(ErimeHesabi.TabanYili)} göre)", HucreTuru.Puan, Soz.PuanTabana),
        new(Soz.Korunma, HucreTuru.Katsayi), new("Beklenen oy", HucreTuru.Tamsayi, Soz.Beklenen), new("Kayıp oy", HucreTuru.Tamsayi, Soz.Kayip),
        new(Soz.SupheliMahalle, HucreTuru.Kod),
    ];

    /// <summary>Taban sütunundan sonra eklenen sütunların değerleri (yalnızca tabanı farklı satır varsa).</summary>
    private static object?[] TabanEkleri(bool tabanFarkli, IlceErimeSatiri? taban, IlceErimeSatiri? kapsamFarkli2009) =>
        tabanFarkli ? [taban?.Yil, kapsamFarkli2009?.Oran] : [];

    public static RaporBelgesi IlOzeti(IlOzeti o, KaynakListesi kaynaklar, DateTime uretim)
    {
        var il = o.Il ?? throw new ArgumentException("İl yok.", nameof(o));
        var tf = o.TabanFarkliVar;
        IReadOnlySet<int>? soluk = tf ? new HashSet<int> { 9 } : null; // 2009 % sütunu gri yazılır
        var satirlar = o.Ilceler.Select((x, i) => new RaporSatiri(
        [
            i + 1, x.Ilce.Ad, x.MahalleSayisi, x.Son?.Yil, x.Son?.ToplamOy, x.Son?.DspOyu, x.Oran, x.Taban?.Oran,
            .. TabanEkleri(tf, x.Taban, x.KapsamFarkli2009), x.Puan, x.Korunma,
            x.Son?.BeklenenOy, x.Kayip, x.SupheliMahalle,
        ], x.SupheliMahalle > 0 ? SatirTuru.Uyari : SatirTuru.Normal, Soluk: soluk)).ToList();
        // Toplam DSP'nin bazı ilçelerde pusulada olmaması yüzünden hesaplanmadıysa hücrelerde "hesaplanmadı" (K47);
        // açıklamanın tamamı tablonun altındaki notta.
        const string Yok = "hesaplanmadı";
        bool sonYok = o.ToplamSonAciklamasi is not null, tabanYok = sonYok || o.ToplamTabanAciklamasi is not null;
        object? S(object? deger, bool yok) => yok ? Yok : deger;
        satirlar.Add(new RaporSatiri(
        [
            null, "Yüklü ilçelerin toplamı", o.Ilceler.Sum(x => x.MahalleSayisi), o.ToplamSon?.Yil, o.ToplamSon?.ToplamOy, S(o.ToplamSon?.DspOyu, sonYok),
            S(o.ToplamSon?.Oran, sonYok), S(o.ToplamTaban?.Oran, tabanYok), .. TabanEkleri(tf, o.ToplamTaban, o.ToplamKapsamFarkli2009),
            S(o.ToplamSon?.PuanFarki, tabanYok), S(o.ToplamSon?.KorunmaOrani, tabanYok), S(o.ToplamSon?.BeklenenOy, tabanYok),
            S(o.ToplamSon?.KayipOy, tabanYok), o.Ilceler.Sum(x => x.SupheliMahalle),
        ], SatirTuru.Toplam, Soluk: soluk));
        string[] toplamNotlari =
        [
            .. o.ToplamSonAciklamasi is { } sa ? [$"Toplam satırı: {sa}."] : Array.Empty<string>(),
            .. o.ToplamTabanAciklamasi is { } ta && o.ToplamSonAciklamasi is null ? [$"Toplam satırının tabanı: {ta}."] : Array.Empty<string>(),
        ];

        var grafikler = new List<Grafik>();
        if (RaporGrafikleri.IlKayip(o) is { } kg) grafikler.Add(kg);
        var aciklama = (o.IlGeneliMetni is { } ig ? ig + " " : "") + "Satırdaki şüpheli mahalle sayısı sıfırdan büyükse satır sarıdır.";
        var tablo = new TabloBolumu($"{il} · {Metinler.Ad(o.OyTuru)} · ilçeler", "İlçeler", aciklama, IlSutunlari(tf), satirlar,
            [.. toplamNotlari, .. o.KapsamNotu is { } kn ? [$"⚠ {kn}"] : Array.Empty<string>()], grafikler);
        return new RaporBelgesi($"İl özeti · {il}", o.FiltreOzeti, kaynaklar, uretim, [tablo],
            [.. IlNotlari, .. o.KapsamNotu is { } n ? [n] : Array.Empty<string>(), $"Veri kaynağı: {Metinler.VeriKaynagi}."], $"il_{il}_{Metinler.Kod(o.OyTuru)}", o.KapsamUyarisi);
    }
}
