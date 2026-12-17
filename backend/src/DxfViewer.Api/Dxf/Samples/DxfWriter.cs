using System.Globalization;
using System.Text;

namespace DxfViewer.Api.Dxf;

/// <summary>
/// Varlığın ortak görünüş özellikleri. Verilmeyen özellik "katmana göre"dir (DXF'te yazılmaz).
/// </summary>
/// <param name="Color">ACI renk dizini (62): 1 kırmızı … 7 beyaz/siyah, 0 bloğa göre, 256 katmana göre.</param>
/// <param name="Rgb">Gerçek renk 0xRRGGBB (420); ACI'nin yerine geçer.</param>
/// <param name="Linetype">Çizgi tipi adı (6), ör. "DASHED", "BYBLOCK".</param>
/// <param name="LinetypeScale">Nesnenin çizgi tipi ölçeği (48).</param>
/// <param name="Lineweight">Çizgi kalınlığı, mm'nin yüzde biri (370; 50 = 0,50 mm); -2 bloğa göre, -3 varsayılan.</param>
/// <param name="Transparency">Saydamlık yüzdesi (440): 0 opak … 90; -1 bloğa göre.</param>
public sealed record Pen(
    string Layer = "0",
    int? Color = null,
    int? Rgb = null,
    string? Linetype = null,
    double? LinetypeScale = null,
    int? Lineweight = null,
    int? Transparency = null
)
{
    public static implicit operator Pen(string layer) => new(layer);
}

/// <summary>
/// Çizgi tipi deseninin bir öğesi (49): artı çizgi, eksi boşluk, 0 nokta. Karmaşık çizgi tiplerinde öğenin sonuna bir
/// şekil (<paramref name="Shape"/>, şekil dosyasındaki numarası) ya da yazı (<paramref name="Text"/>) yerleşir;
/// <paramref name="Style"/> şekil dosyasının ya da yazı tipinin STYLE tanıtıcısıdır.
/// </summary>
public sealed record LinetypeElement(
    double Length,
    int Shape = 0,
    string? Text = null,
    string? Style = null,
    double Scale = 1,
    double Rotation = 0,
    double X = 0,
    double Y = 0
)
{
    public static implicit operator LinetypeElement(double length) => new(length);
}

/// <summary>
/// Örnek çizimler için ASCII DXF yazıcısı (varsayılan AutoCAD 2010, AC1024). Dosyanın bölümlerini AutoCAD'in sırasıyla
/// yazar: HEADER, TABLES (LTYPE, LAYER, STYLE, DIMSTYLE, BLOCK_RECORD), BLOCKS, ENTITIES, OBJECTS. Her kayda bir
/// tanıtıcı (handle, 5) verilir; sürüm karşılaştırması nesneleri bu tanıtıcılarla eşleştirir.
/// <para>
/// Yazıcı DXF görüntüleyicisinin okuduğu alanları yazar; sözlükler (DICTIONARY), sınıflar (CLASSES) ve sahiplik
/// zinciri gibi AutoCAD'in kendi açışında beklediği kayıtlar yazılmaz. Gerçek projelerde CAD programının ya da ezdxf
/// gibi bir kütüphanenin çıktısı kullanılmalıdır.
/// </para>
/// </summary>
public sealed class DxfWriter
{
    /// <summary>Model ve (etkin düzenin) kağıt alanı bloklarının BLOCK_RECORD tanıtıcıları; AutoCAD'deki değerleriyle.</summary>
    public const string ModelSpaceRecord = "1F",
        PaperSpaceRecord = "1E";

    private readonly List<(string Name, string Pairs)> _header = [];
    private readonly StringBuilder _linetypes = new(),
        _layers = new(),
        _styles = new(),
        _dimStyles = new(),
        _objects = new();
    private readonly List<(string Handle, string Name)> _records =
    [
        (ModelSpaceRecord, "*Model_Space"),
        (PaperSpaceRecord, "*Paper_Space"),
    ];
    private readonly List<(
        string Name,
        string Record,
        string Begin,
        string End,
        double X,
        double Y,
        EntityList Content
    )> _blocks = [];
    private int _next = 0x100;

    public DxfWriter(string version = "AC1024", int units = 6)
    {
        Variable("$ACADVER", 1, version);
        Variable("$INSUNITS", 70, units);
        Model = new EntityList(this, ModelSpaceRecord, paper: false);
        Paper = new EntityList(this, PaperSpaceRecord, paper: true);
    }

    /// <summary>Model alanının varlıkları (ENTITIES bölümü).</summary>
    public EntityList Model { get; }

