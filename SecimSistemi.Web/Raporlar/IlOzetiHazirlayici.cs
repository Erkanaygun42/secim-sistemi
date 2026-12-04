using Microsoft.EntityFrameworkCore;
using SecimSistemi.Data;
using SecimSistemi.Data.Analiz;
using SecimSistemi.Domain;
using SecimSistemi.Domain.Analiz;

namespace SecimSistemi.Web.Raporlar;

/// <summary>İl özetinin sıralanabilir sütunları.</summary>
public enum IlSiraAlani { Ad, DspOrani, Puan, Korunma, Kayip }

/// <summary>İl özetinin adresteki filtreleri: <c>?il=İSTANBUL&amp;oy-turu=belediye-meclisi&amp;sirala=kayip&amp;yon=azalan</c>.</summary>
/// <param name="Gorunum">Boş: erime (dönem) görünümü; <c>tek-secim</c>: tek seçim görünümü.</param>
/// <param name="Yil">Tek seçim görünümünde seçilen yıl.</param>
public sealed record IlOzetiSorgusu(string? Il, string? OyTuru, string? Sirala = null, string? Yon = null, string? Gorunum = null, string? Yil = null)
{
    public const string TekSecimKodu = "tek-secim";

    public bool TekSecimMi => Gorunum == TekSecimKodu;

    public static readonly IReadOnlyDictionary<string, IlSiraAlani> SiraKodlari = new Dictionary<string, IlSiraAlani>
    {
        ["ad"] = IlSiraAlani.Ad, ["dsp-orani"] = IlSiraAlani.DspOrani, ["puan"] = IlSiraAlani.Puan,
        ["korunma"] = IlSiraAlani.Korunma, ["kayip"] = IlSiraAlani.Kayip,
    };

    public static string Kod(IlSiraAlani a) => SiraKodlari.First(x => x.Value == a).Key;

    public static IlOzetiSorgusu Oku(IQueryCollection q) => new(q["il"], q["oy-turu"], q["sirala"], q["yon"], q["gorunum"], q["yil"]);

    public Dictionary<string, object?> Parametreler() => new() { ["il"] = Il, ["oy-turu"] = OyTuru, ["sirala"] = Sirala, ["yon"] = Yon, ["gorunum"] = Gorunum, ["yil"] = Yil };

    public string SorguMetni() =>
        string.Join("&", Parametreler().Where(p => p.Value is not null).Select(p => $"{p.Key}={Uri.EscapeDataString((string)p.Value!)}"));
}

/// <summary>Bir ilçenin il özetindeki satırı: ilçenin tamamı için taban yılı (2009; kapsamı farklıysa 2014, K46) ve son seçim.</summary>
/// <param name="Son">Son seçim: o seride DSP'nin pusulada olduğu en son yerel seçim; yoksa en son seçim.</param>
/// <param name="SupheliMahalle">Son seçimde dönemi şüpheli (sınır kararı girilmemiş) mahalle sayısı.</param>
/// <param name="KapsamFarkli2009">2009'un kapsamı farklıysa 2009 satırı (gri gösterilir, taban değildir); değilse boş.</param>
public sealed record IlceOzeti(IlceSecenegi Ilce, IlceErimeSatiri? Taban, IlceErimeSatiri? Son, int MahalleSayisi, int SupheliMahalle,
    IlceErimeSatiri? KapsamFarkli2009 = null)
{
    public decimal? Oran => Son?.Oran;
    public decimal? Puan => Son?.PuanFarki;
    public decimal? Korunma => Son?.KorunmaOrani;
    public decimal? Kayip => Son?.KayipOy;
}

/// <summary>
/// İl geneli ölçüsü: büyükşehir başkanı serisinin bütün yüklü ilçelerdeki toplamı (taban 2009). Büyükşehir başkanı seçimine
/// ilçelerin tamamı katılır ve DSP her ilçede aynı adayla pusuladadır; bu yüzden il düzeyinde karşılaştırılabilir (K47).
/// </summary>
/// <param name="PusulaDisiIlceler">Yıl → DSP'nin pusulada olmadığı ilçeler.</param>
public sealed record IlGeneliOzeti(IlceErimeSatiri? Taban, IlceErimeSatiri? Son, int IlceSayisi,
    IReadOnlyDictionary<int, IReadOnlyList<string>> PusulaDisiIlceler)
{
    public string? Aciklama(IlceErimeSatiri? satir) => IlOzeti.HesaplanmadiAciklamasi(satir, PusulaDisiIlceler);
}

