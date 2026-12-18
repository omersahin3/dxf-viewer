using System.Globalization;

namespace DxfViewer.Api.Dxf;

/// <summary>
/// Renk değerleri (<see cref="DxfLayer.Color"/>, <see cref="DxfEntity.Color"/>, <see cref="DxfTextSpan.Color"/>):
/// 1–255 ACI dizini, 0 bloğa göre, 256 katmana göre; <see cref="TrueColor"/> bayrağını taşıyanlar gerçek renktir
/// (alt 24 bit 0xRRGGBB, DXF 420). Gerçek renk de aynı alanda tutulduğu için bloklarda "bloğa göre" ve "katmana göre"
/// renk kalıtımı ACI'deki gibi işler.
/// </summary>
public static class DxfColor
{
    public const int TrueColor = 0x1000000;

    /// <summary>
    /// Sabit renk bayrağı (gerçek renkle birlikte): görüntüleyici bu rengi zemine göre ters çevirmez. OLE nesnelerinin
    /// önizleme resminde kullanılır: AutoCAD resmi beyaz zeminiyle, koyu temada da olduğu gibi gösterir.
    /// </summary>
    public const int Fixed = 0x2000000;

    /// <summary>0xRRGGBB gerçek rengin renk değeri.</summary>
    public static int FromRgb(int rgb) => TrueColor | (rgb & 0xFFFFFF);

    /// <summary>0xRRGGBB rengin sabit (zemine göre değişmeyen) renk değeri.</summary>
    public static int FixedRgb(int rgb) => TrueColor | Fixed | (rgb & 0xFFFFFF);

    public static bool IsTrueColor(int? color) => color >= TrueColor;
}

public sealed class DxfLayer
{
    public string Name { get; init; } = "";

    /// <summary>ACI dizini ya da gerçek renk (<see cref="DxfColor"/>).</summary>
    public int Color { get; init; } = 7;
    public bool IsOff { get; init; }
    public bool IsFrozen { get; init; }

    /// <summary>Katmanın çizgi tipi adı ("HIDDEN", "Continuous"…); boşsa düz.</summary>
    public string? Linetype { get; init; }

    /// <summary>Katmanın çizgi kalınlığı, mm'nin yüzde biri (0, 5, 9 … 211); boşsa varsayılan (<see cref="DxfDrawing.LineweightDefault"/>).</summary>
    public int? Lineweight { get; init; }

    /// <summary>
    /// Katmanın opaklığı, 0 (tam saydam) – 255 (opak): AutoCAD'deki %t saydamlık (1 - t/100) × 255'tir. Boşsa opak.
    /// </summary>
    public int? Alpha { get; init; }
}

/// <summary>
/// Model alanındaki bir nesne (çizgi, blok referansı, ölçü, yazı…): AutoCAD tanıtıcısı (handle, kod 5; dosyada yoksa
/// 0), DXF türü, <see cref="DxfDrawing.Entities"/> içinde ürettiği varlıkların aralığı ve kaydın içerik özeti.
/// Sürüm karşılaştırmasında nesneler tanıtıcıyla eşleştirilir. Desteklenmeyen türler varlık üretmez (Count = 0),
/// ama içerik özeti sayesinde değişiklikleri yine sayılır. <paramref name="BlockName"/> blok referansının (INSERT)
/// bloğudur; ölçülerin adsız blokları (*D…) tutulmaz.
/// </summary>
public readonly record struct DxfObject(
    ulong Handle,
    string Type,
    int Start,
    int Count,
    ulong ContentHash,
    string? BlockName = null
);

/// <summary>Süreçten bağımsız 64 bit özet (disk önbelleğine yazıldığı için <see cref="HashCode"/> kullanılmaz).</summary>
public static class DxfHash
{
    public const ulong Seed = 14695981039346656037;

    public static ulong Add(ulong h, ulong value)
    {
        h ^= value;
        h *= 0x9E3779B97F4A7C15;
        return h ^ (h >> 29);
    }

    /// <summary>Sayılar 6 ondalığa yuvarlanır: yeniden kaydetmede oluşan son hane farkları değişiklik sayılmaz.</summary>
    public static ulong Add(ulong h, double value)
    {
        var rounded = Math.Round(value, 6);
        return Add(h, (ulong)BitConverter.DoubleToInt64Bits(rounded == 0 ? 0 : rounded));
    }

    public static ulong Add(ulong h, string? value)
    {
        if (value is null)
        {
            return Add(h, ulong.MaxValue);
        }

        foreach (var c in value)
        {
            h = (h ^ c) * 0x100000001B3;
        }

        return Add(h, (ulong)value.Length);
    }
}