    /// <summary>Etkin düzenin kağıt alanı varlıkları (ENTITIES bölümünde, 67 bayrağıyla).</summary>
    public EntityList Paper { get; }

    public string NextHandle() => (_next++).ToString("X", CultureInfo.InvariantCulture);

    /// <summary>Bir tanıtıcıyı kullanmadan geçer: sonraki sürümde silinen nesnenin yeri (öteki nesnelerin tanıtıcıları kaymaz).</summary>
    public void SkipHandle() => _next++;

    public static string F(double value) => value.ToString("0.########", CultureInfo.InvariantCulture);

    /// <summary>HEADER değişkeni, ör. <c>Variable("$LTSCALE", 40, 2.0)</c>. Aynı ad yeniden verilirse değeri değişir.</summary>
    public DxfWriter Variable(string name, int code, object value)
    {
        var text = value is double d ? F(d) : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        _header.RemoveAll(h => h.Name == name);
        _header.Add((name, $"{code}\n{text}\n"));
        return this;
    }

    /// <summary>Katman. Dönen: LAYER tanıtıcısı (görünüm penceresinde dondurulan katmanlar tanıtıcıyla anılır).</summary>
    public string Layer(
        string name,
        int color = 7,
        string linetype = "Continuous",
        int? lineweight = null,
        int? rgb = null,
        int? transparency = null
    )
    {
        var handle = NextHandle();
        _layers.Append(
            CultureInfo.InvariantCulture,
            $"0\nLAYER\n5\n{handle}\n100\nAcDbSymbolTableRecord\n100\nAcDbLayerTableRecord\n2\n{name}\n70\n0\n62\n{color}\n"
        );
        if (rgb is { } c)
        {
            _layers.Append(CultureInfo.InvariantCulture, $"420\n{c}\n");
        }

        _layers.Append(CultureInfo.InvariantCulture, $"6\n{linetype}\n370\n{lineweight ?? -3}\n390\n0\n");
        if (transparency is { } t)
        {
            _layers.Append(CultureInfo.InvariantCulture, $"1001\nAcCmTransparency\n1071\n{Transparency(t)}\n");
        }

        return handle;
    }

    /// <summary>Çizgi tipi: desen öğeleri sırayla (artı çizgi, eksi boşluk, 0 nokta), karmaşık öğeler şekil ya da yazıyla.</summary>
    public void Linetype(string name, string description, params LinetypeElement[] elements)
    {
        var total = elements.Sum(e => Math.Abs(e.Length));
        _linetypes.Append(
            CultureInfo.InvariantCulture,
            $"0\nLTYPE\n5\n{NextHandle()}\n100\nAcDbSymbolTableRecord\n100\nAcDbLinetypeTableRecord\n2\n{name}\n70\n0\n"
                + $"3\n{description}\n72\n65\n73\n{elements.Length}\n40\n{F(total)}\n"
        );
        foreach (var e in elements)
        {
            var flags = (e.Text is not null ? 2 : 0) | (e.Shape > 0 ? 4 : 0);
            _linetypes.Append(CultureInfo.InvariantCulture, $"49\n{F(e.Length)}\n74\n{flags}\n");
            if (flags == 0)
            {
                continue;
            }

            _linetypes.Append(
                CultureInfo.InvariantCulture,
                $"75\n{e.Shape}\n340\n{e.Style}\n46\n{F(e.Scale)}\n50\n{F(e.Rotation)}\n44\n{F(e.X)}\n45\n{F(e.Y)}\n"
            );
            if (e.Text is not null)
            {
                _linetypes.Append(CultureInfo.InvariantCulture, $"9\n{e.Text}\n");
            }
        }
    }

    /// <summary>
    /// Yazı stili. TrueType stillerinde aile adı (<paramref name="family"/>) ve kalın/italik ACAD genişletilmiş verisine
    /// yazılır; SHX stillerinde yalnızca dosya (ör. "simplex.shx"). <paramref name="shapeFile"/> şekil dosyası stilidir
    /// (karmaşık çizgi tiplerinin ltypeshp.shx'i). Dönen: STYLE tanıtıcısı.
    /// </summary>
    public string Style(
        string name,
        string file,
        string? family = null,
        double width = 1,
        double height = 0,
        bool bold = false,
        bool italic = false,
        bool shapeFile = false
    )
    {
        var handle = NextHandle();
        _styles.Append(
            CultureInfo.InvariantCulture,
            $"0\nSTYLE\n5\n{handle}\n100\nAcDbSymbolTableRecord\n100\nAcDbTextStyleTableRecord\n2\n{name}\n70\n{(shapeFile ? 1 : 0)}\n"
                + $"40\n{F(height)}\n41\n{F(width)}\n50\n0\n71\n0\n42\n2.5\n3\n{file}\n4\n\n"
        );
        if (family is not null)
        {
            _styles.Append(
                CultureInfo.InvariantCulture,
                $"1001\nACAD\n1000\n{family}\n1071\n{0x22 | 162 << 8 | (bold ? 0x2000000 : 0) | (italic ? 0x1000000 : 0)}\n"
            );
        }

        return handle;
    }

