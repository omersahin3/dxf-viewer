using System.Text;

namespace DxfViewer.Api.Dxf;

public static partial class DxfParser
{
    private static void SkipToSectionEnd(PairReader reader)
    {
        while (!reader.AtEnd && !reader.AtSectionEnd)
        {
            reader.Advance();
        }
    }

    private static void ReadHeader(PairReader reader, DxfDrawing drawing)
    {
        string? name = null;
        for (; !reader.AtEnd && !reader.AtSectionEnd; reader.Advance())
        {
            if (reader.Code == 9)
            {
                name = reader.Value;
                drawing.Header[name] = [];
            }
            else if (name is not null)
            {
                drawing.Header[name].Add((reader.Code, reader.Value));
            }
        }
    }

    private static void ReadLayers(PairReader reader, ParserState d)
    {
        var drawing = d.Drawing;
        var table = "";
        var fields = new List<(int Code, string Value)>();
        var complex = new Dictionary<string, List<LinetypeElement>>(StringComparer.OrdinalIgnoreCase);
        while (!reader.AtEnd && !reader.AtSectionEnd)
        {
            if (reader.Code != 0)
            {
                reader.Advance();
                continue;
            }
            var entry = reader.Value;
            reader.ReadFields(fields);
            if (entry == "TABLE")
            {
                table = StringValue(fields, 2) ?? "";
                continue;
            }
            if (table == "BLOCK_RECORD" && entry == "BLOCK_RECORD")
            {
                if (StringValue(fields, 5) is { } handle && StringValue(fields, 2) is { Length: > 0 } blockName)
                {
                    d.BlockNames[handle] = blockName;
                }

                continue;
            }
            if (table == "STYLE" && entry == "STYLE")
            {
                var style = new TextStyle(
                    DoubleValueOrNull(fields, 41) is > 0 and var width ? width : 1,
                    StyleFont(fields),
                    DoubleValue(fields, 40)
                );
                if (StringValue(fields, 2) is { Length: > 0 } styleName)
                {
                    d.Styles[styleName] = style;
                }

                if (StringValue(fields, 5) is { } handle)
                {
                    d.StylesByHandle[handle] = style;
                }

                continue;
            }
            if (table == "DIMSTYLE" && entry == "DIMSTYLE")
            {
                if (StringValue(fields, 2) is { Length: > 0 } dimName)
                {
                    d.DimStyles[dimName] = new DimStyle(
                        DoubleValueOrNull(fields, 41) ?? 2.5,
                        DoubleValue(fields, 40),
                        StringValue(fields, 341)
                    );
                }

                continue;
            }
            if (table == "LTYPE" && entry == "LTYPE")
            {
                // Desen öğeleri (49) sırayla: artı çizgi, eksi boşluk, 0 nokta. Karmaşık çizgi tiplerinin yazı ve
                // şekilleri (74) öğelerin ardına yerleşir; stilleri tablolar okununca çözülür (STYLE tablosu sonra gelir).
                // Boşluğu olmayan desen düz çizgidir; şekilli olanı (TRACKS: düz çizgi üzerinde traversler) dışında.
                var pattern = fields.Where(f => f.Code == 49).Select(f => ParseDouble(f.Value)).ToArray();
                var elements = LinetypeElements(fields);
                if (
                    d.LinetypeName(StringValue(fields, 2)) is { } linetypeName
                    && (pattern.Any(e => e < 0) || elements.Count > 0)
                    && pattern.Sum(Math.Abs) > 0
                )
                {
                    drawing.Linetypes[linetypeName] = pattern;
                    if (elements.Count > 0)
                    {
                        complex[linetypeName] = elements;
                    }
                }
                continue;
            }
            if (table != "LAYER" || entry != "LAYER")
            {
                continue;
            }

            var name = d.Layer(StringValue(fields, 2) ?? "");
            // Kapalı katmanın ACI rengi eksidir; gerçek rengi (420) varsa o kullanılır.
            var color = IntValueOrNull(fields, 62) ?? 7;
            var flags = IntValueOrNull(fields, 70) ?? 0;
            if (name.Length > 0 && StringValue(fields, 5) is { } layerHandle)
            {
                d.LayerHandles[layerHandle] = name;
            }

            if (name.Length > 0)
            {
                drawing.Layers.Add(
                    new DxfLayer
                    {
                        Name = name,
                        Color = TrueColorOrNull(fields) ?? Math.Abs(color),
                        IsOff = color < 0,
                        IsFrozen = (flags & 1) != 0,
                        Linetype = d.LinetypeName(StringValue(fields, 6)),
                        Lineweight = LineweightOrNull(IntValueOrNull(fields, 370)) is >= 0 and var w ? w : null,
                        Alpha = LayerTransparency(fields),
                    }
                );
            }
        }

        // Karmaşık çizgi tiplerinin stilleri: şekil dosyası (ltypeshp.shx) ya da yazının yazı tipi, yüksekliği.
        foreach (var (linetype, elements) in complex)
        {
            var shapes = new List<DxfLinetypeShape>();
            foreach (var e in elements)
            {
                var style = e.Style is null ? null : d.StylesByHandle.GetValueOrDefault(e.Style);
                var file = style?.Font?.Family;
                var shape = new DxfLinetypeShape(e.Element, e.X, e.Y, e.Rotation, (e.Flags & 1) != 0, e.Scale);
                if ((e.Flags & 2) != 0 && !string.IsNullOrEmpty(e.Text))
                {
                    shapes.Add(
                        shape with
                        {
                            Text = d.Decode(e.Text),
                            Font = d.FontName(file),
                            Height = e.Scale * (style is { Height: > 0 } ? style.Height : 1),
                            WidthFactor = style?.Width ?? 1,
                        }
                    );
                }
                else if ((e.Flags & 4) != 0 && e.Shape > 0 && IsShxFont(file))
                {
                    shapes.Add(shape with { Shape = e.Shape, File = d.FontName(file) });
                }
            }
            if (shapes.Count > 0)
            {
                drawing.LinetypeShapes[linetype] = [.. shapes];
            }
        }
    }

