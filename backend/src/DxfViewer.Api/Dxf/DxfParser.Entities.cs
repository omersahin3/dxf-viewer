using System.Globalization;

namespace DxfViewer.Api.Dxf;

public static partial class DxfParser
{
    /// <summary>Çizgi olarak çizilen türler: çizgi tipi ve kalınlığı yalnızca bunlara uygulanır.</summary>
    private static bool Stroked(string type) =>
        type is "LINE" or "LWPOLYLINE" or "POLYLINE" or "CIRCLE" or "ARC" or "ELLIPSE" or "SPLINE" or "LEADER";

    /// <summary>1'den farklı, pozitif çizgi tipi ölçeği; değilse boş (1).</summary>
    private static double? LinetypeScaleOrNull(double value) => value > 0 && Math.Abs(value - 1) > 1e-9 ? value : null;

    /// <summary>"Bloğa göre" (ByBlock) çizgi kalınlığı.</summary>
    private const int ByBlockLineweight = -2;

    /// <summary>Varsayılan çizgi kalınlığı (<see cref="DxfDrawing.LineweightDefault"/>).</summary>
    private const int DefaultLineweight = -3;

    /// <summary>
    /// DXF 370 değeri: "katmana göre" (-1) ve geçersiz değerler null; -2 bloğa göre, -3 varsayılan, 0–211 mm'nin yüzde biri.
    /// </summary>
    private static int? LineweightOrNull(int? value) =>
        value is ByBlockLineweight or DefaultLineweight or (>= 0 and <= 211) ? value : null;

    /// <summary>"Bloğa göre" (ByBlock) opaklık.</summary>
    private const int ByBlockAlpha = -2;

    /// <summary>Saydam olmayan nesnenin opaklığı.</summary>
    private const int Opaque = 255;

    /// <summary>
    /// DXF saydamlık değeri (440; katmanda AcCmTransparency 1071): 0x2000000 bitiyle en düşük bayt opaklıktır,
    /// 0x1000000 "bloğa göre" (-2); öteki değerler (0: katmana göre ya da ayarlanmamış) null.
    /// </summary>
    private static int? AlphaOrNull(long? value) =>
        value is not { } t ? null
        : (t & 0x2000000) != 0 ? (int)(t & 0xFF)
        : (t & 0x1000000) != 0 ? ByBlockAlpha
        : null;

    /// <summary>Katmanın saydamlığı, genişletilmiş verisinden (1001 AcCmTransparency, 1071 değer); opaksa null.</summary>
    private static int? LayerTransparency(List<(int Code, string Value)> fields)
    {
        var app = false;
        foreach (var (code, value) in fields)
        {
            if (code == 1001)
            {
                app = value == "AcCmTransparency";
            }
            else if (
                app
                && code == 1071
                && long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var t)
            )
            {
                return AlphaOrNull(t) is >= 0 and < Opaque and var alpha ? alpha : null;
            }
        }

