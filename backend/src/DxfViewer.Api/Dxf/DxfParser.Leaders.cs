namespace DxfViewer.Api.Dxf;

public static partial class DxfParser
{
    /// <summary>
    /// MULTILEADER (çoklu öncü): "CONTEXT_DATA{ … }" içinde içerik (yazı ya da blok) ve "LEADER{ … LEADER_LINE{ … } … }"
    /// öncüleri; bölüm dışındaki alanlar stilin (ya da nesnenin) özellikleridir: 170 çizgi tipi (0 görünmez), 172 içerik
    /// türü (1 blok, 2 yazı), 291 kırık açık, 342 ok bloğu, 42 ok boyu, 91/92 çizgi/yazı rengi. Aynı kodlar bölümlere
    /// göre başka anlam taşıdığından alanlar sırayla, bulunulan bölüm izlenerek okunur. Bağlam verisindeki boyutlar
    /// (yazı yüksekliği 41, ok boyu 140) ölçeklenmiş hâliyledir.
    /// <para>
    /// Her öncü çizgisi: noktaları (ilki ok ucu) → son öncü noktası; ardından son noktadan kırık yönünde kırık uzunluğu
    /// kadar yatay bir çizgi. Ok varsayılan olarak dolu üçgendir (boy × boy/3); özel ok (ör. _Dot) bloğu ok boyu ölçeğinde,
    /// ucu öncü yönüne bakacak şekilde eklenir. Yazı, bağlantı noktasıyla birlikte MTEXT olarak çıkar.
    /// </para>
    /// </summary>
    private static Compound? MLeader(string layer, int? color, List<(int Code, string Value)> fields, ParserState d)
    {
        const int Top = 0,
            Context = 1,
            Leader = 2,
            Line = 3;
        var section = Top;
        var xs = new double[7]; // bekleyen X koordinatları (kod 10–16)
        string? text = null,
            textStyle = null,
            styleTextStyle = null,
            arrowHandle = null,
            blockHandle = null,
            styleBlockHandle = null;
        Point? textAt = null,
            blockAt = null;
        Point textDirection = default;
        double textHeight = 0,
            textRotation = 0,
            textWidth = 0,
            arrowSize = 0,
            styleArrowSize = 0,
            blockScaleX = 1,
            blockScaleY = double.NaN,
            blockRotation = 0;
        int attachment = 1,
            leaderType = 1,
            contentType = -1;
        int? textColor = null,
            styleTextColor = null,
            lineColor = null,
            blockColor = null;
        var dogleg = true;
        var leaders = new List<LeaderData>();
        LeaderData? leader = null;
        List<Point>? line = null;

        foreach (var (code, value) in fields)
        {
            if (code is >= 10 and <= 16)
            {
                xs[code - 10] = ParseDouble(value);
            }

            Point? p = code is >= 20 and <= 26 ? new Point(xs[code - 20], ParseDouble(value)) : null;
            switch (section)
            {
                case Top:
                    switch (code)
                    {
                        case 300:
                            section = Context;
                            break;
                        case 170:
                            leaderType = ParseInt(value);
                            break;
                        case 172:
                            contentType = ParseInt(value);
                            break;
                        case 291:
                            dogleg = ParseInt(value) != 0;
                            break;
                        case 342:
                            arrowHandle = value;
                            break;
                        case 42:
                            styleArrowSize = ParseDouble(value);
                            break;
                        case 91:
                            lineColor = ParseInt(value);
                            break;
                        case 92:
                            styleTextColor = ParseInt(value);
                            break;
                        case 344:
                            styleBlockHandle = value;
                            break;
                        case 343:
                            styleTextStyle = value;
                            break;
                    }
                    break;
                case Context:
                    switch (code)
                    {
                        case 301:
                            section = Top;
                            break;
                        case 302:
                            leaders.Add(leader = new LeaderData());
                            section = Leader;
                            break;
                        case 304:
                            text = value;
                            break;
                        case 340:
                            textStyle = value;
                            break;
                        case 41:
                            textHeight = ParseDouble(value);
                            break;
                        case 43:
                            textWidth = ParseDouble(value);
                            break;
                        case 140:
                            arrowSize = ParseDouble(value);
                            break;
                        case 42:
                            textRotation = ParseDouble(value);
                            break; // radyan
                        case 171:
                            attachment = ParseInt(value);
                            break;
                        case 90:
                            textColor = ParseInt(value);
                            break;
                        case 341:
                            blockHandle = value;
                            break;
                        case 16:
                            blockScaleX = ParseDouble(value);
                            break;
                        case 26:
                            blockScaleY = ParseDouble(value);
                            break;
                        case 46:
                            blockRotation = ParseDouble(value);
                            break; // radyan
                        case 93:
                            blockColor = ParseInt(value);
                            break;
                        case 22:
                            textAt = p;
                            break;
                        case 23:
                            textDirection = p!.Value;
                            break;
                        case 25:
                            blockAt = p;
                            break;
                    }
                    break;
                case Leader:
                    if (code == 303)
                    {
                        section = Context;
                    }
                    else if (code == 304 && value == "LEADER_LINE{")
                    {
                        leader!.Lines.Add(line = []);
                        section = Line;
                    }
                    else if (code == 20)
                    {
                        leader!.Last = p;
                    }
                    else if (code == 21)
                    {
                        leader!.Dogleg = p!.Value;
                    }
                    else if (code == 40)
                    {
                        leader!.DoglegLength = ParseDouble(value);
                    }

                    break;
                case Line:
                    if (code == 305)
                    {
                        section = Leader;
                    }
                    else if (code == 20)
                    {
                        line!.Add(p!.Value);
                    }

                    break;
            }
        }

        var items = new List<object>();
        if (leaderType != 0)
        {
            var size = arrowSize > 0 ? arrowSize : styleArrowSize;
            var stroke = ComponentColor(lineColor, color);
            var arrowBlock =
                arrowHandle is not null && d.BlockNames.TryGetValue(arrowHandle, out var arrowName) ? arrowName : null;
            foreach (var l in leaders)
            {
                foreach (var vertices in l.Lines)
                {
                    var n = new List<Point>(vertices);
                    if (l.Last is { } last)
                    {
                        n.Add(last);
                    }

                    n = n.Where((k, i) => i == 0 || k != n[i - 1]).ToList();
                    if (n.Count < 2)
                    {
                        continue;
                    }

                    items.Add(
                        new DxfEntity
                        {
                            Type = "LEADER",
                            Layer = layer,
                            Color = stroke,
                            Points = n.ToArray(),
                        }
                    );
                    if (size > 0)
                    {
                        items.Add(Arrowhead(n[0], n[1], size, arrowBlock, layer, stroke));
                    }
                }
                var length = Math.Sqrt(l.Dogleg.X * l.Dogleg.X + l.Dogleg.Y * l.Dogleg.Y);
                if (dogleg && l.Last is { } start && l.DoglegLength > 0 && length > 0)
                {
                    var end = new Point(
                        start.X + l.Dogleg.X / length * l.DoglegLength,
                        start.Y + l.Dogleg.Y / length * l.DoglegLength
                    );
                    items.Add(
                        new DxfEntity
                        {
                            Type = "LEADER",
                            Layer = layer,
                            Color = stroke,
                            Points = new[] { start, end },
                        }
                    );
                }
            }
        }

        var block = blockHandle ?? styleBlockHandle;
        if (
            contentType == 1
            && blockAt is { } at
            && block is not null
            && d.BlockNames.TryGetValue(block, out var blockName)
        )
        {
            items.Add(
                new BlockReference(
                    blockName,
                    layer,
                    ComponentColor(blockColor, color),
                    at,
                    blockScaleX,
                    double.IsNaN(blockScaleY) ? blockScaleX : blockScaleY,
                    blockRotation * 180 / Math.PI,
                    1,
                    1,
                    0,
                    0,
                    MirroredOcs: false,
                    IsDimension: false
                )
            );
        }
        else if (
            contentType is not (0 or 1)
            && !string.IsNullOrWhiteSpace(text)
            && textAt is { } position
            && textHeight > 0
        )
        {
            var angle =
                textDirection != default
                    ? Math.Atan2(textDirection.Y, textDirection.X) * 180 / Math.PI
                    : textRotation * 180 / Math.PI;
            var style = d.StylesByHandle.GetValueOrDefault(textStyle ?? styleTextStyle ?? "");
            var (height, widthFactor, font) = MTextFormat(text, textHeight, style?.Width ?? 1, style?.Font);
            var (alignment, paragraphs) = ParagraphFormat(text, Math.Clamp(attachment, 1, 9), textHeight);
            var textColorIndex = ComponentColor(textColor ?? styleTextColor, color);
            var (plain, spans) = RichText(
                d.Decode(text),
                RunFormat.Of(textHeight, style?.Width ?? 1, style?.Font, d),
                RunFormat.Of(height, widthFactor, font, d),
                textColorIndex,
                d
            );
            items.Add(
                new DxfEntity
                {
                    Type = "MTEXT",
                    Layer = layer,
                    Color = textColorIndex,
                    Points = new[] { position },
                    Text = plain,
                    Spans = spans,
                    Height = height,
                    Angle = Math.Abs(angle) < 1e-9 ? null : angle,
                    Attachment = Math.Clamp(attachment, 1, 9),
                    Width = textWidth > 0 ? textWidth : null,
                    Alignment = d.Alignment(alignment),
                    Paragraphs = paragraphs,
                    WidthFactor = WidthFactor(widthFactor),
                    Font = d.FontName(font?.Family),
                    Bold = font?.Bold ?? false,
                    Italic = font?.Italic ?? false,
                }
            );
        }
        return new Compound(items);
    }