public sealed class DxfDrawing
{
    public string? Version { get; set; }
    public Dictionary<string, List<(int Code, string Value)>> Header { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<DxfLayer> Layers { get; } = [];
    public List<DxfEntity> Entities { get; } = [];

    /// <summary>Model alanındaki nesneler, dosyadaki sırayla (sürüm karşılaştırması için).</summary>
    public List<DxfObject> Objects { get; } = [];

    /// <summary>İçeriği olan kağıt alanı düzenleri, sekme sırasıyla. Kağıttaki nesneler <see cref="Entities"/>'te değildir.</summary>
    public List<DxfLayout> Layouts { get; } = [];
    public int UnsupportedEntityCount { get; set; }

    /// <summary>Açılan blok referansı (INSERT, DIMENSION, ACAD_TABLE) sayısı; iç içe olanlar ve dizi hücreleri dahil.</summary>
    public int BlockReferenceCount { get; set; }

    /// <summary>$INSUNITS: 0 birimsiz, 4 mm, 5 cm, 6 m.</summary>
    public int? Unit => HeaderInt("$INSUNITS");

    /// <summary>
    /// Kesikli çizgi tiplerinin desenleri (ada göre, büyük/küçük harf ayrımsız), çizim birimi: artı çizgi, eksi boşluk,
    /// 0 nokta (DXF 49 değerleri, sırasıyla). Düz çizgi tipleri (boşluğu ve şekli olmayan) burada yoktur.
    /// </summary>
    public Dictionary<string, double[]> Linetypes { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Karmaşık çizgi tiplerinin şekilleri ve yazıları (ada göre; desenleri <see cref="Linetypes"/>'tadır). Desenin
    /// boşluklarına yerleşirler.
    /// </summary>
    public Dictionary<string, DxfLinetypeShape[]> LinetypeShapes { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Çizimin genel çizgi tipi ölçeği ($LTSCALE); yoksa 1.</summary>
    public double LinetypeScale =>
        Header.TryGetValue("$LTSCALE", out var d)
        && d.Count > 0
        && double.TryParse(d[0].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
        && v > 0
            ? v
            : 1;

    /// <summary>Varsayılan çizgi kalınlığı ($LWDEFAULT, mm'nin yüzde biri); yoksa 25 (0,25 mm).</summary>
    public int LineweightDefault => HeaderInt("$LWDEFAULT") is int w and >= 0 ? w : 25;

    /// <summary>Çizgi kalınlıkları ekranda gösterilir mi ($LWDISPLAY); yoksa hayır (AutoCAD'in varsayılanı).</summary>
    public bool LineweightDisplay => HeaderInt("$LWDISPLAY") == 1;

    public int? HeaderInt(string name) =>
        Header.TryGetValue(name, out var d)
        && d.Count > 0
        && int.TryParse(d[0].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
            ? v
            : null;

    /// <summary>Tüm varlıklardan hesaplanan sınırlar; çember ve yaylarda yalnızca çizilen kısım.</summary>
    public (Point Min, Point Max)? Bounds()
    {
        double minX = double.MaxValue,
            minY = double.MaxValue,
            maxX = double.MinValue,
            maxY = double.MinValue;
        var found = false;
        void Include(Point n)
        {
            minX = Math.Min(minX, n.X);
            minY = Math.Min(minY, n.Y);
            maxX = Math.Max(maxX, n.X);
            maxY = Math.Max(maxY, n.Y);
        }
        foreach (var v in Entities)
        {
            if (v.Points.Count == 0)
            {
                continue;
            }

            found = true;
            if (v.Radius is { } r)
            {
                var (min, max) = DxfGeometry.CircularExtent(v.Points[0], r, v.StartAngle, v.EndAngle);
                Include(min);
                Include(max);
            }
            else
            {
                foreach (var n in v.Points)
                {
                    Include(n);
                }
            }
        }
        return found ? (new Point(minX, minY), new Point(maxX, maxY)) : null;
    }

    /// <summary>Tanımlı katmanlar ile varlıklarda (düzenlerin kağıttaki varlıkları dahil) kullanılan katmanların birleşimi.</summary>
    public IReadOnlySet<string> AllLayerNames()
    {
        var names = new HashSet<string>(Layers.Select(k => k.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var v in Entities)
        {
            names.Add(v.Layer);
        }

        foreach (var layout in Layouts)
        {
            foreach (var v in layout.Content.Entities)
            {
                names.Add(v.Layer);
            }
        }

        return names;
    }
}

/// <summary>DXF okunamadığında; ileti, okunduğu isteğin dilinde döner (arka planda oluşan hata da).</summary>
public sealed class DxfException(string tr, string en) : Exception
{
    public override string Message => UiText.Of(tr, en);
}