    /// <summary>Karmaşık çizgi tipi öğesi, stili çözülmeden önce (74 bayrakları: 1 mutlak açı, 2 yazı, 4 şekil).</summary>
    private sealed record LinetypeElement(
        int Element,
        int Flags,
        int Shape,
        string? Style,
        double Scale,
        double Rotation,
        double X,
        double Y,
        string? Text
    );

    /// <summary>
    /// Çizgi tipinin şekil ve yazı öğeleri: her 49 yeni bir desen öğesi başlatır; ardından gelen 74 (bayraklar), 75
    /// (şekil numarası), 340 (stil), 46 (ölçek), 50 (açı, derece), 44/45 (kaydırma) ve 9 (yazı) o öğenindir.
    /// </summary>
    private static List<LinetypeElement> LinetypeElements(List<(int Code, string Value)> fields)
    {
        var elements = new List<LinetypeElement>();
        var element = -1;
        LinetypeElement? e = null;
        void Flush()
        {
            if (e is { Flags: var f } && (f & 6) != 0)
            {
                elements.Add(e);
            }

            e = null;
        }
        foreach (var (code, value) in fields)
        {
            if (code == 49)
            {
                Flush();
                element++;
                e = new LinetypeElement(element, 0, 0, null, 1, 0, 0, 0, null);
                continue;
            }
            if (e is null)
            {
                continue;
            }

            e = code switch
            {
                74 => e with { Flags = ParseInt(value) },
                75 => e with { Shape = ParseInt(value) },
                340 => e with { Style = value },
                46 => e with { Scale = ParseDouble(value) is var s && s != 0 ? s : 1 },
                50 => e with { Rotation = ParseDouble(value) },
                44 => e with { X = ParseDouble(value) },
                45 => e with { Y = ParseDouble(value) },
                9 => e with { Text = value },
                _ => e,
            };
        }
        Flush();
        return elements;
    }