    /// <summary>
    /// Eski öncü (LEADER; QLEADER da bunu çizer): köşeler (10/20, dünya koordinatında) arasında çizgi ve ilk köşede ok
    /// başı. Ok boyu ölçü stilinin DIMASZ × DIMSCALE'idir (DIMSCALE 0 ise 1); kaydın genişletilmiş verisindeki DSTYLE
    /// geçersiz kılmaları (1070 değişken kodu, ardından değeri) önceliklidir. Ok bloğu DIMLDRBLK'tır, yoksa dolu üçgen.
    /// AutoCAD ilk parça ok boyunun iki katından kısaysa oku çizmez. Eğri yol (72 = 1) köşeler arasında düz çizilir.
    /// </summary>
    private static object Leader(string layer, int? color, List<(int Code, string Value)> fields, ParserState d)
    {
        var points = new List<Point>();
        double? x = null;
        foreach (var (code, value) in fields)
        {
            if (code == 10)
            {
                x = ParseDouble(value);
            }
            else if (code == 20 && x is { } px)
            {
                points.Add(new Point(px, ParseDouble(value)));
                x = null;
            }
        }
        if (points.Count < 2)
        {
            return Ignored;
        }

        var style = d.DimStyles.GetValueOrDefault(StringValue(fields, 3) ?? "Standard");
        var (arrowSize, scale, arrow) = (style?.ArrowSize ?? 2.5, style?.Scale ?? 1, style?.LeaderArrow);
        var overrides = false;
        int? variable = null;
        foreach (var (code, value) in fields)
        {
            if (code == 1001)
            {
                overrides = false;
            }
            else if (code == 1000)
            {
                overrides = value == "DSTYLE";
            }
            else if (!overrides || code == 1002)
            {
                continue;
            }
            else if (variable is null)
            {
                variable = code == 1070 ? ParseInt(value) : null;
            }
            else
            {
                if (variable == 41)
                {
                    arrowSize = ParseDouble(value);
                }
                else if (variable == 40)
                {
                    scale = ParseDouble(value);
                }
                else if (variable == 341)
                {
                    arrow = value;
                }

                variable = null;
            }
        }

