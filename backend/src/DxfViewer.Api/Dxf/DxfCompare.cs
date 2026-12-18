namespace DxfViewer.Api.Dxf;

public enum DxfChangeKind
{
    Added,
    Deleted,
    Changed,
}

/// <summary>
/// Sürümler arasında değişen bir model alanı nesnesi. <see cref="Before"/> eski, <see cref="After"/> yeni çizimdeki
/// nesnedir (eklenende yalnızca After, silinende yalnızca Before). <see cref="BeforeEntities"/> ve
/// <see cref="AfterEntities"/> gösterilecek varlıkların çizimlerdeki sırasıdır: eklenen ve silinende nesnenin tüm
/// varlıkları, değişende yalnızca farklı olanlar (8 000 varlıklı bir bloğun içinde 9 çizgi değiştiyse o 9 çizgi).
/// Kutu bu varlıkları kapsar. Desteklenmeyen türlerin (ör. MULTILEADER) ya da yalnızca çizilmeyen özelliği (çizgi tipi,
/// blok adı) değişen nesnelerin gösterilecek geometrisi yoktur; değişiklikleri yalnızca sayılır.
/// </summary>
public sealed record DxfChange(
    DxfChangeKind Kind,
    string Type,
    DxfObject? Before,
    DxfObject? After,
    IReadOnlyList<int> BeforeEntities,
    IReadOnlyList<int> AfterEntities,
    bool HasGeometry,
    Point Min,
    Point Max
);

/// <summary>Birbirine yakın değişikliklerin toplandığı alan; görüntüleyici bu alanlar arasında gezinir.</summary>
public sealed record DxfChangeArea(
    double MinX,
    double MinY,
    double MaxX,
    double MaxY,
    int Added,
    int Deleted,
    int Changed
);

/// <param name="Tolerance">Bu kadar (çizim birimi) kayan koordinatlar aynı sayıldı: çizim boyutunun milyonda biri.</param>
public sealed record DxfComparison(
    IReadOnlyList<DxfChange> Changes,
    int Unchanged,
    IReadOnlyList<DxfChangeArea> Areas,
    IReadOnlyList<string> Warnings,
    double Tolerance
)
{
    public int Count(DxfChangeKind kind) => Changes.Count(c => c.Kind == kind);
}