    private static void ReadBlocks(PairReader reader, ParserState d)
    {
        var header = new List<(int Code, string Value)>();
        while (!reader.AtEnd && !reader.AtSectionEnd)
        {
            if (reader.Code != 0 || reader.Value != "BLOCK")
            {
                reader.Advance();
                continue;
            }
            reader.ReadFields(header);
            var block = new Block { BasePoint = new Point(DoubleValue(header, 10), DoubleValue(header, 20)) };
            var name = StringValue(header, 2) ?? "";
            // Kağıt alanı blokları (etkin olmayan düzenler) blok olarak değil, düzen içeriği olarak tutulur.
            var paper = IsPaperSpace(name) ? d.PaperSpaceOf(name) : null;
            while (!reader.AtEnd && !reader.AtSectionEnd && !(reader.Code == 0 && reader.Value == "ENDBLK"))
            {
                if (reader.Code != 0)
                {
                    reader.Advance();
                    continue;
                }
                var type = d.TypeName(reader.Value);
                var item = WithStyle(ReadItem(reader, d), d);
                if (item == Ignored)
                {
                    continue;
                }

                if (paper is not null)
                {
                    AddRecord(d, type, item, paper.Content, paper.Items);
                    continue;
                }
                if (item is null)
                {
                    block.Unsupported++;
                    continue;
                }
                // ReadItem'den sonra d.Fields hâlâ bu kaydın alanlarını tutar.
                var key = SortIdentity(type, d.Fields);
                if (item is Compound g)
                {
                    foreach (var part in g.Items)
                    {
                        block.Add(part, key);
                    }
                }
                else
                {
                    block.Add(item, key);
                }
            }
            if (!reader.AtEnd && reader.Code == 0 && reader.Value == "ENDBLK")
            {
                reader.ReadFields(d.Fields);
            }

            // Dış referans (xref, bayrak 4) bloklarının içeriği bu dosyada değildir.
            if (name.Length > 0 && StringValue(header, 330) is { } owner)
            {
                d.BlockNames.TryAdd(owner, name);
            }

            if (name.Length > 0 && paper is null && ((IntValueOrNull(header, 70) ?? 0) & 4) == 0)
            {
                d.Blocks[name] = block;
            }
        }
    }

    /// <summary>
    /// Model alanı kayıtları ve etkin düzenin kağıt alanı kayıtları (67 bayrağı; öznitelikler sahibi blok referansının
    /// alanında). Her kayıt kendi alanının nesne listesine yazılır; varlıklarına Build'de açılır.
    /// </summary>
    private static void ReadEntities(PairReader reader, ParserState d)
    {
        var insertInPaper = false;
        while (!reader.AtEnd && !reader.AtSectionEnd)
        {
            if (reader.Code != 0)
            {
                reader.Advance();
                continue;
            }
            var type = d.TypeName(reader.Value);
            var item = WithStyle(ReadItem(reader, d), d);
            if (item == Ignored)
            {
                continue;
            }
            // ReadItem'den sonra d.Fields hâlâ bu kaydın alanlarını tutar.
            var inPaper = type == "ATTRIB" ? insertInPaper : StringValue(d.Fields, 67) == "1";
            if (type == "INSERT")
            {
                insertInPaper = inPaper;
            }

            if (!inPaper)
            {
                AddRecord(d, type, item, d.Drawing, d.Model);
            }
            else
            {
                var space = d.PaperSpaceOf(ActivePaperSpace);
                AddRecord(d, type, item, space.Content, space.Items);
            }
        }
    }

    /// <summary>
    /// Okunan kaydı alanının (model ya da kağıt) kayıt listesine ve nesne listesine ekler; d.Fields kaydın alanlarıdır.
    /// Desteklenmeyen kayıt yalnızca nesne olarak (varlıksız) sayılır. Varlık aralığı açılınca (Build) yazılır.
    /// </summary>
    private static void AddRecord(
        ParserState d,
        string type,
        object? item,
        DxfDrawing target,
        List<(object Item, ulong Key, int ObjectIndex)> records
    )
    {
        var hash = ContentHash(d.Fields, drawn: item is DxfEntity or BlockReference or Compound or ModelerRef);
        if (item is null)
        {
            target.UnsupportedEntityCount++;
        }
        else
        {
            records.Add((item, SortIdentity(type, d.Fields), target.Objects.Count));
        }
        // Blok adı dosyadaki ham hâliyle (Latin-1) tutulur; gösterilecek ad kod sayfasıyla ya da UTF-8 olarak çözülür.
        var blockName =
            item is BlockReference { IsDimension: false, Name: { Length: > 0 } name } && !name.StartsWith('*')
                ? d.Decode(name)
                : null;
        target.Objects.Add(new DxfObject(HandleValue(StringValue(d.Fields, 5)), type, 0, 0, hash, blockName));
    }