/// <param name="Toplam">Yüklü ilçelerin toplamı (il geneli değil, tanımlı ilçe sayısı kadar).</param>
/// <param name="PusulaDisiIlceler">Seçilen seride yıl → DSP'nin pusulada olmadığı ilçeler (toplam o yıl hesaplanmaz, K47).</param>
/// <param name="IlGeneli">Büyükşehir başkanı serisinin il toplamı; ilde büyükşehir başkanı seçimi yoksa boş.</param>
public sealed record IlOzeti(
    IReadOnlyList<string> Iller, string? Il, IReadOnlyList<OyTuru> Seriler, OyTuru OyTuru,
    IReadOnlyList<IlceOzeti> Ilceler, IlceErimeSatiri? ToplamTaban, IlceErimeSatiri? ToplamSon,
    IlSiraAlani Alan, bool Azalan, IlOzetiSorgusu Sorgu, IlceErimeSatiri? ToplamKapsamFarkli2009 = null,
    IReadOnlyDictionary<int, IReadOnlyList<string>>? PusulaDisiIlceler = null, IlGeneliOzeti? IlGeneli = null,
    TekSecimOzeti? TekSecim = null)
{
    /// <summary>
    /// Toplam satırı DSP'nin bazı ilçelerde pusulada olmaması yüzünden hesaplanmadıysa açıklama (K47):
    /// "DSP 9 ilçede pusulada değildi, il toplamı hesaplanmadı (2024: ...)". Hesaplandıysa ya da başka sebeple boşsa boş.
    /// </summary>
    public static string? HesaplanmadiAciklamasi(IlceErimeSatiri? satir, IReadOnlyDictionary<int, IReadOnlyList<string>>? pusulaDisi) =>
        satir is { Oran: null } && pusulaDisi?.GetValueOrDefault(satir.Yil) is { Count: > 0 } l
            ? $"DSP {l.Count} ilçede pusulada değildi, il toplamı hesaplanmadı ({satir.Yil}: {string.Join(", ", l.Order(Siralama.Turkce))})"
            : null;

    /// <summary>Toplamın son seçimi hesaplanmadıysa açıklaması.</summary>
    public string? ToplamSonAciklamasi => HesaplanmadiAciklamasi(ToplamSon, PusulaDisiIlceler);

    /// <summary>Toplamın tabanı hesaplanmadıysa açıklaması.</summary>
    public string? ToplamTabanAciklamasi => HesaplanmadiAciklamasi(ToplamTaban, PusulaDisiIlceler);

    /// <summary>İl geneli ölçüsünün tek cümlelik özeti; büyükşehir başkanı serisi yoksa boş.</summary>
    public string? IlGeneliMetni
    {
        get
        {
            if (IlGeneli is not { Son: { } s } g) return null;
            var bas = $"İl geneli ölçüsü · büyükşehir başkanı (bütün ilçeleri kapsar, {g.IlceSayisi} ilçe) · {s.Yil}: ";
            if (g.Aciklama(s) is { } a) return bas + a + ".";
            var taban = g.Aciklama(g.Taban) is { } ta ? $"taban: {ta}"
                : $"{g.Taban?.Yil ?? ErimeHesabi.TabanYili}'da %{Metinler.Oran(g.Taban?.Oran)}, puan farkı {Metinler.Puan(s.PuanFarki)}, kayıp {Metinler.Oy(s.KayipOy)} oy";
            return bas + $"DSP {Metinler.Oy(s.DspOyu)} oy (%{Metinler.Oran(s.Oran)}); {taban}.";
        }
    }

    /// <summary>Tabanı 2009 olmayan (2009 kapsamı farklı) satır var mı.</summary>
    public bool TabanFarkliVar => ToplamKapsamFarkli2009 is not null || Ilceler.Any(i => i.KapsamFarkli2009 is not null);

    /// <summary>Kapsam notu (K46): yalnızca tabanı farklı satır varsa.</summary>
    public string? KapsamNotu => TabanFarkliVar
        ? $"Gri değerler: {ErimeHesabi.KapsamUyarisi}. 2009 belediye meclisi ve belediye başkanı seçimlerine yalnızca belediye " +
          "sınırındaki mahalleler katıldı (köyler katılmadı); 2014'ten sonra ilçenin tamamı katılıyor. Bu ilçelerde ve toplamda " +
          "erimenin tabanı 2014'tür; 2009 değeri yalnızca bilgi içindir. Büyükşehir başkanı serisinde taban 2009 kalır."
        : null;

    /// <summary>İlin bilinen ilçe sayısı (uyarı için); bilinmiyorsa boş.</summary>
    public int? IlinIlceSayisi => Il is null ? null : IlOzetiHazirlayici.IlceSayilari.GetValueOrDefault(Il);

    /// <summary>Yalnızca bazı ilçeler yüklüyse uyarı: il toplamı il geneli değildir.</summary>
    public string? KapsamUyarisi => IlinIlceSayisi is { } n && Ilceler.Count < n
        ? $"{Il}: {n} ilçeden yüklü olan {Ilceler.Count} ilçe ({string.Join(", ", Ilceler.Select(i => i.Ilce.Ad).Order(Siralama.Turkce))}). " +
          "Toplam satırı yalnızca yüklü ilçelerin toplamıdır, il geneli değildir."
        : null;

    public string FiltreOzeti => Il is null ? "" :
        $"{Il} · {Metinler.Ad(OyTuru)} · {Ilceler.Count} ilçe · taban {ErimeHesabi.TabanYili}{(TabanFarkliVar ? " (2009 kapsamı farklı olanlarda 2014)" : "")} · sıra: {SiraAdi(Alan)} {(Azalan ? "azalan" : "artan")}";

    public static string SiraAdi(IlSiraAlani a) => a switch
    {
        IlSiraAlani.Ad => "ilçe adı",
        IlSiraAlani.DspOrani => "DSP oranı",
        IlSiraAlani.Puan => "puan farkı",
        IlSiraAlani.Korunma => "korunma",
        IlSiraAlani.Kayip => "kayıp oy",
        _ => a.ToString(),
    };
}