/// <summary>
/// İki çizim sürümünü model alanı nesneleri düzeyinde karşılaştırır. AutoCAD her nesneye kalıcı bir tanıtıcı (handle)
/// verir ve dosya yeniden kaydedilse de korur; nesneler önce tanıtıcıyla eşleştirilir, aynı tanıtıcıda imza farklıysa
/// nesnenin varlıkları tek tek karşılaştırılır. İmza, kaydın içerik özeti ile nesnenin açılmış geometrisinin (blok
/// içeriği dahil) özetidir. Tanıtıcısı eşleşmeyen ama imzası birebir aynı nesneler (yeniden oluşturulmuş dosya,
/// tanıtıcısız eski DXF) aynı sayılır; varlıklarının en az yarısı aynı türden silinmiş bir nesneyle ortak olanlar
/// (kopyalanıp düzenlenmiş, yeniden çizilmiş) değişen sayılır.
/// <para>
/// CAD programları bloğu yeniden kaydederken koordinatlarda 0,0001 mm mertebesinde kayma üretebilir; çizim boyutunun
/// milyonda birinden (60 m'lik çizimde 0,06 mm) küçük kaymalar değişiklik sayılmaz.
/// </para>
/// </summary>
public static class DxfCompare
{
    public static DxfComparison Compare(DxfDrawing before, DxfDrawing after)
    {
        var b1 = before.Bounds();
        var b2 = after.Bounds();
        var extent = new[] { b1, b2 }
            .Where(b => b is not null)
            .Select(b => Math.Max(b!.Value.Max.X - b.Value.Min.X, b.Value.Max.Y - b.Value.Min.Y))
            .DefaultIfEmpty(0)
            .Max();
        var tolerance = Math.Max(extent * 1e-6, 1e-9);

        var oldSignatures = Signatures(before);
        var newSignatures = Signatures(after);
        var changes = new List<DxfChange>();
        var unchanged = 0;

        var byHandle = new Dictionary<ulong, int>();
        for (var i = 0; i < before.Objects.Count; i++)
        {
            if (before.Objects[i].Handle != 0)
            {
                byHandle.TryAdd(before.Objects[i].Handle, i);
            }
        }

        var matched = new bool[before.Objects.Count];
        var unmatchedNew = new List<int>();
        for (var j = 0; j < after.Objects.Count; j++)
        {
            var o = after.Objects[j];
            if (o.Handle != 0 && byHandle.TryGetValue(o.Handle, out var i) && !matched[i])
            {
                matched[i] = true;
                if (oldSignatures[i] != newSignatures[j] && Changed(before, i, after, j, tolerance) is { } change)
                {
                    changes.Add(change);
                }
                else
                {
                    unchanged++;
                }
            }
            else
            {
                unmatchedNew.Add(j);
            }
        }

        // Tanıtıcısı tutmayan ama içeriği aynı nesneler aynı sayılır.
        var oldBySignature = new Dictionary<ulong, Stack<int>>();
        for (var i = before.Objects.Count - 1; i >= 0; i--)
        {
            if (matched[i])
            {
                continue;
            }

            if (!oldBySignature.TryGetValue(oldSignatures[i], out var stack))
            {
                oldBySignature[oldSignatures[i]] = stack = new Stack<int>();
            }

            stack.Push(i);
        }
        var stillNew = new List<int>();
        foreach (var j in unmatchedNew)
        {
            if (oldBySignature.TryGetValue(newSignatures[j], out var stack) && stack.TryPop(out var i))
            {
                matched[i] = true;
                unchanged++;
            }
            else
            {
                stillNew.Add(j);
            }
        }

        // Yeniden oluşturulan nesneler (kopyalanıp düzenlenen, silinip yeniden çizilen): yeni tanıtıcılıdır ama varlıklarının
        // en az yarısı aynı türden silinmiş bir nesneyle ortaktır. Eşleşen çift değişen sayılır, yalnızca farkı gösterilir.
        var owners = new Dictionary<ulong, List<int>>();
        for (var i = 0; i < before.Objects.Count; i++)
        {
            if (matched[i])
            {
                continue;
            }

            var o = before.Objects[i];
            for (var k = o.Start; k < o.Start + o.Count; k++)
            {
                var h = EntityHash(DxfHash.Seed, before.Entities[k]);
                if (!owners.TryGetValue(h, out var list))
                {
                    owners[h] = list = [];
                }

                if (list.Count == 0 || list[^1] != i)
                {
                    list.Add(i);
                }
            }
        }
        foreach (var j in stillNew)
        {
            var o = after.Objects[j];
            var votes = new Dictionary<int, int>();
            for (var k = o.Start; k < o.Start + o.Count; k++)
            {
                if (owners.TryGetValue(EntityHash(DxfHash.Seed, after.Entities[k]), out var list))
                {
                    foreach (var i in list)
                    {
                        if (!matched[i] && before.Objects[i].Type == o.Type)
                        {
                            votes[i] = votes.GetValueOrDefault(i) + 1;
                        }
                    }
                }
            }

            var best = votes.Count == 0 ? -1 : votes.MaxBy(v => v.Value).Key;
            if (best >= 0 && votes[best] * 2 >= Math.Max(o.Count, before.Objects[best].Count))
            {
                matched[best] = true;
                if (Changed(before, best, after, j, tolerance) is { } change)
                {
                    changes.Add(change);
                }
                else
                {
                    unchanged++;
                }
            }
            else
            {
                changes.Add(Create(DxfChangeKind.Added, null, null, [], after, o, Range(o)));
            }
        }
        for (var i = 0; i < before.Objects.Count; i++)
        {
            if (!matched[i])
            {
                changes.Add(
                    Create(DxfChangeKind.Deleted, before, before.Objects[i], Range(before.Objects[i]), null, null, [])
                );
            }
        }

        return new DxfComparison(
            changes,
            unchanged,
            Areas(changes),
            Warnings(before, after, b1, b2, unchanged),
            tolerance
        );
    }

    /// <summary>Nesne imzası: içerik özeti + açılmış varlıkların özeti.</summary>
    private static ulong[] Signatures(DxfDrawing c)
    {
        var result = new ulong[c.Objects.Count];
        for (var i = 0; i < result.Length; i++)
        {
            var o = c.Objects[i];
            var h = DxfHash.Add(DxfHash.Seed, o.ContentHash);
            for (var k = o.Start; k < o.Start + o.Count; k++)
            {
                h = EntityHash(h, c.Entities[k]);
            }

            result[i] = h;
        }
        return result;
    }

