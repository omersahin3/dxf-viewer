using System.Globalization;
using DxfViewer.Api.Dxf;
using DxfViewer.Api.Models;

namespace DxfViewer.Api.Services;

/// <summary>
/// Görüntüleyicinin çizim verileri: DXF geometrisi, kağıt alanı düzenleri, SHX yazı tipleri, nesne seçimi ve sürüm
/// karşılaştırması. Sonuçlar görüntüleyicinin beklediği JSON biçimindedir (boş alanlar yazılmaz).
/// </summary>
public sealed class DrawingService(FileService files, DxfCache cache, ShxFontStore fonts)
{
    // 2B görüntüleyici için DXF geometrisi. Büyük çizimlerde (FullLoadLimit üstü) yalnızca özet döner;
    // varlıklar görünür alana göre EntitiesAsync ile parça parça istenir.
    private const int FullLoadLimit = 50_000,
        ViewEntityLimit = 120_000,
        CompareEntityLimit = 200_000;

    public async Task<object> DrawingAsync(int id)
    {
        var (d, g) = await files.DxfAsync(id, cache);
        var c = g.Drawing;
        var chunked = c.Entities.Count > FullLoadLimit;
        return new
        {
            fileId = d.Id,
            d.FileName,
            d.Version,
            d.EmbeddedDxfName,
            dxfVersion = c.Version,
            c.Unit,
            c.UnsupportedEntityCount,
            c.BlockReferenceCount,
            bounds = g.Bounds is { } x
                ? new
                {
                    minX = x.Min.X,
                    minY = x.Min.Y,
                    maxX = x.Max.X,
                    maxY = x.Max.Y,
                }
                : null,
            layers = c.AllLayerNames()
                .OrderBy(k => k)
                .Select(name =>
                {
                    var layer = c.Layers.FirstOrDefault(k => k.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                    return new
                    {
                        name,
                        color = layer?.Color ?? 7,
                        linetype = layer?.Linetype,
                        lineweight = layer?.Lineweight,
                        alpha = layer?.Alpha,
                        entityCount = g.LayerEntityCounts.GetValueOrDefault(name),
                    };
                }),
            // Kesikli çizgi tiplerinin desenleri (çizim birimi) ve genel ölçek ($LTSCALE); varsayılan çizgi kalınlığı
            // ($LWDEFAULT) ve kalınlıkların gösterilip gösterilmediği ($LWDISPLAY).
            linetypes = c.Linetypes,
            linetypeShapes = LinetypeShapeDtos(c),
            linetypeScale = c.LinetypeScale,
            lineweightDefault = c.LineweightDefault,
            lineweightDisplay = c.LineweightDisplay,
            regions = g.Regions,
            // İçeriği olan kağıt alanı düzenleri; içerikleri LayoutAsync ile sekme açılınca istenir.
            layouts = c.Layouts.Select(
                (l, i) =>
                    new
                    {
                        index = i,
                        l.Name,
                        entityCount = l.Content.Entities.Count,
                        viewportCount = l.Viewports.Count,
                    }
            ),
            totalEntities = c.Entities.Count,
            chunked,
            entities = DxfEntityDtos(chunked ? [] : c.Entities),
        };
    }

    /// <summary>
    /// Kağıt alanı düzeni: kağıttaki varlıklar (kağıt koordinatında), kâğıt ve görünüm pencereleri. Pencerelerin
    /// gösterdiği model çizimi görüntüleyicide zaten vardır; pencere yalnızca nasıl taşınıp kırpılacağını söyler.
    /// </summary>
    public async Task<object> LayoutAsync(int id, int index)
    {
        var (_, g) = await files.DxfAsync(id, cache);
        var layouts = g.Drawing.Layouts;
        if (index < 0 || index >= layouts.Count)
        {
            throw new NotFoundException(UiText.Of("Düzen bulunamadı.", "Layout not found."));
        }

        var l = layouts[index];
        static object Box((Point Min, Point Max) b) =>
            new
            {
                minX = b.Min.X,
                minY = b.Min.Y,
                maxX = b.Max.X,
                maxY = b.Max.Y,
            };
        return new
        {
            index,
            l.Name,
            l.Inches,
            // $PSLTSCALE (yoksa 1): pencerelerdeki kesikli çizgilerin desen boyu kağıt biriminde, pencere ölçeğinden bağımsız.
            paperLinetypes = g.Drawing.HeaderInt("$PSLTSCALE") != 0,
            paper = l.Paper is { } paper ? Box(paper) : null,
            bounds = l.Bounds() is { } bounds ? Box(bounds) : null,
            l.Content.UnsupportedEntityCount,
            viewports = l.Viewports.Select(v => new
            {
                center = new[] { v.Center.X, v.Center.Y },
                v.Width,
                v.Height,
                viewCenter = new[] { v.ViewCenter.X, v.ViewCenter.Y },
                v.Scale,
                twist = v.Twist == 0 ? (double?)null : v.Twist,
                frozenLayers = v.FrozenLayers.Count == 0 ? null : v.FrozenLayers,
                clip = v.Clip?.Select(n => new[] { n.X, n.Y }),
                v.Order,
            }),
            entities = DxfEntityDtos(l.Content.Entities),
        };
    }

    /// <summary>
    /// SHX yazı tipleri: çizimde yazılan karakterlerin harfleri, yazı tipi biriminde çizgiler ve ilerleme
    /// ([ilerleme, [[x, y, x, y…], …]]); "above" büyük harf yüksekliğidir. Sunucuda yoksa yedeği gelir ("file");
    /// hiçbiri yoksa yazı tipi listede olmaz, görüntüleyici kendi yazı tipiyle çizer.
    /// </summary>
    public async Task<object> FontsAsync(int id)
    {
        var (_, g) = await files.DxfAsync(id, cache);
        var codePage = DxfParser.CodePageOf(g.Drawing);
        var result = new Dictionary<string, object>();
        foreach (var (name, chars) in ShxFont.Usage(g.Drawing))
        {
            if (fonts.Find(name) is not { } found)
            {
                continue;
            }

            var glyphs = new Dictionary<string, object>();
            foreach (var c in chars)
            {
                if (found.Font.Glyph(c, codePage) is { } glyph)
                {
                    glyphs[c.ToString()] = new object[] { Math.Round(glyph.Advance, 3), glyph.Strokes };
                }
            }

            result[name] = new
            {
                file = found.File.Equals(name, StringComparison.OrdinalIgnoreCase) ? null : found.File,
                above = found.Font.Above,
                below = found.Font.Below,
                glyphs,
            };
        }
        return new { fonts = result };
    }

    /// <summary>Görünür alandaki varlıklar; çok küçük kalanlar <paramref name="pixel"/> boyutuna göre sadeleştirilir.</summary>
    public async Task<object> EntitiesAsync(int id, double minX, double minY, double maxX, double maxY, double pixel)
    {
        var (_, g) = await files.DxfAsync(id, cache);
        var r = g.Query(minX, minY, maxX, maxY, pixel, ViewEntityLimit);
        return new
        {
            entities = DxfEntityDtos(r.Entities),
            r.Total,
            r.Simplified,
        };
    }

    /// <summary>
    /// REQ-M05-23: tıklanan nesnenin katman ve özellik bilgileri; nesne yoksa null. Seçim sunucuda tam çizim üzerinde
    /// yapılır (büyük çizimlerde görüntüleyiciye sadeleştirilmiş veri gider); nesnenin tam geometrisi vurgulamak için döner.
    /// </summary>
    public async Task<object?> PickAsync(int id, PickRequest i)
    {
        if (!double.IsFinite(i.X) || !double.IsFinite(i.Y) || !double.IsFinite(i.Tolerance) || i.Tolerance < 0)
        {
            throw new BusinessRuleException(UiText.Of("Geçersiz konum.", "Invalid position."));
        }

        var (_, g) = await files.DxfAsync(id, cache);
        var hidden = i.HiddenLayers is { Length: > 0 } names ? names.ToHashSet(StringComparer.OrdinalIgnoreCase) : null;
        if (i.Layout is { } layout && (layout < 0 || layout >= g.Drawing.Layouts.Count))
        {
            throw new NotFoundException(UiText.Of("Düzen bulunamadı.", "Layout not found."));
        }
        // Düzende önce kağıttaki nesneler ("paper"), sonra görünüm penceresinin gösterdiği model nesnesi seçilir
        // ("model"; geometrisi model koordinatında, "viewport" pencerenin sırası).
        DxfPick? picked;
        var space = "model";
        int? viewport = null;
        if (i.Layout is { } index)
        {
            var found = g.PickInLayout(index, i.X, i.Y, i.Tolerance, hidden);
            picked = found?.Pick;
            viewport = found?.Viewport;
            if (found is { Viewport: null })
            {
                space = "paper";
            }
        }
        else
        {
            picked = g.Pick(i.X, i.Y, i.Tolerance, hidden);
        }

        if (picked is not { } p)
        {
            return null;
        }

        return new
        {
            p.Index,
            entity = DxfEntityDtos([p.Entity]).Single(),
            source = p.Source is { } o
                ? new
                {
                    o.Type,
                    handle = o.Handle == 0 ? null : o.Handle.ToString("X", CultureInfo.InvariantCulture),
                    o.BlockName,
                }
                : null,
            p.Length,
            p.Area,
            space,
            viewport,
        };
    }

    /// <summary>
    /// EPYS-0019: iki sürüm nesne düzeyinde karşılaştırılır; yalnızca eklenen, silinen ve değişen nesnelerin
    /// geometrisi döner (aynı kalan çizim görüntüleyicide zaten açıktır); değişen blokta yalnızca bloğun farklı kısmı.
    /// Sıra fark etmez: eski sürüm "önce" sayılır.
    /// </summary>
    public async Task<object> CompareAsync(int id, int otherId)
    {
        if (id == otherId)
        {
            throw new BusinessRuleException(
                UiText.Of("Bir dosya kendisiyle karşılaştırılamaz.", "A file cannot be compared with itself.")
            );
        }

        (ProjectFile File, DxfView View) first,
            second;
        try
        {
            first = await files.DxfAsync(id, cache);
            second = await files.DxfAsync(otherId, cache);
        }
        catch (BusinessRuleException e)
        {
            throw new BusinessRuleException(
                UiText.Of("Karşılaştırma yapılamadı. ", "The comparison could not be made. ") + e.Message
            );
        }
        if (first.File.ProjectId != second.File.ProjectId)
        {
            throw new BusinessRuleException(
                UiText.Of(
                    "Yalnızca aynı projenin dosyaları karşılaştırılabilir.",
                    "Only files of the same project can be compared."
                )
            );
        }
        // Aynı paftanın sürümlerinde eski sürüm, farklı dosyalarda önce yüklenen "önce" sayılır.
        var sameSheet =
            first.File.Discipline == second.File.Discipline
            && FileService.SheetKey(first.File.FileName) == FileService.SheetKey(second.File.FileName);
        var secondIsOlder = sameSheet
            ? (second.File.Version, second.File.UploadedAt).CompareTo((first.File.Version, first.File.UploadedAt)) < 0
            : (second.File.UploadedAt, second.File.Id).CompareTo((first.File.UploadedAt, first.File.Id)) < 0;
        var (before, after) = secondIsOlder ? (second, first) : (first, second);

        var r = DxfCompare.Compare(before.View.Drawing, after.View.Drawing);
        var limit = CompareEntityLimit;
        // Çok büyük farkta varlıkların bir kısmı gönderilmez (eklenen, silinen, değişen sırasıyla doldurulur). Yaylardan
        // örneklenmiş sık noktalı çizgiler karşılaştırma toleransıyla (gözle ayırt edilemeyecek kadar) seyreltilir.
        List<DxfEntity> Take(DxfDrawing c, IEnumerable<IReadOnlyList<int>> lists)
        {
            var list = new List<DxfEntity>();
            foreach (var indexes in lists)
            {
                foreach (var k in indexes)
                {
                    if (limit <= 0)
                    {
                        return list;
                    }

                    var v = c.Entities[k];
                    list.Add(
                        v.Points.Count > 8
                        && v.Rings is null
                        && v.Type is "LWPOLYLINE" or "POLYLINE" or "SPLINE" or "ELLIPSE"
                            ? v with
                            {
                                Points = DxfGeometry.Simplify(v.Points, r.Tolerance),
                            }
                            : v
                    );
                    limit--;
                }
            }

            return list;
        }
        IEnumerable<DxfChange> Of(DxfChangeKind kind) => r.Changes.Where(c => c.Kind == kind && c.HasGeometry);
        var added = Take(after.View.Drawing, Of(DxfChangeKind.Added).Select(c => c.AfterEntities));
        var deleted = Take(before.View.Drawing, Of(DxfChangeKind.Deleted).Select(c => c.BeforeEntities));
        var changed = Take(after.View.Drawing, Of(DxfChangeKind.Changed).Select(c => c.AfterEntities));
        var changedBefore = Take(before.View.Drawing, Of(DxfChangeKind.Changed).Select(c => c.BeforeEntities));
        var withoutGeometry = r.Changes.Where(c => !c.HasGeometry).ToList();

        var summary = new
        {
            added = r.Count(DxfChangeKind.Added),
            deleted = r.Count(DxfChangeKind.Deleted),
            changed = r.Count(DxfChangeKind.Changed),
            r.Unchanged,
            withoutGeometry = withoutGeometry.Count,
        };
        var regions = after.View.Regions;
        return new
        {
            before = new
            {
                fileId = before.File.Id,
                before.File.Version,
                before.File.FileName,
            },
            after = new
            {
                fileId = after.File.Id,
                after.File.Version,
                after.File.FileName,
            },
            sameSheet,
            summary,
            withoutGeometryTypes = withoutGeometry
                .GroupBy(c => c.Type)
                .Select(t => new { type = t.Key, count = t.Count() })
                .OrderByDescending(t => t.count),
            r.Warnings,
            areas = r.Areas.Select(a => new
            {
                a.MinX,
                a.MinY,
                a.MaxX,
                a.MaxY,
                a.Added,
                a.Deleted,
                a.Changed,
                // Alan bir pafta/kat çerçevesinin içindeyse o adla anılır.
                region = regions
                    .FirstOrDefault(b =>
                        (a.MinX + a.MaxX) / 2 is var x
                        && (a.MinY + a.MaxY) / 2 is var y
                        && x >= b.MinX
                        && x <= b.MaxX
                        && y >= b.MinY
                        && y <= b.MaxY
                    )
                    ?.Name,
            }),
            added = DxfEntityDtos(added),
            deleted = DxfEntityDtos(deleted),
            changed = DxfEntityDtos(changed),
            changedBefore = DxfEntityDtos(changedBefore),
            truncated = limit <= 0,
        };
    }

    /// <summary>
    /// Karmaşık çizgi tiplerinin şekil ve yazıları: şekiller çizgileriyle (desen birimi, ölçeği uygulanmış, döndürülmemiş;
    /// extent başlangıçtan en uzak noktası), yazılar yazı tipleriyle. Şekli bulunamayan öğe gönderilmez (boşluk kalır).
    /// </summary>
    private Dictionary<string, object[]> LinetypeShapeDtos(DxfDrawing c)
    {
        var result = new Dictionary<string, object[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, shapes) in c.LinetypeShapes)
        {
            var items = new List<object>();
            foreach (var e in shapes)
            {
                double[][]? strokes = null;
                var extent = 0.0;
                if (e.Shape is { } number && e.File is { } file)
                {
                    if (fonts.Shape(file, number) is not { } glyph)
                    {
                        continue;
                    }

                    strokes = glyph.Strokes.Select(k => k.Select(x => Math.Round(x * e.Scale, 6)).ToArray()).ToArray();
                    for (var i = 0; i < strokes.Length; i++)
                    {
                        for (var j = 0; j + 1 < strokes[i].Length; j += 2)
                        {
                            extent = Math.Max(
                                extent,
                                Math.Sqrt(strokes[i][j] * strokes[i][j] + strokes[i][j + 1] * strokes[i][j + 1])
                            );
                        }
                    }
                }
                else if (e.Text is { } text)
                {
                    // Yazının genişliği bilinmez: kabaca harf başına yüksekliğin bir katı.
                    extent = e.Height * (text.Length + 1) * e.WidthFactor;
                }
                else
                {
                    continue;
                }

                items.Add(
                    new
                    {
                        element = e.Element,
                        x = e.X == 0 ? (double?)null : e.X,
                        y = e.Y == 0 ? (double?)null : e.Y,
                        rotation = e.Rotation == 0 ? (double?)null : e.Rotation,
                        absolute = e.Absolute ? true : (bool?)null,
                        strokes,
                        extent = Math.Round(extent, 6),
                        text = e.Text,
                        height = e.Text is null ? (double?)null : e.Height,
                        widthFactor = e.Text is null || e.WidthFactor == 1 ? (double?)null : e.WidthFactor,
                        font = e.Font,
                    }
                );
            }
            if (items.Count > 0)
            {
                result[name] = [.. items];
            }
        }
        return result;
    }