/// <summary>
/// İl özeti: ildeki yüklü ilçeleri DSP oranına, erimeye (2009'a göre puan farkı ve korunma) ve kayıp oya göre sıralar.
/// Değerler erime raporunun ilçe tablosuyla aynı hesaptır (<see cref="ErimeHesabi.IlceErimesi"/>). Yeni ilçe yüklenince
/// kendiliğinden görünür.
/// </summary>
public sealed class IlOzetiHazirlayici(IDbContextFactory<SecimDbContext> fabrika)
{
    /// <summary>İllerin ilçe sayısı (kapsam uyarısı için). Yeni il eklendiğinde buraya yazılır.</summary>
    public static readonly IReadOnlyDictionary<string, int> IlceSayilari = new Dictionary<string, int>
    {
        ["İSTANBUL"] = 39,
        ["KOCAELİ"] = 12,
    };

    private static readonly OyTuru[] YerelSeriler = [OyTuru.BelediyeMeclisi, OyTuru.BelediyeBaskani, OyTuru.BuyuksehirBaskani, OyTuru.IlGenelMeclisi];

    public async Task<IlOzeti> HazirlaAsync(IlOzetiSorgusu sorgu, CancellationToken ct = default)
    {
        await using var db = await fabrika.CreateDbContextAsync(ct);
        return await HazirlaAsync(db, sorgu, ct);
    }

