namespace DxfViewer.Api.Dxf;

public static partial class DxfParser
{
    /// <summary>
    /// Varlığı afin dönüşümle taşır. Çember ve yaylar dönüşüm benzerlik ise korunur (aynada yay yönü ters döner),
    /// değilse elips olarak parçalanır. Yazının konumu, açısı ve yüksekliği dönüştürülür.
    /// </summary>
    private static DxfEntity Transform(DxfEntity v, DxfTransform t)
    {
        switch (v.Type)
        {
            case "CIRCLE" or "ARC" when v.Radius is { } r && v.Points.Count > 0:
            {
                var m = v.Points[0];
                double a1 = v.Type == "CIRCLE" ? 0 : v.StartAngle ?? 0,
                    a2 = v.Type == "CIRCLE" ? 360 : v.EndAngle ?? 360;
                if (t.IsSimilarity)
                {
                    if (v.Type == "CIRCLE")
                    {
                        return v with
                        {
                            Points = new[] { t.Apply(m) },
                            Radius = r * Math.Sqrt(Math.Abs(t.Determinant)),
                        };
                    }

                    double y1 = DirectionAngle(t, a1),
                        y2 = DirectionAngle(t, a2);
                    return v with
                    {
                        Points = new[] { t.Apply(m) },
                        Radius = r * Math.Sqrt(Math.Abs(t.Determinant)),
                        StartAngle = t.Determinant < 0 ? y2 : y1,
                        EndAngle = t.Determinant < 0 ? y1 : y2,
                    };
                }
                var sweep = a2 - a1;
                while (sweep <= 0)
                {
                    sweep += 360;
                }

                var n = new List<Point>();
                var full = v.Type == "CIRCLE";
                DxfGeometry.AddArc(
                    n,
                    m,
                    new Point(r, 0),
                    new Point(0, r),
                    a1 * Math.PI / 180,
                    sweep * Math.PI / 180,
                    includeEnd: !full
                );
                return v with
                {
                    Type = "ELLIPSE",
                    Points = n.Select(t.Apply).ToArray(),
                    IsClosed = full,
                    Radius = null,
                    StartAngle = null,
                    EndAngle = null,
                };
            }
            case "TEXT" or "MTEXT" when v.Points.Count > 0:
            {
                var radians = (v.Angle ?? 0) * Math.PI / 180;
                var up = t.Direction(-Math.Sin(radians), Math.Cos(radians));
                var along = t.Direction(Math.Cos(radians), Math.Sin(radians));
                var angle = DirectionAngle(t, v.Angle ?? 0);
                // Aynalayan dönüşüm (negatif ölçek, -Z uzama yönü) harfleri de aynalar: yazı ters çevrilir. Ters yazının
                // harfleri açının tersine dizildiğinden açı 180° döner; harfler yine dönüşmüş yönde akar.
                var mirrored = t.Determinant < 0;
                if (mirrored)
                {
                    angle = (angle + 180) % 360;
                }

                double upScale = Math.Sqrt(up.X * up.X + up.Y * up.Y),
                    alongScale = Math.Sqrt(along.X * along.X + along.Y * along.Y);
                return v with
                {
                    Points = new[] { t.Apply(v.Points[0]) },
                    Height = v.Height * upScale,
                    Width = v.Width * alongScale,
                    Paragraphs = ScaleParagraphs(v.Paragraphs, alongScale),
                    Spans = ScaleSpans(v.Spans, upScale, upScale > 0 ? alongScale / upScale : 1),
                    // Eşit olmayan ölçek (ör. X 2, Y 1) harfleri yazı yönünde genişletir ya da daraltır.
                    WidthFactor =
                        upScale > 0 ? WidthFactor((v.WidthFactor ?? 1) * alongScale / upScale) : v.WidthFactor,
                    Angle = Math.Abs(angle) < 1e-9 ? null : angle,
                    Backward = v.Backward != mirrored,
                };
            }
            default:
            {
                // Genişlik dönüşümün ortalama ölçeğiyle büyür (eşit olmayan ölçekte yaklaşık).
                var k = Math.Sqrt(Math.Abs(t.Determinant));
                return v with
                {
                    Points = v.Points.Select(t.Apply).ToArray(),
                    Widths =
                        v.Widths is null || Math.Abs(k - 1) < 1e-12 ? v.Widths : v.Widths.Select(w => w * k).ToArray(),
                    PatternLines = v.PatternLines?.Select(l => TransformHatchLine(l, t)).ToArray(),
                    // Degradenin yönü vektör olarak döner; aynalayan dönüşüm "yukarı" yönünü de aynalar.
                    Gradient = v.Gradient is { } g
                        ? g with
                        {
                            Angle = DirectionAngle(t, g.Angle),
                            Mirrored = g.Mirrored != t.Determinant < 0,
                        }
                        : null,
                };
            }
        }
    }

    /// <summary>
    /// Desen çizgi ailesinin dönüşümü: başlangıç noktası nokta, yön ve kaydırma vektör olarak dönüşür; kesikler yönün
    /// uzama oranıyla büyür (eşit olmayan ölçek ve aynalamada da aile paralel çizgiler olarak kalır).
    /// </summary>
    private static DxfHatchLine TransformHatchLine(DxfHatchLine l, DxfTransform t)
    {
        var radians = l.Angle * Math.PI / 180;
        var d = t.Direction(Math.Cos(radians), Math.Sin(radians));
        var k = Math.Sqrt(d.X * d.X + d.Y * d.Y);
        return new DxfHatchLine(
            Math.Atan2(d.Y, d.X) * 180 / Math.PI,
            t.Apply(l.Base),
            t.Direction(l.Offset.X, l.Offset.Y),
            Math.Abs(k - 1) < 1e-12 ? l.Dashes : l.Dashes.Select(x => x * k).ToArray()
        );
    }

    /// <summary>Paragraf girinti ve durakları yazı yönündeki ölçekle; aynı biçimi paylaşan paragraflar paylaşmaya devam eder.</summary>
    private static IReadOnlyList<DxfParagraph>? ScaleParagraphs(IReadOnlyList<DxfParagraph>? paragraphs, double k)
    {
        if (paragraphs is null || Math.Abs(k - 1) < 1e-12)
        {
            return paragraphs;
        }

        var result = new DxfParagraph[paragraphs.Count];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] =
                i > 0 && ReferenceEquals(paragraphs[i], paragraphs[i - 1]) ? result[i - 1] : paragraphs[i].Scale(k);
        }

        return result;
    }

    /// <summary>Bölüm yükseklikleri yazının yukarı yönündeki ölçekle, genişlik çarpanları iki yönün oranıyla.</summary>
    private static IReadOnlyList<DxfTextSpan>? ScaleSpans(
        IReadOnlyList<DxfTextSpan>? spans,
        double height,
        double width
    )
    {
        if (spans is null || Math.Abs(height - 1) < 1e-12 && Math.Abs(width - 1) < 1e-12)
        {
            return spans;
        }

        return spans.Select(s => s with { Height = s.Height * height, WidthFactor = s.WidthFactor * width }).ToArray();
    }

    /// <summary>Derece cinsinden yönün dönüşümden sonraki açısı (0–360).</summary>
    private static double DirectionAngle(DxfTransform t, double degrees)
    {
        var radians = degrees * Math.PI / 180;
        var y = t.Direction(Math.Cos(radians), Math.Sin(radians));
        var result = Math.Atan2(y.Y, y.X) * 180 / Math.PI;
        return result < 0 ? result + 360 : result;
    }
}