    private static IEnumerable<object> DxfEntityDtos(IEnumerable<DxfEntity> entities) =>
        entities.Select(v => new
        {
            v.Type,
            v.Layer,
            v.Color,
            points = v.Points.Select(n => new[] { n.X, n.Y }),
            isClosed = v.IsClosed ? true : (bool?)null,
            v.Radius,
            v.StartAngle,
            v.EndAngle,
            v.Text,
            v.Height,
            v.Angle,
            v.Rings,
            v.Pattern,
            v.Attachment,
            v.Width,
            v.WidthFactor,
            v.Font,
            bold = v.Bold ? true : (bool?)null,
            italic = v.Italic ? true : (bool?)null,
            backward = v.Backward ? true : (bool?)null,
            v.Alignment,
            v.Linetype,
            v.LinetypeScale,
            v.Lineweight,
            v.Alpha,
            v.Widths,
            patternLines = v.PatternLines?.Select(l => new
            {
                l.Angle,
                @base = new[] { l.Base.X, l.Base.Y },
                offset = new[] { l.Offset.X, l.Offset.Y },
                l.Dashes,
            }),
            gradient = v.Gradient is { } g
                ? new
                {
                    name = g.Name,
                    color1 = g.Color1,
                    color2 = g.Color2,
                    angle = g.Angle == 0 ? (double?)null : g.Angle,
                    shift = g.Shift == 0 ? (double?)null : g.Shift,
                    tint = g.Color2 is null ? g.Tint : (double?)null,
                    mirrored = g.Mirrored ? true : (bool?)null,
                }
                : null,
            paragraphs = v.Paragraphs?.Select(p => new
            {
                p.Indent,
                p.Left,
                p.Right,
                p.Tabs,
                p.TabSize,
            }),
            spans = v.Spans?.Select(s => new
            {
                s.Start,
                s.Height,
                widthFactor = s.WidthFactor == 1 ? (double?)null : s.WidthFactor,
                s.Font,
                bold = s.Bold ? true : (bool?)null,
                italic = s.Italic ? true : (bool?)null,
                s.Color,
                underline = s.Underline ? true : (bool?)null,
                overline = s.Overline ? true : (bool?)null,
                strike = s.Strike ? true : (bool?)null,
                oblique = s.Oblique == 0 ? (double?)null : s.Oblique,
                tracking = s.Tracking == 1 ? (double?)null : s.Tracking,
                verticalAlign = s.VerticalAlign == 0 ? (int?)null : s.VerticalAlign,
                stack = s.Stack?.ToString(),
                split = s.Stack is null ? (int?)null : s.Split,
            }),
        });
}