    /// <summary>Ölçü stili: ok boyu (DIMASZ, 41) ve genel ölçek (DIMSCALE, 40); öncüler (LEADER) ok boyunu buradan alır.</summary>
    public void DimStyle(string name, double arrowSize, double scale = 1, double textHeight = 2.5) =>
        _dimStyles.Append(
            CultureInfo.InvariantCulture,
            $"0\nDIMSTYLE\n105\n{NextHandle()}\n100\nAcDbSymbolTableRecord\n100\nAcDbDimStyleTableRecord\n2\n{name}\n70\n0\n"
                + $"40\n{F(scale)}\n41\n{F(arrowSize)}\n140\n{F(textHeight)}\n"
        );

    /// <summary>Blok tanımı; içeriği dönen listeye çizilir. Taban noktası (10/20) ekleme noktasına gelir.</summary>
    public EntityList Block(string name, double baseX = 0, double baseY = 0)
    {
        var record = NextHandle();
        _records.Add((record, name));
        var content = new EntityList(this, record, paper: false);
        _blocks.Add((name, record, NextHandle(), NextHandle(), baseX, baseY, content));
        return content;
    }

    /// <summary>Kağıt alanı bloğu (ör. "*Paper_Space0"): etkin olmayan bir düzenin içeriği. Dönen: BLOCK_RECORD tanıtıcısı ve içerik.</summary>
    public (string Record, EntityList Content) PaperBlock(string name)
    {
        var content = Block(name);
        return (_blocks[^1].Record, content);
    }

    /// <summary>
    /// Çizim sırası tablosu (SORTENTSTABLE): <paramref name="owner"/> bloğundaki nesnelerin sıralama tanıtıcıları.
    /// Sıralama tanıtıcısı büyük olan sonra (üstte) çizilir; tabloda olmayan nesnenin sıralama tanıtıcısı kendisidir.
    /// </summary>
    public void SortEntities(string owner, params (string Entity, string SortHandle)[] pairs)
    {
        _objects.Append(
            CultureInfo.InvariantCulture,
            $"0\nSORTENTSTABLE\n5\n{NextHandle()}\n100\nAcDbSortentsTable\n330\n{owner}\n"
        );
        foreach (var (entity, sort) in pairs)
        {
            _objects.Append(CultureInfo.InvariantCulture, $"331\n{entity}\n5\n{sort}\n");
        }
    }

    /// <summary>
    /// Düzen (LAYOUT): adı, sekme sırası, kağıt alanı bloğunun BLOCK_RECORD tanıtıcısı, kâğıt boyutu (mm) ve kenar
    /// boşlukları. Model sekmesi de bir düzendir (sekme sırası 0, model alanı bloğu).
    /// </summary>
    public void Layout(
        string name,
        string record,
        int tabOrder,
        double width = 0,
        double height = 0,
        double margin = 0
    ) =>
        _objects.Append(
            $"0\nLAYOUT\n5\n{NextHandle()}\n100\nAcDbPlotSettings\n1\n\n2\nnone_device\n4\nISO_A3_(420.00_x_297.00_MM)\n6\n\n"
                + $"40\n{F(margin)}\n41\n{F(margin)}\n42\n{F(margin)}\n43\n{F(margin)}\n44\n{F(width)}\n45\n{F(height)}\n"
                + "46\n0\n47\n0\n48\n0\n49\n0\n140\n0\n141\n0\n142\n1\n143\n1\n70\n688\n72\n1\n73\n0\n74\n5\n7\n\n75\n16\n147\n1\n"
                + $"100\nAcDbLayout\n1\n{name}\n70\n1\n71\n{tabOrder}\n10\n0\n20\n0\n11\n{F(width)}\n21\n{F(height)}\n"
                + $"12\n0\n22\n0\n32\n0\n76\n0\n330\n{record}\n"
        );