    private static ulong EntityHash(ulong h, DxfEntity v)
    {
        h = DxfHash.Add(h, v.Type);
        h = DxfHash.Add(h, v.Layer);
        h = DxfHash.Add(h, (ulong)(v.Color ?? -1));
        h = DxfHash.Add(h, v.IsClosed ? 1UL : 0UL);
        foreach (var n in v.Points)
        {
            h = DxfHash.Add(DxfHash.Add(h, n.X), n.Y);
        }

        h = Optional(
            Optional(
                Optional(
                    Optional(Optional(Optional(Optional(h, v.Radius), v.StartAngle), v.EndAngle), v.Height),
                    v.Angle
                ),
                v.Width
            ),
            v.WidthFactor
        );
        h = DxfHash.Add(
            DxfHash.Add(DxfHash.Add(h, v.Font), (ulong)((v.Bold ? 1 : 0) | (v.Italic ? 2 : 0) | (v.Backward ? 4 : 0))),
            v.Alignment
        );
        h = DxfHash.Add(h, v.Text);
        h = DxfHash.Add(h, v.Pattern);
        h = DxfHash.Add(h, (ulong)(v.Attachment ?? 0));
        if (v.Rings is { } rings)
        {
            foreach (var r in rings)
            {
                h = DxfHash.Add(h, (ulong)r);
            }
        }

        if (v.Paragraphs is { } paragraphs)
        {
            foreach (var p in paragraphs)
            {
                h = DxfHash.Add(DxfHash.Add(DxfHash.Add(DxfHash.Add(h, p.Indent), p.Left), p.Right), p.TabSize);
                h = DxfHash.Add(h, (ulong)p.Tabs.Count);
                foreach (var t in p.Tabs)
                {
                    h = DxfHash.Add(h, t);
                }
            }
        }

        h = Optional(DxfHash.Add(h, v.Linetype), v.LinetypeScale);
        h = DxfHash.Add(DxfHash.Add(h, (ulong)(v.Lineweight ?? -1)), (ulong)(v.Alpha ?? -1));
        if (v.Widths is { } widths)
        {
            h = DxfHash.Add(h, (ulong)widths.Count);
            foreach (var w in widths)
            {
                h = DxfHash.Add(h, w);
            }
        }
        if (v.PatternLines is { } lines)
        {
            foreach (var l in lines)
            {
                h = DxfHash.Add(
                    DxfHash.Add(DxfHash.Add(DxfHash.Add(DxfHash.Add(h, l.Angle), l.Base.X), l.Base.Y), l.Offset.X),
                    l.Offset.Y
                );
                foreach (var x in l.Dashes)
                {
                    h = DxfHash.Add(h, x);
                }
            }
        }

        if (v.Gradient is { } g)
        {
            h = DxfHash.Add(DxfHash.Add(DxfHash.Add(h, g.Name), (ulong)g.Color1), (ulong)(g.Color2 ?? -1));
            h = DxfHash.Add(DxfHash.Add(DxfHash.Add(DxfHash.Add(h, g.Angle), g.Shift), g.Tint), g.Mirrored ? 1UL : 0UL);
        }
        if (v.Spans is { } spans)
        {
            foreach (var s in spans)
            {
                h = DxfHash.Add(
                    DxfHash.Add(
                        DxfHash.Add(DxfHash.Add(DxfHash.Add(h, (ulong)s.Start), s.Height), s.WidthFactor),
                        s.Oblique
                    ),
                    s.Tracking
                );
                h = DxfHash.Add(
                    DxfHash.Add(DxfHash.Add(h, s.Font), (ulong)(s.Color ?? -1)),
                    (ulong)(s.Stack ?? '\0') << 32 | (uint)s.Split
                );
                h = DxfHash.Add(
                    h,
                    (ulong)(
                        (s.Bold ? 1 : 0)
                        | (s.Italic ? 2 : 0)
                        | (s.Underline ? 4 : 0)
                        | (s.Overline ? 8 : 0)
                        | (s.Strike ? 16 : 0)
                        | s.VerticalAlign << 5
                    )
                );
            }
        }

        return h;
    }

    private static ulong Optional(ulong h, double? value) =>
        value is { } d ? DxfHash.Add(h, d) : DxfHash.Add(h, ulong.MaxValue);

    private static int[] Range(DxfObject o) => Enumerable.Range(o.Start, o.Count).ToArray();

