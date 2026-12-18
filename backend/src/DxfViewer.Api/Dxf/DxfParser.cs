using System.Globalization;
using System.Text;

namespace DxfViewer.Api.Dxf;

/// <summary>
/// ASCII DXF ayrıştırıcısı. HEADER değişkenleri, LAYER ve BLOCK_RECORD tabloları, BLOCKS ve ENTITIES bölümlerini okur:
/// LINE, LWPOLYLINE/POLYLINE (bulge yaylarıyla), CIRCLE, ARC, ELLIPSE, SPLINE, TEXT, MTEXT, ATTRIB, POINT, SOLID, HATCH,
/// WIPEOUT (örtü çokgeni) ve MULTILEADER (yazı, öncü çizgileri ve ok başlarına açılır).
/// Blok referansları (INSERT, DIMENSION, ACAD_TABLE) iç içe bloklar dahil dünya koordinatlarına açılır; 0 katmanındaki ve
/// BYBLOCK renkli varlıklar referansın katmanını ve rengini alır. Varlıklar AutoCAD'in çizim sırasıyla dizilir
/// (OBJECTS bölümündeki SORTENTSTABLE): örtüler yalnızca kendilerinden önce çizilenleri gizler. Kağıt alanı
/// (etkin düzeninki ENTITIES'te 67 bayrağıyla, ötekiler *Paper_Space… bloklarında) model alanından ayrılır ve
/// OBJECTS'teki LAYOUT nesneleriyle düzenlere (<see cref="DxfLayout"/>) bağlanır. Dosya akış olarak okunur.
/// </summary>
public static partial class DxfParser
{
    /// <summary>Blok açılımı dahil en fazla varlık; iç içe dizi bloklarıyla belleğin tükenmesini önler.</summary>
    public const int MaxEntities = 12_000_000;