    /// <summary>Verilen bağlantıyla (testler aynı transaction içinde çağırır).</summary>
    public static async Task<IlOzeti> HazirlaAsync(SecimDbContext db, IlOzetiSorgusu sorgu, CancellationToken ct = default)
    {
        var karne = new KarneServisi(db);
        var tumu = await karne.IlcelerAsync(ct);
        var iller = tumu.Select(i => i.IlAdi).Distinct().ToList();
        var il = iller.FirstOrDefault(x => x == sorgu.Il) ?? iller.FirstOrDefault();
        var alan = sorgu.Sirala is not null && IlOzetiSorgusu.SiraKodlari.TryGetValue(sorgu.Sirala, out var a) ? a : IlSiraAlani.Kayip;
        var azalan = sorgu.Yon is null ? alan != IlSiraAlani.Ad : sorgu.Yon != "artan";

        var ilceler = tumu.Where(i => i.IlAdi == il).ToList();
        var ids = ilceler.Select(i => i.Id).ToList();
        var mevcut = await db.MahalleKarnesi.AsNoTracking()
            .Where(k => ids.Contains(k.IlceId) && k.SecimTuru == SecimTuru.Yerel)
            .Select(k => k.OyTuru).Distinct().ToListAsync(ct);
        var seriler = YerelSeriler.Where(mevcut.Contains).ToList();
        var oyTuru = Metinler.OyTuruCoz(sorgu.OyTuru) is { } o && seriler.Contains(o) ? o : seriler.FirstOrDefault();

        var servis = new ErimeRaporuServisi(db);
        var ozetler = new List<IlceOzeti>();
        var hamlar = new List<IReadOnlyList<KarneDegeri>>();
        var tekSecim = new List<TekSecimIlcesi>();
        var buyuksehir = new List<KarneDegeri>();
        var pusulaDisi = new Dictionary<int, List<string>>();
        var bsPusulaDisi = new Dictionary<int, List<string>>();
        var bsIlceSayisi = 0;
        // Kapsam karşılaştırması (K46): belediye meclisi ve belediye başkanında büyükşehir başkanı satırları da okunur.
        // Büyükşehir başkanı satırları il geneli ölçüsü için de okunur (K47).
        var karsilastirma = ErimeHesabi.KapsamKarsilastirmasi(oyTuru) ?? oyTuru;
        foreach (var ilce in ilceler)
        {
            var hepsi = await db.MahalleKarnesi.AsNoTracking()
                .Where(k => k.IlceId == ilce.Id && k.SecimTuru == SecimTuru.Yerel
                            && (k.OyTuru == oyTuru || k.OyTuru == karsilastirma || k.OyTuru == OyTuru.BuyuksehirBaskani))
                .Select(k => new KarneDegeri(k.BirimKod, k.BirimAdi, k.Yil, k.OyTuru, k.ToplamOy, k.DspOyu, k.PusuladaMi))
                .ToListAsync(ct);
            var bs = hepsi.Where(k => k.OyTuru == OyTuru.BuyuksehirBaskani).ToList();
            if (bs.Count > 0)
            {
                buyuksehir.AddRange(bs);
                bsIlceSayisi++;
                PusulaDisiEkle(bsPusulaDisi, bs, ilce.Ad);
            }
            var degerler = hepsi.Where(k => k.OyTuru == oyTuru).ToList();
            if (degerler.Count == 0) continue;
            hamlar.Add(hepsi.Where(k => k.OyTuru == oyTuru || k.OyTuru == karsilastirma).ToList());
            PusulaDisiEkle(pusulaDisi, degerler, ilce.Ad);
            var satirlar = ErimeHesabi.IlceErimesi(degerler, oyTuru, ErimeRaporuServisi.KapsamFarkliYillar(hepsi, oyTuru));
            tekSecim.Add(TekSecimOzeti.Ilce(ilce, satirlar));
            var sinir = await new SinirAnaliziServisi(db).HazirlaAsync(ilce.Id, KarneServisi.Esikler, ct: ct);
            var son = SonSatir(satirlar);
            ozetler.Add(new IlceOzeti(ilce, TabanSatiri(satirlar), son,
                son is null ? 0 : degerler.Count(d => d.Yil == son.Yil),
                sinir.Birimler.Count(b => b.SupheliVar), KapsamFarkli2009(satirlar)));
        }

        // Toplam: yüklü ilçelerin bütün mahallelerinin toplamı (aynı hesap, birim kodları ilçeler arasında çakışmaz).
        // Bir ilçede 2009'un kapsamı farklıysa toplamın 2009'u da farklıdır; taban 2014 olur.
        var tumDegerler = hamlar.SelectMany(h => h).ToList();
        var toplam = ErimeHesabi.IlceErimesi(tumDegerler, oyTuru, ErimeRaporuServisi.KapsamFarkliYillar(tumDegerler, oyTuru));
        // Tek seçim görünümü (aynı satırlardan; erime hesabı değişmez). Yıl verilmezse ya da yüklü değilse en son yıl.
        var tsYillar = tekSecim.SelectMany(t => t.Yillar.Keys).Distinct().Order().ToList();
        var tsYil = int.TryParse(sorgu.Yil, out var y) && tsYillar.Contains(y) ? y : tsYillar.LastOrDefault();
        var tekSecimOzeti = tsYillar.Count == 0 ? null : new TekSecimOzeti(tsYillar, tsYil,
            [.. tekSecim.OrderBy(t => t.Ilce.Ad, Siralama.Turkce)],
            il is not null && IlceSayilari.GetValueOrDefault(il) is var n and > 0 && ilceler.Count >= n);
        var tekSecimMi = sorgu.TekSecimMi;
        var cozulmus = new IlOzetiSorgusu(il, seriler.Count == 0 ? null : Metinler.Kod(oyTuru), IlOzetiSorgusu.Kod(alan), azalan ? "azalan" : "artan",
            tekSecimMi ? IlOzetiSorgusu.TekSecimKodu : null, tekSecimMi && tekSecimOzeti is not null ? tsYil.ToString() : null);

        IlGeneliOzeti? ilGeneli = null;
        if (buyuksehir.Count > 0)
        {
            var bsToplam = ErimeHesabi.IlceErimesi(buyuksehir, OyTuru.BuyuksehirBaskani);
            ilGeneli = new IlGeneliOzeti(TabanSatiri(bsToplam), SonSatir(bsToplam), bsIlceSayisi, Salt(bsPusulaDisi));
        }

        return new IlOzeti(iller, il, seriler, oyTuru, Sirala(ozetler, alan, azalan),
            TabanSatiri(toplam), SonSatir(toplam), alan, azalan, cozulmus, KapsamFarkli2009(toplam), Salt(pusulaDisi), ilGeneli, tekSecimOzeti);
    }