    /// <summary>
    /// Aynı tanıtıcılı, imzası farklı nesne. Varlıklarından birbirinde (tolerans içinde) karşılığı olmayanlar gösterilir.
    /// Hiçbiri kalmadıysa ve kaydın içeriği de aynıysa fark yalnızca koordinat kaymasıdır: değişiklik değildir (null).
    /// </summary>
    private static DxfChange? Changed(DxfDrawing before, int i, DxfDrawing after, int j, double tolerance)
    {
        var (o1, o2) = (before.Objects[i], after.Objects[j]);
        var (e1, e2) = Differing(before, o1, after, o2, tolerance);
        if (e1.Count == 0 && e2.Count == 0 && o1.ContentHash == o2.ContentHash)
        {
            return null;
        }

        return Create(DxfChangeKind.Changed, before, o1, e1, after, o2, e2);
    }

    private static DxfChange Create(
        DxfChangeKind kind,
        DxfDrawing? before,
        DxfObject? o1,
        IReadOnlyList<int> e1,
        DxfDrawing? after,
        DxfObject? o2,
        IReadOnlyList<int> e2
    )
    {
        double minX = double.MaxValue,
            minY = double.MaxValue,
            maxX = double.MinValue,
            maxY = double.MinValue;
        var found = false;
        foreach (var (c, list) in new[] { (before, e1), (after, e2) })
        {
            if (c is null)
            {
                continue;
            }

            foreach (var k in list)
            {
                var v = c.Entities[k];
                if (v.Points.Count == 0)
                {
                    continue;
                }

                var (a, b) = DxfView.Box(v);
                minX = Math.Min(minX, a.X);
                minY = Math.Min(minY, a.Y);
                maxX = Math.Max(maxX, b.X);
                maxY = Math.Max(maxY, b.Y);
                found = true;
            }
        }
        return new DxfChange(
            kind,
            (o2 ?? o1)!.Value.Type,
            o1,
            o2,
            e1,
            e2,
            found,
            found ? new Point(minX, minY) : default,
            found ? new Point(maxX, maxY) : default
        );
    }

    /// <summary>
    /// Değişen nesnenin iki hâlinde birbirinde karşılığı olmayan varlıklar. Önce birebir aynı olanlar (özetle), sonra
    /// tolerans içinde kaymış olanlar eşleştirilir. Blok içeriği değiştiğinde bloğun yalnızca değişen kısmı kalır;
    /// taşınan ya da düzenlenen tek varlıklı nesnede iki hâl de farklıdır.
    /// </summary>
    private static (List<int> Before, List<int> After) Differing(
        DxfDrawing before,
        DxfObject o1,
        DxfDrawing after,
        DxfObject o2,
        double tolerance
    )
    {
        var remaining = new Dictionary<ulong, int>();
        for (var k = o1.Start; k < o1.Start + o1.Count; k++)
        {
            var h = EntityHash(DxfHash.Seed, before.Entities[k]);
            remaining[h] = remaining.GetValueOrDefault(h) + 1;
        }
        var onlyAfter = new List<int>();
        var matchedAfter = new Dictionary<ulong, int>();
        for (var k = o2.Start; k < o2.Start + o2.Count; k++)
        {
            var h = EntityHash(DxfHash.Seed, after.Entities[k]);
            if (remaining.GetValueOrDefault(h) > matchedAfter.GetValueOrDefault(h))
            {
                matchedAfter[h] = matchedAfter.GetValueOrDefault(h) + 1;
            }
            else
            {
                onlyAfter.Add(k);
            }
        }
        // Eski hâlde, yeni hâlde karşılığı kalmayan varlıklar (sırayla, eşleşen sayısı kadarı atlanarak).
        var onlyBefore = new List<int>();
        for (var k = o1.Start; k < o1.Start + o1.Count; k++)
        {
            var h = EntityHash(DxfHash.Seed, before.Entities[k]);
            if (matchedAfter.GetValueOrDefault(h) > 0)
            {
                matchedAfter[h]--;
            }
            else
            {
                onlyBefore.Add(k);
            }
        }
        return RemoveNearMatches(before, onlyBefore, after, onlyAfter, tolerance);
    }