        var items = new List<object>
        {
            new DxfEntity
            {
                Type = "LEADER",
                Layer = layer,
                Color = color,
                Points = points.ToArray(),
            },
        };
        var size = arrowSize * (scale > 0 ? scale : 1);
        double dx = points[1].X - points[0].X,
            dy = points[1].Y - points[0].Y;
        if ((IntValueOrNull(fields, 71) ?? 1) != 0 && size > 0 && Math.Sqrt(dx * dx + dy * dy) >= 2 * size)
        {
            items.Add(
                Arrowhead(
                    points[0],
                    points[1],
                    size,
                    arrow is null ? null : d.BlockNames.GetValueOrDefault(arrow),
                    layer,
                    color
                )
            );
        }

        return new Compound(items);
    }

    /// <summary>
    /// Öncü ok başı: <paramref name="tip"/> ok ucu, <paramref name="next"/> öncünün sonraki noktası. Özel ok bloğu (ucu
    /// orijinde, gövdesi -X yönünde birim boyda çizilmiş) ok boyu ölçeğinde döndürülerek eklenir; yoksa dolu üçgen.
    /// </summary>
    private static object Arrowhead(Point tip, Point next, double size, string? block, string layer, int? color)
    {
        double dx = tip.X - next.X,
            dy = tip.Y - next.Y,
            length = Math.Sqrt(dx * dx + dy * dy);
        var (ux, uy) = (dx / length, dy / length);
        if (block is not null && !block.Equals("_ClosedFilled", StringComparison.OrdinalIgnoreCase))
        {
            return new BlockReference(
                block,
                layer,
                color,
                tip,
                size,
                size,
                Math.Atan2(uy, ux) * 180 / Math.PI,
                1,
                1,
                0,
                0,
                MirroredOcs: false,
                IsDimension: false
            );
        }

        Point baseCenter = new(tip.X - ux * size, tip.Y - uy * size);
        var half = size / 6;
        return new DxfEntity
        {
            Type = "SOLID",
            Layer = layer,
            Color = color,
            Pattern = "SOLID",
            Points = new[]
            {
                tip,
                new Point(baseCenter.X - uy * half, baseCenter.Y + ux * half),
                new Point(baseCenter.X + uy * half, baseCenter.Y - ux * half),
            },
        };
    }

    /// <summary>
    /// MULTILEADER parça rengi (AcCmColor ham değeri, üst bayt yöntemi): 0xC0 katmanın rengi, 0xC1 nesnenin rengi
    /// (BYBLOCK), 0xC2 gerçek renk (alt 24 bit 0xRRGGBB), 0xC3 ACI dizini.
    /// </summary>
    private static int? ComponentColor(int? raw, int? entityColor) =>
        raw is not { } c
            ? entityColor
            : ((uint)c >> 24) switch
            {
                0xC0 => null,
                0xC2 => DxfColor.FromRgb(c),
                0xC3 when (c & 0xFF) is > 0 and < 256 => c & 0xFF,
                _ => entityColor,
            };
}