    /// <summary>Saydamlık yüzdesinin DXF değeri: 0x2000000 | opaklık (0–255).</summary>
    public static int Transparency(int percent) =>
        percent < 0 ? 0x1000000 : 0x2000000 | (int)Math.Round(255 * (100 - Math.Clamp(percent, 0, 100)) / 100.0);

    /// <summary>Dosyanın baytları (UTF-8: AutoCAD 2007 ve sonrası metinleri UTF-8 yazar), satır sonları CR LF.</summary>
    public byte[] ToArray()
    {
        var sb = new StringBuilder();
        Variable("$HANDSEED", 5, _next.ToString("X", CultureInfo.InvariantCulture));
        sb.Append("0\nSECTION\n2\nHEADER\n");
        foreach (var (name, pairs) in _header)
        {
            sb.Append(CultureInfo.InvariantCulture, $"9\n{name}\n{pairs}");
        }

        sb.Append("0\nENDSEC\n");

        sb.Append("0\nSECTION\n2\nTABLES\n");
        Table(
            sb,
            "LTYPE",
            "0\nLTYPE\n5\n14\n100\nAcDbSymbolTableRecord\n100\nAcDbLinetypeTableRecord\n2\nContinuous\n70\n0\n3\nSolid line\n72\n65\n73\n0\n40\n0\n"
                + _linetypes
        );
        Table(
            sb,
            "LAYER",
            "0\nLAYER\n5\n10\n100\nAcDbSymbolTableRecord\n100\nAcDbLayerTableRecord\n2\n0\n70\n0\n62\n7\n6\nContinuous\n370\n-3\n390\n0\n"
                + _layers
        );
        Table(sb, "STYLE", _styles.ToString());
        Table(sb, "DIMSTYLE", _dimStyles.ToString());
        Table(
            sb,
            "BLOCK_RECORD",
            string.Concat(
                _records.Select(r =>
                    $"0\nBLOCK_RECORD\n5\n{r.Handle}\n100\nAcDbSymbolTableRecord\n100\nAcDbBlockTableRecord\n2\n{r.Name}\n"
                )
            )
        );
        sb.Append("0\nENDSEC\n");

        sb.Append("0\nSECTION\n2\nBLOCKS\n");
        Block(sb, "*Model_Space", ModelSpaceRecord, "1D", "1C", 0, 0, "");
        Block(sb, "*Paper_Space", PaperSpaceRecord, "1B", "1A", 0, 0, "");
        foreach (var b in _blocks)
        {
            Block(sb, b.Name, b.Record, b.Begin, b.End, b.X, b.Y, b.Content.ToString());
        }

        sb.Append("0\nENDSEC\n");

        sb.Append("0\nSECTION\n2\nENTITIES\n").Append(Model).Append(Paper).Append("0\nENDSEC\n");
        if (_objects.Length > 0)
        {
            sb.Append("0\nSECTION\n2\nOBJECTS\n").Append(_objects).Append("0\nENDSEC\n");
        }

        sb.Append("0\nEOF\n");
        return Encoding.UTF8.GetBytes(sb.Replace("\n", "\r\n").ToString());
    }

    private static void Table(StringBuilder sb, string name, string records) =>
        sb.Append(CultureInfo.InvariantCulture, $"0\nTABLE\n2\n{name}\n70\n0\n").Append(records).Append("0\nENDTAB\n");

    /// <summary>Blok tanımı; adsız bloklar (*D ölçü, *T tablo, *U) 1 bayrağıyla, kağıt alanı blokları 67 bayrağıyla.</summary>
    private static void Block(
        StringBuilder sb,
        string name,
        string record,
        string begin,
        string end,
        double x,
        double y,
        string content
    )
    {
        var paper = name.StartsWith("*Paper_Space", StringComparison.OrdinalIgnoreCase) ? "67\n1\n" : "";
        var flags =
            name.StartsWith('*')
            && !name.StartsWith("*Model_Space", StringComparison.OrdinalIgnoreCase)
            && paper.Length == 0
                ? 1
                : 0;
        sb.Append(
                CultureInfo.InvariantCulture,
                $"0\nBLOCK\n5\n{begin}\n330\n{record}\n100\nAcDbEntity\n{paper}8\n0\n100\nAcDbBlockBegin\n2\n{name}\n70\n{flags}\n"
                    + $"10\n{F(x)}\n20\n{F(y)}\n30\n0\n3\n{name}\n1\n\n"
            )
            .Append(content)
            .Append(
                CultureInfo.InvariantCulture,
                $"0\nENDBLK\n5\n{end}\n330\n{record}\n100\nAcDbEntity\n{paper}8\n0\n100\nAcDbBlockEnd\n"
            );
    }
}