    /// <summary>
    /// Tolerans içinde aynı olan varlık çiftlerini iki listeden de çıkarır. Adaylar tür, katman, nokta sayısı ve ilk
    /// noktanın tolerans boyutlu ızgaradaki hücresine (komşu hücreler dahil) göre aranır.
    /// </summary>
    private static (List<int> Before, List<int> After) RemoveNearMatches(
        DxfDrawing before,
        List<int> onlyBefore,
        DxfDrawing after,
        List<int> onlyAfter,
        double tolerance
    )
    {
        if (onlyBefore.Count == 0 || onlyAfter.Count == 0)
        {
            return (onlyBefore, onlyAfter);
        }

        (string, string, int, long, long) Key(DxfEntity v, long dx = 0, long dy = 0) =>
            (
                v.Type,
                v.Layer,
                v.Points.Count,
                (long)Math.Floor(v.Points[0].X / tolerance) + dx,
                (long)Math.Floor(v.Points[0].Y / tolerance) + dy
            );

        var candidates = new Dictionary<(string, string, int, long, long), List<int>>();
        for (var n = 0; n < onlyBefore.Count; n++)
        {
            var v = before.Entities[onlyBefore[n]];
            if (v.Points.Count == 0)
            {
                continue;
            }

            var key = Key(v);
            if (!candidates.TryGetValue(key, out var list))
            {
                candidates[key] = list = [];
            }

            list.Add(n);
        }

        var used = new bool[onlyBefore.Count];
        var keptAfter = new List<int>();
        foreach (var k in onlyAfter)
        {
            var v = after.Entities[k];
            var found = -1;
            for (var dx = -1; v.Points.Count > 0 && found < 0 && dx <= 1; dx++)
            {
                for (var dy = -1; found < 0 && dy <= 1; dy++)
                {
                    if (!candidates.TryGetValue(Key(v, dx, dy), out var list))
                    {
                        continue;
                    }

                    foreach (var n in list)
                    {
                        if (!used[n] && Near(before.Entities[onlyBefore[n]], v, tolerance))
                        {
                            found = n;
                            break;
                        }
                    }
                }
            }

            if (found >= 0)
            {
                used[found] = true;
            }
            else
            {
                keptAfter.Add(k);
            }
        }
        return (onlyBefore.Where((_, n) => !used[n]).ToList(), keptAfter);
    }

    private static bool Near(DxfEntity a, DxfEntity b, double tolerance)
    {
        if (
            a.Type != b.Type
            || a.Layer != b.Layer
            || a.Color != b.Color
            || a.IsClosed != b.IsClosed
            || a.Text != b.Text
            || a.Font != b.Font
            || a.Bold != b.Bold
            || a.Italic != b.Italic
            || a.Backward != b.Backward
            || a.Alignment != b.Alignment
            || a.Pattern != b.Pattern
            || a.Attachment != b.Attachment
            || a.Linetype != b.Linetype
            || !Close(a.LinetypeScale ?? 1, b.LinetypeScale ?? 1, 1e-6)
            || a.Lineweight != b.Lineweight
            || a.Alpha != b.Alpha
            || a.Points.Count != b.Points.Count
            || !(a.Rings ?? []).SequenceEqual(b.Rings ?? [])
        )
        {
            return false;
        }

        for (var i = 0; i < a.Points.Count; i++)
        {
            if (
                Math.Abs(a.Points[i].X - b.Points[i].X) > tolerance
                || Math.Abs(a.Points[i].Y - b.Points[i].Y) > tolerance
            )
            {
                return false;
            }
        }

        return Close(a.Radius, b.Radius, tolerance)
            && Close(a.Height, b.Height, tolerance)
            && Close(a.Width, b.Width, tolerance)
            && Close(a.WidthFactor ?? 1, b.WidthFactor ?? 1, 1e-6)
            && SameParagraphs(a.Paragraphs, b.Paragraphs, tolerance)
            && SameSpans(a.Spans, b.Spans, tolerance)
            && SameWidths(a.Widths, b.Widths, tolerance)
            && SamePatternLines(a.PatternLines, b.PatternLines, tolerance)
            && SameGradient(a.Gradient, b.Gradient)
            && Angle(a.StartAngle, b.StartAngle)
            && Angle(a.EndAngle, b.EndAngle)
            && Angle(a.Angle, b.Angle);
    }