    /// <summary>
    /// OBJECTS bölümünden çizim sırası tabloları (SORTENTSTABLE) ve düzenler (LAYOUT). Sıra tablosu bir bloğun, model
    /// ya da kağıt alanının (BLOCK_RECORD tanıtıcısı, AcDbSortentsTable'dan sonraki 330) varlık (331) → sıralama
    /// tanıtıcısı (5) çiftleridir. Diğer nesneler okunmadan geçilir.
    /// </summary>
    private static void ReadObjects(PairReader reader, ParserState d)
    {
        var fields = new List<(int Code, string Value)>();
        while (!reader.AtEnd && !reader.AtSectionEnd)
        {
            if (reader.Code != 0 || reader.Value is not ("SORTENTSTABLE" or "LAYOUT"))
            {
                reader.Advance();
                continue;
            }
            var objectType = reader.Value;
            reader.ReadFields(fields);
            if (objectType == "LAYOUT")
            {
                if (ReadLayout(fields, d) is { } layout)
                {
                    d.Layouts.Add(layout);
                }

                continue;
            }
            string? record = null;
            ulong? entity = null;
            var inTable = false;
            var table = new Dictionary<ulong, ulong>();
            foreach (var (code, value) in fields)
            {
                if (code == 100)
                {
                    inTable = value == "AcDbSortentsTable";
                }
                else if (!inTable)
                {
                    continue;
                }
                else if (code == 330)
                {
                    record ??= value;
                }
                else if (code == 331)
                {
                    entity = HandleValue(value);
                }
                else if (code == 5 && entity is { } e)
                {
                    table[e] = HandleValue(value);
                    entity = null;
                }
            }
            if (record is not null && table.Count > 0)
            {
                d.SortTables[record] = table;
            }
        }
    }

    /// <summary>
    /// LAYOUT nesnesi. Yazdırma ayarları bölümünde (AcDbPlotSettings) kenar boşlukları (40–43, mm), kâğıt boyutu (44/45,
    /// mm), çizim başlangıcının kaydırması (46/47, mm), özel ölçek (142 kâğıt / 143 çizim birimi), kağıt birimi (72: 0 inç)
    /// ve döndürme (73: 1 = 90°, 2 = 180°, 3 = 270°); düzen bölümünde (AcDbLayout) ad (1), sekme sırası (71), sınırlar
    /// (10/20, 11/21) ve kağıt alanı bloğunun BLOCK_RECORD tanıtıcısı (330). Kâğıt, düzenin başlangıcı yazdırılabilir
    /// alanın sol alt köşesinde (artı kaydırma) olacak biçimde yerleşir; kâğıt boyutu yoksa sınırlar kullanılır.
    /// </summary>
    private static LayoutInfo? ReadLayout(List<(int Code, string Value)> fields, ParserState d)
    {
        string? name = null,
            record = null;
        var plot = new double[8];
        int tabOrder = 0,
            units = 1,
            rotation = 0;
        double numerator = 1,
            denominator = 1;
        double[] limits = [0, 0, 0, 0];
        var section = "";
        foreach (var (code, value) in fields)
        {
            if (code == 100)
            {
                section = value;
                continue;
            }
            if (section == "AcDbPlotSettings")
            {
                switch (code)
                {
                    case >= 40 and <= 47:
                        plot[code - 40] = ParseDouble(value);
                        break;
                    case 72:
                        units = ParseInt(value);
                        break;
                    case 73:
                        rotation = ParseInt(value);
                        break;
                    case 142:
                        numerator = ParseDouble(value);
                        break;
                    case 143:
                        denominator = ParseDouble(value);
                        break;
                }
            }
            else if (section == "AcDbLayout")
            {
                switch (code)
                {
                    case 1:
                        name = d.Decode(value);
                        break;
                    case 71:
                        tabOrder = ParseInt(value);
                        break;
                    case 10:
                        limits[0] = ParseDouble(value);
                        break;
                    case 20:
                        limits[1] = ParseDouble(value);
                        break;
                    case 11:
                        limits[2] = ParseDouble(value);
                        break;
                    case 21:
                        limits[3] = ParseDouble(value);
                        break;
                    case 330:
                        record ??= value;
                        break;
                }
            }
        }
        if (name is null || record is null)
        {
            return null;
        }

        // Kâğıt döndürülünce genişlik ve yükseklik yer değiştirir; düzenin sol ve alt kenarına kâğıdın başka kenarları gelir.
        var (width, height) = rotation is 1 or 3 ? (plot[5], plot[4]) : (plot[4], plot[5]);
        var (left, bottom) = rotation switch
        {
            1 => (plot[1], plot[2]),
            2 => (plot[2], plot[3]),
            3 => (plot[3], plot[0]),
            _ => (plot[0], plot[1]),
        };
        var k = (units == 0 ? 1 / 25.4 : 1) * (numerator > 0 && denominator > 0 ? denominator / numerator : 1);
        (Point, Point)? paper = null;
        if (width > 0 && height > 0)
        {
            var min = new Point(-(left + plot[6]) * k, -(bottom + plot[7]) * k);
            paper = (min, new Point(min.X + width * k, min.Y + height * k));
        }
        else if (limits[2] > limits[0] && limits[3] > limits[1])
        {
            paper = (new Point(limits[0], limits[1]), new Point(limits[2], limits[3]));
        }

        return new LayoutInfo(name, tabOrder, record, paper, units == 0);
    }