    public static bool IsDxfFile(string fileName) => fileName.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Yükleme anındaki hızlı yapı denetimi: yalnızca dosyanın başı ve sonu okunur (tam ayrıştırma arka planda
    /// yapılır). İkili DXF'i, DXF olmayan içeriği ve yarıda kesilmiş dosyayı (son kayıt "0 / EOF" değil) yakalar.
    /// Sorun yoksa null, varsa kullanıcıya gösterilecek reddetme nedeni döner.
    /// </summary>
    public static string? CheckStructure(Stream stream)
    {
        var notDxf = UiText.Of(
            "Dosya geçerli bir DXF değil: DXF dosyası bir SECTION kaydıyla başlamalıdır.",
            "The file is not a valid DXF: a DXF file must start with a SECTION record."
        );
        var head = new byte[4096];
        var loaded = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        if (loaded >= 18 && Encoding.ASCII.GetString(head, 0, 18) == "AutoCAD Binary DXF")
        {
            return UiText.Of(
                "İkili (binary) DXF desteklenmiyor; dosyayı CAD programında ASCII DXF olarak kaydedin.",
                "Binary DXF is not supported; save the file as ASCII DXF in your CAD program."
            );
        }

        var bom = loaded >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF;
        var lines = Encoding.Latin1.GetString(head, bom ? 3 : 0, loaded - (bom ? 3 : 0)).Split('\n');
        // İlk kayıt (999 yorumlarından sonra) "0 / SECTION" olmalıdır; son satır yarım okunmuş olabileceği için atlanır.
        for (var i = 0; i + 2 < lines.Length; i += 2)
        {
            var code = lines[i].Trim();
            if (code == "999")
            {
                continue;
            }

            if (code != "0" || !lines[i + 1].Trim().Equals("SECTION", StringComparison.OrdinalIgnoreCase))
            {
                return notDxf;
            }

            break;
        }
        if (loaded == 0 || lines.All(string.IsNullOrWhiteSpace))
        {
            return UiText.Of("Boş dosya yüklenemez.", "An empty file cannot be uploaded.");
        }

        if (!stream.CanSeek)
        {
            return null;
        }

        var tailLength = (int)Math.Min(stream.Length, 1024);
        var tail = new byte[tailLength];
        stream.Seek(-tailLength, SeekOrigin.End);
        stream.ReadAtLeast(tail, tailLength, throwOnEndOfStream: false);
        // Sondaki boşluk, NUL ve eski DOS dosya sonu (Ctrl+Z) karakterleri yok sayılır.
        var last = Encoding.Latin1.GetString(tail).TrimEnd(' ', '\t', '\r', '\n', '\0', '\x1a').Split('\n');
        if (
            last.Length >= 2
            && last[^1].Trim().Equals("EOF", StringComparison.OrdinalIgnoreCase)
            && last[^2].Trim() == "0"
        )
        {
            return null;
        }

        return UiText.Of(
            "Dosya eksik ya da yarıda kesilmiş: DXF dosya sonu (EOF) bulunamadı. Dosya kopyalama veya aktarım sırasında "
                + "kesilmiş olabilir; çizimi CAD programında yeniden kaydedip tekrar yükleyin.",
            "The file is incomplete or truncated: the DXF end of file (EOF) was not found. It may have been cut off while "
                + "copying or transferring; save the drawing again in your CAD program and upload it again."
        );
    }

    /// <summary>DXF sürüm kodları ($ACADVER) ve karşılık gelen AutoCAD sürümleri.</summary>
    public static readonly IReadOnlyDictionary<string, string> KnownVersions = new Dictionary<string, string>(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["AC1009"] = "AutoCAD R12",
        ["AC1012"] = "AutoCAD R13",
        ["AC1014"] = "AutoCAD R14",
        ["AC1015"] = "AutoCAD 2000",
        ["AC1018"] = "AutoCAD 2004",
        ["AC1021"] = "AutoCAD 2007",
        ["AC1024"] = "AutoCAD 2010",
        ["AC1027"] = "AutoCAD 2013",
        ["AC1032"] = "AutoCAD 2018",
    };

    /// <summary>Sürüm kodunun okunur adı, ör. "AC1032 (AutoCAD 2018)".</summary>
    public static string VersionName(string code) =>
        KnownVersions.TryGetValue(code, out var name) ? $"{code} ({name})" : code;

    /// <summary>
    /// HEADER bölümündeki DXF sürümü ($ACADVER, ör. "AC1032"); yalnızca dosyanın başı okunur. Sürümü yazılmamış DXF
    /// (HEADER bölümü olmayan ya da $ACADVER içermeyen), CAD programlarının da varsaydığı gibi R12 ("AC1009") sayılır.
    /// Dosya okunamazsa null.
    /// </summary>
    public static string? ReadVersion(Stream stream)
    {
        try
        {
            using var reader = new PairReader(stream);
            while (reader.Advance())
            {
                if (reader.Code == 9 && reader.Value == "$ACADVER")
                {
                    return reader.Advance() && reader.Code == 1 && reader.Value.Length > 0
                        ? reader.Value.ToUpperInvariant()
                        : null;
                }
                // HEADER ilk bölümdür; bittiyse ya da başka bir bölüme gelindiyse sürüm yazılmamıştır.
                if (
                    reader.AtSectionEnd
                    || reader.Code == 2 && reader.Value is "CLASSES" or "TABLES" or "BLOCKS" or "ENTITIES" or "OBJECTS"
                )
                {
                    return "AC1009";
                }
            }
        }
        catch (DxfException) { }
        return null;
    }

    private const int MaxBlockDepth = 32;

    public static DxfDrawing Parse(Stream stream)
    {
        using var reader = new PairReader(stream);
        if (!reader.Advance())
        {
            throw new DxfException("DXF dosyası boş.", "The DXF file is empty.");
        }

        var d = new ParserState();
        while (!reader.AtEnd)
        {
            if (reader.Code == 0 && reader.Value == "EOF")
            {
                break;
            }

            if (reader.Code != 0 || reader.Value != "SECTION")
            {
                reader.Advance();
                continue;
            }
            if (!reader.Advance() || reader.Code != 2)
            {
                continue;
            }

            var section = reader.Value.ToUpperInvariant();
            reader.Advance();
            switch (section)
            {
                case "HEADER":
                    ReadHeader(reader, d.Drawing);
                    d.DetermineEncoding();
                    break;
                case "TABLES":
                    ReadLayers(reader, d);
                    break;
                case "BLOCKS":
                    ReadBlocks(reader, d);
                    break;
                case "ENTITIES":
                    ReadEntities(reader, d);
                    break;
                case "OBJECTS":
                    ReadObjects(reader, d);
                    break;
                case "ACDSDATA":
                    ReadModelerData(reader, d);
                    break;
                default:
                    SkipToSectionEnd(reader);
                    break;
            }
            if (reader.AtEnd)
            {
                throw new DxfException(
                    $"{section} bölümü kapatılmamış (ENDSEC yok).",
                    $"The {section} section is not closed (no ENDSEC)."
                );
            }

            reader.Advance();
        }

        d.Build();
        var drawing = d.Drawing;
        if (drawing.Header.TryGetValue("$ACADVER", out var version) && version.Count > 0)
        {
            drawing.Version = version[0].Value;
        }

        return drawing;
    }

    /// <summary>
    /// AutoCAD varlıkları sıralama tanıtıcısına göre çizer ("öne getir/arkaya gönder" bu tanıtıcıları değiştirir);
    /// tabloda olmayan varlığın sıralama tanıtıcısı kendi tanıtıcısıdır, eşitler dosyadaki sırasını korur.
    /// Tablo yoksa dosyadaki sıra çizim sırasıdır. Dönen: <paramref name="keys"/> sıra numaraları, çizim sırasıyla.
    /// </summary>
    private static int[] DrawOrder(IReadOnlyList<ulong> keys, Dictionary<ulong, ulong>? table)
    {
        var order = Enumerable.Range(0, keys.Count).ToArray();
        if (table is null || table.Count == 0)
        {
            return order;
        }

        var sortKeys = keys.Select(k => table.GetValueOrDefault(k, k)).ToArray();
        // Array.Sort kararlı değildir: eşitlikte sıra numarası karşılaştırılır.
        Array.Sort(order, (a, b) => sortKeys[a] != sortKeys[b] ? sortKeys[a].CompareTo(sortKeys[b]) : a.CompareTo(b));
        return order;
    }

    /// <summary>
    /// Kaydın çizim sırasındaki kimliği: tanıtıcısı (5). Öznitelik (ATTRIB) sahibi blok referansıyla (330) aynı
    /// kimliği alır; böylece referans öne/arkaya alındığında öznitelikleri de onunla gider.
    /// </summary>
    private static ulong SortIdentity(string type, List<(int Code, string Value)> fields) =>
        HandleValue(StringValue(fields, type == "ATTRIB" ? 330 : 5));

    private static ulong HandleValue(string? s) =>
        ulong.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var h) ? h : 0;
}