    private static bool SameParagraphs(IReadOnlyList<DxfParagraph>? a, IReadOnlyList<DxfParagraph>? b, double tolerance)
    {
        if (a is null || b is null)
        {
            return a is null && b is null;
        }

        if (a.Count != b.Count)
        {
            return false;
        }

        for (var i = 0; i < a.Count; i++)
        {
            var (p, q) = (a[i], b[i]);
            if (
                !Close(p.Indent, q.Indent, tolerance)
                || !Close(p.Left, q.Left, tolerance)
                || !Close(p.Right, q.Right, tolerance)
                || !Close(p.TabSize, q.TabSize, tolerance)
                || p.Tabs.Count != q.Tabs.Count
                || p.Tabs.Zip(q.Tabs).Any(t => Math.Abs(t.First - t.Second) > tolerance)
            )
            {
                return false;
            }
        }
        return true;
    }

    private static bool SameSpans(IReadOnlyList<DxfTextSpan>? a, IReadOnlyList<DxfTextSpan>? b, double tolerance)
    {
        if (a is null || b is null)
        {
            return a is null && b is null;
        }

        if (a.Count != b.Count)
        {
            return false;
        }

        for (var i = 0; i < a.Count; i++)
        {
            if (!Close(a[i].Height, b[i].Height, tolerance) || a[i] != b[i] with { Height = a[i].Height })
            {
                return false;
            }
        }

        return true;
    }

    private static bool SameGradient(DxfGradient? a, DxfGradient? b) =>
        a is null || b is null
            ? a is null && b is null
            : a.Name == b.Name
                && a.Color1 == b.Color1
                && a.Color2 == b.Color2
                && a.Mirrored == b.Mirrored
                && Angle(a.Angle, b.Angle)
                && Close(a.Shift, b.Shift, 1e-6)
                && Close(a.Tint, b.Tint, 1e-6);

    private static bool SamePatternLines(
        IReadOnlyList<DxfHatchLine>? a,
        IReadOnlyList<DxfHatchLine>? b,
        double tolerance
    )
    {
        if (a is null || b is null)
        {
            return a is null && b is null;
        }

        if (a.Count != b.Count)
        {
            return false;
        }

        for (var i = 0; i < a.Count; i++)
        {
            DxfHatchLine x = a[i],
                y = b[i];
            if (
                !Angle(x.Angle, y.Angle)
                || Math.Abs(x.Base.X - y.Base.X) > tolerance
                || Math.Abs(x.Base.Y - y.Base.Y) > tolerance
                || Math.Abs(x.Offset.X - y.Offset.X) > tolerance
                || Math.Abs(x.Offset.Y - y.Offset.Y) > tolerance
                || !SameWidths(x.Dashes, y.Dashes, tolerance)
            )
            {
                return false;
            }
        }
        return true;
    }

    private static bool SameWidths(IReadOnlyList<double>? a, IReadOnlyList<double>? b, double tolerance)
    {
        if (a is null || b is null)
        {
            return a is null && b is null;
        }

        if (a.Count != b.Count)
        {
            return false;
        }

        for (var i = 0; i < a.Count; i++)
        {
            if (Math.Abs(a[i] - b[i]) > tolerance)
            {
                return false;
            }
        }

        return true;
    }

    private static bool Close(double? a, double? b, double tolerance) =>
        a is null ? b is null : b is not null && Math.Abs(a.Value - b.Value) <= tolerance;

    /// <summary>Açılar (derece) 360°'lik dönüşü hesaba katarak 0,0001° içinde mi.</summary>
    private static bool Angle(double? a, double? b) =>
        a is null ? b is null : b is not null && Math.Abs(((a.Value - b.Value) % 360 + 540) % 360 - 180) <= 1e-4;