    /// <summary>İlçenin DSP'nin pusulada olmadığı yıllarını (herhangi bir birimde pusulada değil) listeye ekler.</summary>
    private static void PusulaDisiEkle(Dictionary<int, List<string>> liste, IEnumerable<KarneDegeri> degerler, string ilce)
    {
        foreach (var yil in degerler.Where(k => !k.PusuladaMi).Select(k => k.Yil).Distinct())
        {
            if (!liste.TryGetValue(yil, out var l)) liste[yil] = l = [];
            l.Add(ilce);
        }
    }

    private static IReadOnlyDictionary<int, IReadOnlyList<string>> Salt(Dictionary<int, List<string>> d) =>
        d.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)kv.Value);

    /// <summary>Tabanın satırı (2009; 2009'un kapsamı farklıysa kapsamı tam ilk seçim).</summary>
    public static IlceErimeSatiri? TabanSatiri(IReadOnlyList<IlceErimeSatiri> satirlar) =>
        satirlar.FirstOrDefault(s => s.TabanMi && !s.KapsamFarkli);

    /// <summary>2009'un kapsamı farklıysa 2009 satırı; değilse boş.</summary>
    public static IlceErimeSatiri? KapsamFarkli2009(IReadOnlyList<IlceErimeSatiri> satirlar) =>
        satirlar.FirstOrDefault(s => s.Yil == ErimeHesabi.TabanYili && s.KapsamFarkli);

    /// <summary>Son seçim: DSP'nin pusulada olduğu en son yıl; hiç yoksa en son yıl.</summary>
    public static IlceErimeSatiri? SonSatir(IReadOnlyList<IlceErimeSatiri> satirlar) =>
        satirlar.LastOrDefault(s => s.Oran is not null) ?? satirlar.LastOrDefault();

    /// <summary>Boş değerler iki yönde de sonda; eşitlikte ilçe adı (Türkçe alfabe).</summary>
    public static IReadOnlyList<IlceOzeti> Sirala(IEnumerable<IlceOzeti> ozetler, IlSiraAlani alan, bool azalan)
    {
        var l = ozetler.ToList();
        if (alan == IlSiraAlani.Ad)
            return azalan ? [.. l.OrderByDescending(x => x.Ilce.Ad, Siralama.Turkce)] : [.. l.OrderBy(x => x.Ilce.Ad, Siralama.Turkce)];
        decimal? Anahtar(IlceOzeti x) => alan switch
        {
            IlSiraAlani.DspOrani => x.Oran,
            IlSiraAlani.Puan => x.Puan,
            IlSiraAlani.Korunma => x.Korunma,
            _ => x.Kayip,
        };
        var dolu = l.Where(x => Anahtar(x) is not null);
        var sirali = azalan ? dolu.OrderByDescending(Anahtar) : dolu.OrderBy(Anahtar);
        return [.. sirali.ThenBy(x => x.Ilce.Ad, Siralama.Turkce), .. l.Where(x => Anahtar(x) is null).OrderBy(x => x.Ilce.Ad, Siralama.Turkce)];
    }
}