        return null;
    }

    /// <summary>
    /// Kaydın çizgi tipi (6), çizgi tipi ölçeği (48), çizgi kalınlığı (370) ve saydamlığı (440), <see cref="ReadItem"/>'in
    /// ürettiğine yazılır (d.Fields hâlâ kaydın alanlarıdır). Çizgi tipi ve kalınlığı çizgi olarak çizilen varlıklara,
    /// öncülerin çizgilerine ve katıların kenarlarına; saydamlık örtü dışındaki bütün varlıklara ve parçalara. Blok
    /// referansı ise "bloğa göre" içeriğine geçirmek için kendisininkileri taşır.
    /// </summary>
    private static object? WithStyle(object? item, ParserState d)
    {
        var alpha = AlphaOrNull(IntValueOrNull(d.Fields, 440));
        item = WithLineStyle(item, d);
        if (alpha is null)
        {
            return item;
        }

        return item switch
        {
            DxfEntity v => v.Type == "WIPEOUT" ? v : v with { Alpha = alpha },
            BlockReference r => r with { Alpha = alpha },
            Compound g => new Compound(
                g.Items.Select(p =>
                        p switch
                        {
                            DxfEntity v => v with { Alpha = alpha },
                            BlockReference r => r with { Alpha = alpha },
                            _ => p,
                        }
                    )
                    .ToArray()
            ),
            ModelerRef m => m with { Alpha = alpha },
            _ => item,
        };
    }

    private static object? WithLineStyle(object? item, ParserState d)
    {
        var name = d.LinetypeName(StringValue(d.Fields, 6));
        var scale = DoubleValueOrNull(d.Fields, 48) is { } s ? LinetypeScaleOrNull(s) : null;
        var weight = LineweightOrNull(IntValueOrNull(d.Fields, 370));
        if (name is null && scale is null && weight is null)
        {
            return item;
        }

        DxfEntity Styled(DxfEntity v) => v with { Linetype = name, LinetypeScale = scale, Lineweight = weight };
        return item switch
        {
            DxfEntity v when Stroked(v.Type) => Styled(v),
            // Desen çizgilerinin kesikleri desenden gelir; taramaya yalnızca çizgi kalınlığı uygulanır.
            DxfEntity { Type: "HATCH" } v when weight is not null => v with { Lineweight = weight },
            BlockReference r => r with { Linetype = name, Lineweight = weight },
            Compound g => new Compound(
                g.Items.Select(p => p is DxfEntity v && Stroked(v.Type) ? Styled(v) : p).ToArray()
            ),
            ModelerRef m => m with { Linetype = name, LinetypeScale = scale, Lineweight = weight },
            _ => item,
        };
    }

    /// <summary>
    /// Geçerli kaydı (kod 0) okur ve sonraki kayda ilerler. Dönen: <see cref="DxfEntity"/>, <see cref="BlockReference"/>,
    /// <see cref="Ignored"/> ya da desteklenmeyen kayıtlar için null.
    /// </summary>
    private static object? ReadItem(PairReader reader, ParserState d)
    {
        var type = reader.Value.ToUpperInvariant();
        var fields = d.Fields;
        reader.ReadFields(fields, d.RawText);
        var layer = d.Layer(StringValue(fields, 8) ?? "0");
        // Gerçek renk (420) varsa ACI'nin (62, en yakın ACI) yerine geçer.
        var color = TrueColorOrNull(fields) ?? IntValueOrNull(fields, 62);
        // Nesne koordinat sistemindeki (OCS) türler: uzama yönü -Z ise koordinatlar X'te aynalanmıştır.
        var ocs = true;

        DxfEntity? v;
        switch (type)
        {
            case "LINE":
                return new DxfEntity
                {
                    Type = "LINE",
                    Layer = layer,
                    Color = color,
                    Points = new Point[]
                    {
                        new(DoubleValue(fields, 10), DoubleValue(fields, 20)),
                        new(DoubleValue(fields, 11), DoubleValue(fields, 21)),
                    },
                };
            case "POINT":
                return new DxfEntity
                {
                    Type = "POINT",
                    Layer = layer,
                    Color = color,
                    Points = new Point[] { new(DoubleValue(fields, 10), DoubleValue(fields, 20)) },
                };
            case "LWPOLYLINE":
            {
                // Köşe başına başlangıç (40) ve bitiş (41) genişliği; hiçbiri yoksa sabit genişlik (43) bütün kenarlarındır.
                var vertices = new List<(Point, double)>();
                var widths = new List<(double Start, double End)>();
                var varying = false;
                double? x = null;
                foreach (var (code, value) in fields)
                {
                    if (code == 10)
                    {
                        x = ParseDouble(value);
                    }
                    else if (code == 20 && x is { } xv)
                    {
                        vertices.Add((new Point(xv, ParseDouble(value)), 0));
                        widths.Add((0, 0));
                        x = null;
                    }
                    else if (code == 42 && vertices.Count > 0)
                    {
                        vertices[^1] = (vertices[^1].Item1, ParseDouble(value));
                    }
                    else if (code is 40 or 41 && vertices.Count > 0)
                    {
                        var w = Math.Max(0, ParseDouble(value));
                        widths[^1] = code == 40 ? (w, widths[^1].End) : (widths[^1].Start, w);
                        varying |= w > 0;
                    }
                }
                if (!varying && DoubleValueOrNull(fields, 43) is double constant and > 0)
                {
                    for (var i = 0; i < widths.Count; i++)
                    {
                        widths[i] = (constant, constant);
                    }
                }

                var isClosed = ((IntValueOrNull(fields, 70) ?? 0) & 1) != 0;
                var (points, polylineWidths) = Polyline(vertices, widths, isClosed);
                v = new DxfEntity
                {
                    Type = "LWPOLYLINE",
                    Layer = layer,
                    Color = color,
                    Points = points,
                    IsClosed = isClosed,
                    Widths = polylineWidths,
                };
                break;
            }
            case "POLYLINE":
            {
                // Eski tip çoklu çizgi: ardından VERTEX varlıkları ve SEQEND gelir.
                var flags = IntValueOrNull(fields, 70) ?? 0;
                ocs = (flags & (8 | 16 | 64)) == 0; // 3B çizgi ve ağlar dünya koordinatındadır
                // Köşe genişlikleri (40/41) yoksa çizginin varsayılanları (başlıktaki 40/41) geçerlidir; 3B çizgi ve
                // ağların genişliği yoktur.
                double defaultStart = DoubleValue(fields, 40),
                    defaultEnd = DoubleValue(fields, 41);
                var vertices = new List<(Point, double)>();
                var widths = new List<(double Start, double End)>();
                while (!reader.AtEnd && reader.Code == 0 && reader.Value == "VERTEX")
                {
                    reader.ReadFields(d.Vertex);
                    // Çokyüzlü ağın yüz kayıtlarının (bayrak 128, 64 değil) koordinatı yoktur.
                    var vb = IntValueOrNull(d.Vertex, 70) ?? 0;
                    if ((vb & 128) != 0 && (vb & 64) == 0)
                    {
                        continue;
                    }

                    vertices.Add(
                        (new Point(DoubleValue(d.Vertex, 10), DoubleValue(d.Vertex, 20)), DoubleValue(d.Vertex, 42))
                    );
                    widths.Add(
                        (
                            Math.Max(0, DoubleValueOrNull(d.Vertex, 40) ?? defaultStart),
                            Math.Max(0, DoubleValueOrNull(d.Vertex, 41) ?? defaultEnd)
                        )
                    );
                }
                if (!reader.AtEnd && reader.Code == 0 && reader.Value == "SEQEND")
                {
                    reader.ReadFields(d.Vertex);
                }

                var isClosed = (flags & 1) != 0;
                var (points, polylineWidths) = Polyline(vertices, ocs ? widths : null, isClosed);
                v = new DxfEntity
                {
                    Type = "POLYLINE",
                    Layer = layer,
                    Color = color,
                    Points = points,
                    IsClosed = isClosed,
                    Widths = polylineWidths,
                };
                break;
            }
            case "CIRCLE":
                v = new DxfEntity
                {
                    Type = "CIRCLE",
                    Layer = layer,
                    Color = color,
                    Points = new Point[] { new(DoubleValue(fields, 10), DoubleValue(fields, 20)) },
                    Radius = DoubleValue(fields, 40),
                };
                break;
            case "ARC":
                v = new DxfEntity
                {
                    Type = "ARC",
                    Layer = layer,
                    Color = color,
                    Points = new Point[] { new(DoubleValue(fields, 10), DoubleValue(fields, 20)) },
                    Radius = DoubleValue(fields, 40),
                    StartAngle = DoubleValue(fields, 50),
                    EndAngle = DoubleValue(fields, 51),
                };
                break;
            case "ELLIPSE":
                // Merkez ve büyük eksen dünya koordinatındadır; 41/42 parametre açısıdır (radyan).
                return Ellipse(layer, color, fields);
            case "SPLINE":
                // Kontrol ve uydurma noktaları dünya koordinatındadır (OCS dönüşümü uygulanmaz).
                return Spline(layer, color, fields);
            case "TEXT":
            case "MTEXT":
            case "ATTRIB":
            {
                if (type == "ATTRIB" && ((IntValueOrNull(fields, 70) ?? 0) & 1) != 0)
                {
                    return Ignored; // görünmez öznitelik
                }
                // MTEXT'in "101 Embedded Object" bölümü (sütun ve yerleşim verisi) kodları yineler: orada 10 yön, 11/21
                // konumdur. Okunursa konum yön sanılır ve yazı eğik çizilir; bu yüzden yalnız 101'den önceki kodlar okunur.
                var own =
                    type == "MTEXT" && fields.FindIndex(c => c.Code == 101) is > 0 and var cut
                        ? fields.GetRange(0, cut)
                        : fields;
                var text =
                    string.Concat(own.Where(c => c.Code == 3).Select(c => c.Value)) + (StringValue(own, 1) ?? "");
                // Açı derecedir (MTEXT'te başvuru belgesi radyan dese de AutoCAD derece yazar); MTEXT'in 11/21 yön
                // vektörü varsa önceliklidir ve konumu dünya koordinatındadır.
                double? angle =
                    type == "MTEXT" && DoubleValueOrNull(own, 11) is { } yx
                        ? Math.Atan2(DoubleValue(own, 21), yx) * 180 / Math.PI
                        : DoubleValueOrNull(own, 50);
                // TEXT/ATTRIB genişlik çarpanı kendi kaydındadır (oluşturulurken stilden kopyalanır); MTEXT stilinkini
                // kullanır, yazının başındaki biçim kodları onu, yüksekliği ve yazı tipini değiştirebilir.
                // Oluşturma bayrakları (71; MTEXT'te bağlantı noktasıdır): 2 ters, 4 baş aşağı. Baş aşağı yazı 180°
                // döndürülmüş ters yazıdır; ikisi birden 180° döndürülmüş düz yazıdır.
                var generation = type == "MTEXT" ? 0 : IntValueOrNull(own, 71) ?? 0;
                var backward = (generation & 2) != 0;
                if ((generation & 4) != 0)
                {
                    (angle, backward) = (((angle ?? 0) + 180) % 360, !backward);
                }

                var style = d.Styles.GetValueOrDefault(StringValue(own, 7) ?? "Standard");
                var (height, widthFactor, font) =
                    type == "MTEXT"
                        ? MTextFormat(text, DoubleValue(own, 40), style?.Width ?? 1, style?.Font)
                        : (DoubleValue(own, 40), DoubleValueOrNull(own, 41) ?? 1, style?.Font);
                var attachment = Math.Clamp(IntValueOrNull(own, 71) ?? 1, 1, 9);
                var (alignment, paragraphs) =
                    type == "MTEXT" ? ParagraphFormat(text, attachment, DoubleValue(own, 40)) : (null, null);
                var whole = RunFormat.Of(height, widthFactor, font, d);
                var (plain, spans) = RichText(
                    d.Decode(text),
                    type == "MTEXT" ? RunFormat.Of(DoubleValue(own, 40), style?.Width ?? 1, style?.Font, d) : whole,
                    whole,
                    color,
                    d
                );
                v = new DxfEntity
                {
                    Type = type == "MTEXT" ? "MTEXT" : "TEXT",
                    Layer = layer,
                    Color = color,
                    Points = new Point[] { new(DoubleValue(own, 10), DoubleValue(own, 20)) },
                    Text = plain,
                    Spans = spans,
                    Height = height,
                    Angle = angle == 0 ? null : angle,
                    Attachment = type == "MTEXT" ? attachment : null,
                    Alignment = d.Alignment(alignment),
                    Paragraphs = paragraphs,
                    Width = type == "MTEXT" && DoubleValue(own, 41) is > 0 and var width ? width : null,
                    WidthFactor = WidthFactor(widthFactor),
                    Font = d.FontName(font?.Family),
                    Bold = font?.Bold ?? false,
                    Italic = font?.Italic ?? false,
                    Backward = backward,
                };
                ocs = type != "MTEXT";
                break;
            }
            case "SOLID":
            case "TRACE":
            {
                // Köşe sırası 1-2-4-3'tür; üçgende 4. köşe 3. ile aynıdır.
                var p3 = new Point(DoubleValue(fields, 12), DoubleValue(fields, 22));
                var p4 = DoubleValueOrNull(fields, 13) is { } x4 ? new Point(x4, DoubleValue(fields, 23)) : p3;
                v = new DxfEntity
                {
                    Type = "SOLID",
                    Layer = layer,
                    Color = color,
                    Pattern = "SOLID",
                    Points = new Point[]
                    {
                        new(DoubleValue(fields, 10), DoubleValue(fields, 20)),
                        new(DoubleValue(fields, 11), DoubleValue(fields, 21)),
                        p4,
                        p3,
                    },
                };
                break;
            }
            case "HATCH":
                v = ParseHatch(layer, color, fields);
                if (v is null)
                {
                    return null;
                }

                break;
            case "WIPEOUT":
                // Konum ve u/v vektörleri dünya koordinatındadır (OCS dönüşümü uygulanmaz).
                return Wipeout(layer, color, fields) ?? Ignored;
            case "MULTILEADER":
            case "MLEADER":
                return MLeader(layer, color, fields, d) is { Items.Count: > 0 } leader ? leader : Ignored;
            case "INSERT":
            {
                var name = StringValue(fields, 2);
                if (string.IsNullOrEmpty(name))
                {
                    return null;
                }

                var r = new BlockReference(
                    name,
                    layer,
                    color,
                    new Point(DoubleValue(fields, 10), DoubleValue(fields, 20)),
                    DoubleValueOrNull(fields, 41) ?? 1,
                    DoubleValueOrNull(fields, 42) ?? 1,
                    DoubleValue(fields, 50),
                    Math.Max(1, IntValueOrNull(fields, 70) ?? 1),
                    Math.Max(1, IntValueOrNull(fields, 71) ?? 1),
                    DoubleValue(fields, 44),
                    DoubleValue(fields, 45),
                    DoubleValueOrNull(fields, 230) < 0,
                    IsDimension: false
                );
                // Öznitelikler (ATTRIB) referanstan sonra ayrı kayıtlar olarak gelir ve SEQEND ile biter; referansla aynı
                // koordinat sisteminde (dünya ya da üst blok) oldukları için çağıran döngü onları ayrı yazılar olarak okur.
                return r;
            }
            case "DIMENSION":
            case "ARC_DIMENSION":
            case "LARGE_RADIAL_DIMENSION":
            {
                // Ölçünün çizilmiş hâli adsız bir bloktadır (*D…, 2), dünya koordinatında. Yay uzunluğu (ARC_DIMENSION)
                // ve kırık yarıçap (LARGE_RADIAL_DIMENSION) ölçüleri de aynı biçimde yazılır.
                var name = StringValue(fields, 2);
                return string.IsNullOrEmpty(name)
                    ? null
                    : new BlockReference(
                        name,
                        layer,
                        color,
                        default,
                        1,
                        1,
                        0,
                        1,
                        1,
                        0,
                        0,
                        MirroredOcs: false,
                        IsDimension: true
                    );
            }
            case "ACAD_TABLE":
                return Table(layer, color, fields, d);
            case "REGION":
            case "3DSOLID":
            case "BODY":
            {
                // AutoCAD 2013 ve sonrası geometriyi ACDSDATA bölümüne (ikili SAB) yazar; daha eskileri kaydın içine, 1 ve
                // 3 kodlu satırlarda şifreli SAT metni olarak. İkisi de nesnenin tanıtıcısıyla eşlenip Build'de açılır.
                if (StringValue(fields, 5) is not { } handle)
                {
                    return null;
                }

                var key = HandleValue(handle);
                if (DxfAcis.SatText(d.RawText) is { } sat && DxfAcis.EdgesFromSat(sat) is { } edges)
                {
                    d.ModelerEdges[key] = edges;
                }

                return new ModelerRef(key, layer, color);
            }
            case "LEADER":
                return Leader(layer, color, fields, d);
            case "OLE2FRAME":
                return Ole(layer, color, fields, d);
            case "VIEWPORT":
            {
                // Görünüm merkezi (12/22) görüntü koordinat sistemindedir: başlangıcı hedef noktası (17/27), eksenleri
                // görünüm dönüşü (51) kadar ters döndürülmüş. Bayrak 0x20000 pencere kapalı, 0x10000 kırpma sınırı (340) var.
                var twist = DoubleValue(fields, 51);
                var radians = -twist * Math.PI / 180;
                var (vx, vy) = (DoubleValue(fields, 12), DoubleValue(fields, 22));
                var viewCenter = new Point(
                    DoubleValue(fields, 17) + vx * Math.Cos(radians) - vy * Math.Sin(radians),
                    DoubleValue(fields, 27) + vx * Math.Sin(radians) + vy * Math.Cos(radians)
                );
                var flags = IntValueOrNull(fields, 90) ?? 0;
                return new ViewportRef(
                    layer,
                    color,
                    IntValueOrNull(fields, 69) ?? 0,
                    new Point(DoubleValue(fields, 10), DoubleValue(fields, 20)),
                    DoubleValue(fields, 40),
                    DoubleValue(fields, 41),
                    viewCenter,
                    DoubleValue(fields, 45),
                    twist,
                    Off: (flags & 0x20000) != 0,
                    fields.Where(f => f.Code == 341).Select(f => f.Value).ToArray(),
                    (flags & 0x10000) != 0 ? HandleValue(StringValue(fields, 340)) : 0
                );
            }
            case "VERTEX":
            case "SEQEND":
            case "ATTDEF":
                return Ignored;
            default:
                return null;
        }
        return ocs && DoubleValueOrNull(fields, 230) < 0 ? Transform(v, DxfTransform.MirrorX) : v;
    }

    /// <summary>
    /// WIPEOUT: arkasında kalanı (çizim sırasında kendinden önce gelenleri) arka plan rengiyle örten çokgen. Bir görüntü
    /// gibi tanımlanır: konum (10) sol alt köşe, u/v (11, 12) bir pikselin kenarları, boyut (13/23) piksel sayısı
    /// (örtüde 1×1). Kırpma sınırı (14/24) piksel koordinatındadır: piksel merkezleri 0…n−1, y aşağı doğru; 71 = 1 ise
    /// iki karşı köşe, 2 ise çokgendir. Kırpma kapalıysa (280 = 0) görüntünün tamamı örtülür.
    /// </summary>
    private static DxfEntity? Wipeout(string layer, int? color, List<(int Code, string Value)> fields)
    {
        var origin = new Point(DoubleValue(fields, 10), DoubleValue(fields, 20));
        var u = new Point(DoubleValue(fields, 11), DoubleValue(fields, 21));
        var v = new Point(DoubleValue(fields, 12), DoubleValue(fields, 22));
        double columns = DoubleValueOrNull(fields, 13) ?? 1,
            rows = DoubleValueOrNull(fields, 23) ?? 1;

        var boundary = new List<Point>();
        double? x = null;
        foreach (var (code, value) in fields)
        {
            if (code == 14)
            {
                x = ParseDouble(value);
            }
            else if (code == 24 && x is { } bx)
            {
                boundary.Add(new Point(bx, ParseDouble(value)));
                x = null;
            }
        }
        if ((IntValueOrNull(fields, 280) ?? 1) == 0 || boundary.Count < 2)
        {
            boundary = [new(-0.5, -0.5), new(columns - 0.5, rows - 0.5)];
        }

        if (boundary.Count == 2)
        {
            var (a, b) = (boundary[0], boundary[1]);
            boundary = [a, new(b.X, a.Y), b, new(a.X, b.Y)];
        }
        if (boundary.Count > 3 && boundary[0] == boundary[^1])
        {
            boundary.RemoveAt(boundary.Count - 1);
        }

        if (boundary.Count < 3)
        {
            return null;
        }

        return new DxfEntity
        {
            Type = "WIPEOUT",
            Layer = layer,
            Color = color,
            IsClosed = true,
            Points = boundary
                .Select(p =>
                {
                    double s = p.X + 0.5,
                        t = rows - 0.5 - p.Y;
                    return new Point(origin.X + u.X * s + v.X * t, origin.Y + u.Y * s + v.Y * t);
                })
                .ToArray(),
        };
    }

    /// <summary>
    /// AutoCAD tablosu (ACAD_TABLE): çizilmiş hâli (hücre çizgileri, dolgular, yazılar) adsız bir bloktadır (*T…, 2),
    /// tablonun koordinatlarında; blok ekleme noktasına (10) taşınır. Tablonun yönü (11, yatay yön vektörü) döndürülmüş
    /// tabloda bloğun içine işlenmiş olabilir: bloktaki yazılar yatay duruyorsa blok yön kadar döndürülür, yön açısında
    /// duruyorsa (ya da yazı yoksa) yalnızca taşınır. Hücre verisi (yazılar, biçimler) okunmaz; blok yoksa tablo
    /// gösterilemeyen sayılır.
    /// </summary>
    private static BlockReference? Table(string layer, int? color, List<(int Code, string Value)> fields, ParserState d)
    {
        var name = StringValue(fields, 2);
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        var direction = Math.Atan2(DoubleValue(fields, 21), DoubleValueOrNull(fields, 11) ?? 1) * 180 / Math.PI;
        static double Difference(double a, double b) => Math.Abs(Math.IEEERemainder(a - b, 360));
        var angle = 0.0;
        // BLOCKS bölümü ENTITIES'ten önce gelir; blok henüz okunmamışsa (iç içe tablo) yalnızca taşınır.
        if (Difference(direction, 0) > 1e-6 && d.Blocks.TryGetValue(name, out var block))
        {
            var texts = block
                .Items.OfType<DxfEntity>()
                .Where(v => v.Type is "TEXT" or "MTEXT")
                .Select(v => v.Angle ?? 0)
                .ToList();
            int level = texts.Count(a => Difference(a, 0) < 0.01),
                turned = texts.Count(a => Difference(a, direction) < 0.01);
            if (level > turned)
            {
                angle = direction;
            }
        }
        return new BlockReference(
            name,
            layer,
            color,
            new Point(DoubleValue(fields, 10), DoubleValue(fields, 20)),
            1,
            1,
            angle,
            1,
            1,
            0,
            0,
            MirroredOcs: false,
            IsDimension: false
        );
    }

    /// <summary>
    /// OLE nesnesi (OLE2FRAME): çerçevesi (10/20 sol üst, 11/21 sağ alt köşe) ve ikili verisi (310 satırları, onaltılık).
    /// Veri, dört köşeyi (sol üst, sağ üst, sağ alt, sol alt) taşıyan 128 baytlık bir başlıkla başlayan OLE bileşik
    /// belgesidir; önizleme resmi <see cref="DxfOle"/> ile varlıklara açılır. Resim okunamazsa çerçeve ve nesnenin türünü
    /// (3, ör. "Microsoft Excel Çalışma Sayfası") yazan bir etiket çizilir. Konumu olmayan (verisiz) kayıt çizilmez.
    /// </summary>
    private static object Ole(string layer, int? color, List<(int Code, string Value)> fields, ParserState d)
    {
        if (DoubleValueOrNull(fields, 10) is not { } left || DoubleValueOrNull(fields, 11) is not { } right)
        {
            return Ignored;
        }

        var upperLeft = new Point(left, DoubleValue(fields, 20));
        var lowerRight = new Point(right, DoubleValue(fields, 21));
        var (upperRight, lowerLeft) = (new Point(lowerRight.X, upperLeft.Y), new Point(upperLeft.X, lowerRight.Y));
        static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        byte[] data;
        try
        {
            data = Convert.FromHexString(string.Concat(fields.Where(f => f.Code == 310).Select(f => f.Value)));
        }
        catch (FormatException)
        {
            data = [];
        }
        // Başlıktaki köşeler (2 bayttan sonra x, y, z) döndürülmüş çerçeveyi de verir; kaydınkilerle uyuşmazsa kullanılmaz.
        if (data.Length >= 98)
        {
            Point Corner(int i) =>
                new(BitConverter.ToDouble(data, 2 + 24 * i), BitConverter.ToDouble(data, 10 + 24 * i));
            var tolerance = 1e-6 * Math.Max(Distance(upperLeft, lowerRight), 1);
            if (Distance(Corner(0), upperLeft) < tolerance && Distance(Corner(2), lowerRight) < tolerance)
            {
                (upperRight, lowerLeft) = (Corner(1), Corner(3));
            }
        }
        if (
            data.Length > 0
            && DxfOle.Picture(data, upperLeft, upperRight, lowerLeft, layer, f => d.FontName(f, decoded: true))
                is { } parts
        )
        {
            return new Compound(parts);
        }

        var description = StringValue(fields, 3) is { Length: > 0 } s ? d.Decode(s) : null;
        var label = description is null ? "OLE nesnesi" : $"OLE nesnesi: {description}";
        double width = Distance(upperLeft, upperRight),
            height = Distance(upperLeft, lowerLeft);
        var angle = Math.Atan2(upperRight.Y - upperLeft.Y, upperRight.X - upperLeft.X) * 180 / Math.PI;
        return new Compound([
            new DxfEntity
            {
                Type = "LWPOLYLINE",
                Layer = layer,
                Color = color,
                IsClosed = true,
                Points =
                [
                    upperLeft,
                    upperRight,
                    new Point(upperRight.X + lowerLeft.X - upperLeft.X, upperRight.Y + lowerLeft.Y - upperLeft.Y),
                    lowerLeft,
                ],
            },
            new DxfEntity
            {
                Type = "MTEXT",
                Layer = layer,
                Color = color,
                Text = label,
                Attachment = 5,
                Points = [new Point((upperRight.X + lowerLeft.X) / 2, (upperRight.Y + lowerLeft.Y) / 2)],
                Height = Math.Min(height * 0.08, 0.9 * width / (0.6 * label.Length)),
                Angle = Math.Abs(angle) < 1e-9 ? null : angle,
            },
        ]);
    }
}