    /// <summary>
    /// ACDSDATA bölümünden katı modelleyici verisi: her ASM_Data kaydı bir nesnenin (320 tanıtıcısı) ikili ACIS verisidir
    /// (94 bayt sayısı, 310 onaltılık parçalar). Veri okunurken kenarlarına çevrilir; diğer kayıtlar (önizleme
    /// resimleri vb.) geçilir.
    /// </summary>
    private static void ReadModelerData(PairReader reader, ParserState d)
    {
        var fields = new List<(int Code, string Value)>();
        var hex = new StringBuilder();
        while (!reader.AtEnd && !reader.AtSectionEnd)
        {
            if (reader.Code != 0 || reader.Value != "ACDSRECORD")
            {
                reader.Advance();
                continue;
            }
            reader.ReadFields(fields);
            if (!fields.Contains((2, "ASM_Data")) || StringValue(fields, 320) is not { } owner)
            {
                continue;
            }

            hex.Clear();
            foreach (var (code, value) in fields)
            {
                if (code == 310)
                {
                    hex.Append(value);
                }
            }

            byte[] data;
            try
            {
                data = Convert.FromHexString(hex.ToString());
            }
            catch (FormatException)
            {
                continue;
            }
            if (IntValueOrNull(fields, 94) is > 0 and var size && size < data.Length)
            {
                data = data[..size];
            }

            if (DxfAcis.Edges(data) is { } edges)
            {
                d.ModelerEdges[HandleValue(owner)] = edges;
            }
        }
    }

    /// <summary>
    /// Kaydın içerik özeti. Görünüşü değiştirmeyen ve her kaydetmede değişebilen alanlar katılmaz: tanıtıcı (5),
    /// sınıf işaretleri (100), uygulama grupları (102), başka nesnelere işaretçiler (320–369, 390–399, 480–481),
    /// genişletilmiş veri (1000+) ve AutoCAD'in her kayıtta yeniden numaralandırdığı anonim blok adları (*D…, *T…, *U…).
    /// Çizilen kayıtlarda (<paramref name="drawn"/>) nokta koordinatları (10–39, 110–139), uzama yönü (210–239) ve
    /// vekil grafik (160, 310–319: kaydın AutoCAD'siz programlar için hazır çizimi) de katılmaz:
    /// karşılaştırma geometriyi açılmış varlıklardan toleranslı olarak inceler. Blok içeriğindeki değişiklikler de böyle yakalanır.
    /// </summary>
    private static ulong ContentHash(List<(int Code, string Value)> fields, bool drawn)
    {
        var h = DxfHash.Seed;
        foreach (var (code, value) in fields)
        {
            if (code is 5 or 100 or 102 or (>= 320 and <= 369) or (>= 390 and <= 399) or 480 or 481 or >= 1000)
            {
                continue;
            }

            if (
                drawn
                && code is (>= 10 and <= 39) or (>= 110 and <= 139) or (>= 210 and <= 239) or 160 or (>= 310 and <= 319)
            )
            {
                continue;
            }

            if (code == 2 && value.StartsWith('*'))
            {
                continue;
            }

            h = DxfHash.Add(h, (ulong)code);
            h = code is (>= 10 and <= 59) or (>= 110 and <= 149) or (>= 210 and <= 239) or (>= 460 and <= 469)
                ? DxfHash.Add(h, ParseDouble(value))
                : DxfHash.Add(h, value);
        }
        return h;
    }
}