    /// <summary>
    /// Değişiklikleri alanlara toplar: değişikliklerin kapsadığı alan 40 × 40 ızgaraya bölünür, değişiklik merkezleri
    /// hücrelere yerleşir ve komşu (çapraz dahil) dolu hücreler tek alan olur. Alanlar soldan sağa, yukarıdan aşağı sıralanır.
    /// </summary>
    private static List<DxfChangeArea> Areas(List<DxfChange> changes)
    {
        var geometric = changes.Where(c => c.HasGeometry).ToList();
        if (geometric.Count == 0)
        {
            return [];
        }

        double minX = geometric.Min(c => c.Min.X),
            minY = geometric.Min(c => c.Min.Y);
        double maxX = geometric.Max(c => c.Max.X),
            maxY = geometric.Max(c => c.Max.Y);
        var cell = Math.Max(maxX - minX, maxY - minY) / 40;
        if (cell <= 0)
        {
            cell = 1;
        }

        var cells = new Dictionary<(int X, int Y), List<DxfChange>>();
        foreach (var c in geometric)
        {
            var key = ((int)(((c.Min.X + c.Max.X) / 2 - minX) / cell), (int)(((c.Min.Y + c.Max.Y) / 2 - minY) / cell));
            if (!cells.TryGetValue(key, out var list))
            {
                cells[key] = list = [];
            }

            list.Add(c);
        }

        var areas = new List<DxfChangeArea>();
        var visited = new HashSet<(int, int)>();
        foreach (var first in cells.Keys)
        {
            if (!visited.Add(first))
            {
                continue;
            }

            var members = new List<DxfChange>();
            var queue = new Queue<(int X, int Y)>([first]);
            while (queue.TryDequeue(out var k))
            {
                members.AddRange(cells[k]);
                for (var dx = -1; dx <= 1; dx++)
                {
                    for (var dy = -1; dy <= 1; dy++)
                    {
                        var n = (k.X + dx, k.Y + dy);
                        if (cells.ContainsKey(n) && visited.Add(n))
                        {
                            queue.Enqueue(n);
                        }
                    }
                }
            }
            areas.Add(
                new DxfChangeArea(
                    members.Min(c => c.Min.X),
                    members.Min(c => c.Min.Y),
                    members.Max(c => c.Max.X),
                    members.Max(c => c.Max.Y),
                    members.Count(c => c.Kind == DxfChangeKind.Added),
                    members.Count(c => c.Kind == DxfChangeKind.Deleted),
                    members.Count(c => c.Kind == DxfChangeKind.Changed)
                )
            );
        }
        // Satır bandı (ızgaranın 4 hücresi) içinde soldan sağa.
        return areas.OrderByDescending(a => Math.Floor((a.MaxY - minY) / (cell * 4))).ThenBy(a => a.MinX).ToList();
    }

    /// <summary>EPYS-0019: koordinat sistemi ya da orijin farklıysa karşılaştırma güvenilir olmayabilir.</summary>
    private static List<string> Warnings(
        DxfDrawing before,
        DxfDrawing after,
        (Point Min, Point Max)? b1,
        (Point Min, Point Max)? b2,
        int unchanged
    )
    {
        var warnings = new List<string>();
        if (before.Unit != after.Unit)
        {
            warnings.Add(
                UiText.Of(
                    $"Çizim birimleri farklı ({UnitName(before.Unit)} / {UnitName(after.Unit)}); karşılaştırma güvenilir olmayabilir.",
                    $"The drawing units differ ({UnitName(before.Unit)} / {UnitName(after.Unit)}); the comparison may not be reliable."
                )
            );
        }

        if (
            b1 is { } x
            && b2 is { } y
            && (x.Max.X < y.Min.X || y.Max.X < x.Min.X || x.Max.Y < y.Min.Y || y.Max.Y < x.Min.Y)
        )
        {
            warnings.Add(
                UiText.Of(
                    "İki çizimin alanları örtüşmüyor: koordinat sistemi veya orijin farklı olabilir, karşılaştırma güvenilir olmayabilir.",
                    "The areas of the two drawings do not overlap: the coordinate system or origin may differ, so the comparison may not be reliable."
                )
            );
        }
        else
        {
            var larger = Math.Max(before.Objects.Count, after.Objects.Count);
            if (larger >= 50 && unchanged < larger * 0.1)
            {
                warnings.Add(
                    UiText.Of(
                        $"İki çizimin nesnelerinin yalnızca %{100.0 * unchanged / larger:0.#}'i eşleşti: çizimler birbirinin revizyonu "
                            + "olmayabilir ya da yeniden oluşturulmuş olabilir, karşılaştırma güvenilir olmayabilir. Birbirinden bağımsız "
                            + "çizimleri gözle karşılaştırmak için Disiplinler panelinden üst üste açın.",
                        $"Only {100.0 * unchanged / larger:0.#}% of the objects of the two drawings matched: the drawings may not be "
                            + "revisions of each other or may have been recreated, so the comparison may not be reliable. To compare "
                            + "unrelated drawings by eye, overlay them from the Disciplines panel."
                    )
                );
            }
        }
        return warnings;
    }

    private static string UnitName(int? unit) =>
        unit switch
        {
            4 => "mm",
            5 => "cm",
            6 => "m",
            null or 0 => UiText.Of("birimsiz", "unitless"),
            _ => UiText.Of($"kod {unit}", $"code {unit}"),
        };
}
