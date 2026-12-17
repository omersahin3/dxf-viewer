using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace DxfViewer.Api.Dxf;

/// <summary>
/// ACIS katı modelleyici verisi (REGION, 3DSOLID, BODY). AutoCAD 2013 ve sonrası bu veriyi DXF'in ACDSDATA bölümünde,
/// nesnenin tanıtıcısıyla ve ikili SAB biçiminde ("ASM BinaryFile4", "ACIS BinaryFile") saklar; 2000–2010 sürümleri
/// (AC1015–AC1024) ise kaydın içinde, 1 ve 3 kodlu satırlarda şifreli SAT metni olarak (<see cref="SatText"/>). İki
/// biçimin kayıt yapısı aynıdır: ikisi de aynı kayıtlara çevrilip kenarları çıkarılır. Yalnızca kenarlar okunur:
/// AutoCAD'in 2B tel kafes görünümü de bölgeleri ve katıları kenarlarıyla çizer.
/// </summary>
/// <remarks>
/// SAB: 15 baytlık imza, dört 32 bitlik tamsayı (sürüm, kayıt ve varlık sayısı, bayraklar), üç dizgi (ürün, sürüm,
/// tarih) ve üç sayı (birim, toleranslar); ardından 0x11 ile biten kayıtlar. Her değerin önünde türünü belirten bir
/// bayt vardır. Kaydın adı baştaki 0x0E (alt tür) ve 0x0D (tür) dizgileridir (ör. "ellipse-curve"); işaretçiler kayıt
/// sırasıdır (0: ilk kayıt). Veri "End-of-ASM-data" adıyla biter. Kenar (edge) iki köşeyi (vertex → point) ve bir eğriyi gösterir; gövdenin (body) dönüşümü
/// (transform) satır vektörü düzenindedir: p' = ölçek × (p · R) + öteleme.
/// </remarks>
public static class DxfAcis
{
    private static ReadOnlySpan<byte> AsmSignature => "ASM BinaryFile4"u8;
    private static ReadOnlySpan<byte> AcisSignature => "ACIS BinaryFile"u8;
    private const int HeaderLength = 31;

    private readonly record struct Vector3(double X, double Y, double Z);

    private sealed class Record
    {
        public string Name { get; set; } = "";
        public List<int> Pointers { get; } = [];
        public List<double> Doubles { get; } = [];
        public List<bool> Bools { get; } = [];
        public List<Vector3> Positions { get; } = []; // 0x13: konum
        public List<Vector3> Vectors { get; } = []; // 0x14: yön (dönüşümde satırlar ve öteleme)
    }

    /// <summary>
    /// Kenarlar, nesnenin sahibinin koordinat sisteminde (model alanı ya da blok) ve üstten görünüşte (Z atılır).
    /// Doğru kenarlar iki noktadır; elips ve çember kenarlar yay olarak parçalanır, uçları köşelere oturtulur (köşeler
    /// eğriden biraz sapabilir). Diğer eğriler (spline vb.) uçları arasında doğruyla yaklaşıklanır. Okunamazsa null.
    /// </summary>
    public static List<Point[]>? Edges(ReadOnlySpan<byte> data) => Read(data) is { } records ? Edges(records) : null;

    /// <summary><see cref="Edges(ReadOnlySpan{byte})"/> gibi, SAT metninden (<see cref="SatText"/> ile çözülmüş). Okunamazsa null.</summary>
    public static List<Point[]>? EdgesFromSat(string text) => ReadSat(text) is { } records ? Edges(records) : null;

    private static List<Point[]> Edges(List<Record> records)
    {
        Record? At(int p) => p >= 0 && p < records.Count ? records[p] : null;

        var transform = records
            .Find(r => r.Name == "body")
            ?.Pointers.Select(At)
            .FirstOrDefault(r => r?.Name == "transform");
        Vector3 r0 = new(1, 0, 0),
            r1 = new(0, 1, 0),
            r2 = new(0, 0, 1),
            move = default;
        var scale = 1.0;
        if (transform is { Vectors.Count: >= 4 })
        {
            (r0, r1, r2, move) = (
                transform.Vectors[0],
                transform.Vectors[1],
                transform.Vectors[2],
                transform.Vectors[3]
            );
            if (transform.Doubles.Count > 0 && transform.Doubles[0] != 0)
            {
                scale = transform.Doubles[0];
            }
        }
        Point Apply(Vector3 p) =>
            new(
                scale * (p.X * r0.X + p.Y * r1.X + p.Z * r2.X) + move.X,
                scale * (p.X * r0.Y + p.Y * r1.Y + p.Z * r2.Y) + move.Y
            );
        Point Direction(Vector3 v) =>
            new(scale * (v.X * r0.X + v.Y * r1.X + v.Z * r2.X), scale * (v.X * r0.Y + v.Y * r1.Y + v.Z * r2.Y));
        Vector3? Corner(Record? vertex) =>
            vertex?.Pointers.Select(At).FirstOrDefault(r => r?.Name == "point") is { Positions.Count: > 0 } point
                ? point.Positions[0]
                : null;

        var edges = new List<Point[]>();
        foreach (var edge in records)
        {
            if (edge.Name != "edge")
            {
                continue;
            }

            var linked = edge.Pointers.Select(At).ToList();
            var vertices = linked.Where(r => r?.Name == "vertex").ToList();
            var curve = linked.FirstOrDefault(r => r is not null && r.Name.EndsWith("curve", StringComparison.Ordinal));
            if (
                vertices.Count < 2
                || curve is null
                || Corner(vertices[0]) is not { } a
                || Corner(vertices[1]) is not { } b
            )
            {
                continue;
            }

            var (start, end) = (Apply(a), Apply(b));

            if (
                curve.Name == "ellipse-curve"
                && curve is { Positions.Count: >= 1, Vectors.Count: >= 2, Doubles.Count: >= 1 }
            )
            {
                var reversed = edge.Bools.Count > 0 && edge.Bools[0];
                var (normal, major) = (curve.Vectors[0], curve.Vectors[1]);
                var length = Math.Sqrt(normal.X * normal.X + normal.Y * normal.Y + normal.Z * normal.Z);
                // Elips: merkez + büyük eksen·cos t + (normal × büyük eksen)·oran·sin t.
                var ratio = length > 0 ? curve.Doubles[0] / length : 0;
                var minor = new Vector3(
                    (normal.Y * major.Z - normal.Z * major.Y) * ratio,
                    (normal.Z * major.X - normal.X * major.Z) * ratio,
                    (normal.X * major.Y - normal.Y * major.X) * ratio
                );
                double t1,
                    t2;
                if (edge.Doubles.Count >= 2)
                {
                    // Kenar parametresi eğrininkidir; kenar eğriye ters yöndeyse (0x0A) parametreleri eksi işaretlidir.
                    (t1, t2) = reversed ? (-edge.Doubles[0], -edge.Doubles[1]) : (edge.Doubles[0], edge.Doubles[1]);
                }
                else
                {
                    // Eski SAT'ta kenarda parametre yok: köşelerin elips üzerindeki açıları; kenar eğrinin yönünde
                    // (tersse karşı yönde) başlangıçtan bitişe gider, iki köşe aynıysa tam elipstir.
                    var center = curve.Positions[0];
                    (t1, t2) = (Angle(a, center, major, minor), Angle(b, center, major, minor));
                    var sweepAbs = ((reversed ? t1 - t2 : t2 - t1) % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI);
                    if (sweepAbs < 1e-9)
                    {
                        sweepAbs = 2 * Math.PI;
                    }

                    t2 = t1 + (reversed ? -sweepAbs : sweepAbs);
                }
                var sweep = t2 - t1;
                if (Math.Abs(sweep) > 1e-9 && Math.Abs(sweep) <= 2 * Math.PI + 1e-6 && length > 0)
                {
                    var points = new List<Point>();
                    DxfGeometry.AddArc(
                        points,
                        Apply(curve.Positions[0]),
                        Direction(major),
                        Direction(minor),
                        t1,
                        sweep
                    );
                    points[0] = start;
                    points[^1] = end;
                    edges.Add(points.ToArray());
                    continue;
                }
            }
            if (start != end)
            {
                edges.Add([start, end]);
            }
        }
        return edges;
    }

    /// <summary>Noktanın elips üzerindeki açısı (parametresi): büyük ve küçük eksenlere izdüşümlerinden.</summary>
    private static double Angle(Vector3 p, Vector3 center, Vector3 major, Vector3 minor)
    {
        var (dx, dy, dz) = (p.X - center.X, p.Y - center.Y, p.Z - center.Z);
        var m2 = major.X * major.X + major.Y * major.Y + major.Z * major.Z;
        var n2 = minor.X * minor.X + minor.Y * minor.Y + minor.Z * minor.Z;
        if (m2 == 0 || n2 == 0)
        {
            return 0;
        }

        return Math.Atan2(
            (dx * minor.X + dy * minor.Y + dz * minor.Z) / n2,
            (dx * major.X + dy * major.Y + dz * major.Z) / m2
        );
    }

    // ---------------- SAT metni (2013 öncesi DXF) ----------------

    /// <summary>
    /// Kaydın içindeki SAT metni: 1 kodu yeni bir satır, 3 kodu önceki satırın devamıdır. DXF'te metin şifrelidir: boşluk
    /// dışındaki her karakter 159 − kod olarak yazılır, sonra DXF'in denetim karakteri kaçışı uygulanır ("^ " = "^",
    /// "^J" = 10). Satırlar sayıyla başlıyorsa (şifresiz yazan programlar) çözülmez. Metin yoksa null.
    /// </summary>
    public static string? SatText(IEnumerable<(int Code, string Value)> lines)
    {
        var parts = lines.Where(l => l.Code is 1 or 3).ToList();
        if (parts.Count == 0)
        {
            return null;
        }

        var first = parts[0].Value.TrimStart();
        var plain = first.Length > 0 && char.IsAsciiDigit(first[0]);
        var sb = new StringBuilder();
        for (var k = 0; k < parts.Count; k++)
        {
            if (parts[k].Code == 1 && k > 0)
            {
                sb.Append('\n');
            }

            var s = parts[k].Value;
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                if (c == '^' && i + 1 < s.Length)
                {
                    var next = s[++i];
                    c = next == ' ' ? '^' : (char)(next - 64);
                }
                sb.Append(plain || c == ' ' ? c : (char)(159 - c));
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// SAT metninin kayıtları, SAB okuyucusununkiyle aynı yapıda. Üç başlık satırından (sürüm ve sayılar; ürün; birim ve
    /// toleranslar) sonra her kayıt adla başlar, alanları boşlukla ayrılır ve "#" ile biter; "$n" işaretçi (n. kayıt),
    /// "@n metin" n karakterlik dizgidir, "{ … }" alt türdür. Konum ve yönler ardışık üç sayıdır: sayısal alanlar kayıt
    /// türüne göre yerleştirilir (nokta konumu; elipsin merkezi, normali, büyük ekseni ve oranı; dönüşümün satırları,
    /// ötelemesi ve ölçeği; kenarın parametreleri). ACIS 7 ve sonrasında her kaydın öznitelik işaretçisinden sonra bir
    /// kimlik sayısı vardır; gövde (body) kaydına bakılarak atlanır. Veri "End-of-…" kaydıyla ya da metnin sonunda biter.
    /// </summary>
    private static List<Record>? ReadSat(string text)
    {
        var lines = text.Split('\n');
        if (lines.Length < 4)
        {
            return null;
        }

        var header = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (
            header.Length < 1
            || !int.TryParse(header[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var version)
        )
        {
            return null;
        }

        var raw = new List<List<string>>();
        var body = string.Join('\n', lines.Skip(3));
        var tokens = new List<string>();
        for (var i = 0; i < body.Length; )
        {
            var c = body[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }
            if (c == '#')
            {
                if (tokens.Count > 0)
                {
                    raw.Add(tokens);
                }

                tokens = [];
                i++;
                continue;
            }
            if (c == '@')
            {
                // "@7 unknown": uzunluklu dizgi (boşluk içerebilir).
                var j = i + 1;
                while (j < body.Length && char.IsAsciiDigit(body[j]))
                {
                    j++;
                }

                if (j > i + 1 && int.TryParse(body.AsSpan(i + 1, j - i - 1), out var n) && j < body.Length)
                {
                    var start = j + 1;
                    tokens.Add(string.Concat("@", body.AsSpan(start, Math.Clamp(n, 0, body.Length - start))));
                    i = Math.Min(body.Length, start + n);
                    continue;
                }
            }
            var end = i;
            while (end < body.Length && !char.IsWhiteSpace(body[end]) && body[end] != '#')
            {
                end++;
            }

            var token = body[i..end];
            i = end;
            // Bitiş kaydı "#" olmadan gelir.
            if (tokens.Count == 0 && token.StartsWith("End-of-", StringComparison.Ordinal))
            {
                break;
            }

            tokens.Add(token);
        }
        if (raw.Count == 0)
        {
            return null;
        }

        // Bazı dosyalarda kayıtların önünde sıra numarası ("-3") yazılır.
        foreach (var r in raw)
        {
            if (
                r.Count > 1
                && r[0].Length > 1
                && r[0][0] == '-'
                && r[0].AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0
            )
            {
                r.RemoveAt(0);
            }
        }

        // Kimlik sayısı: gövde kaydında öznitelik işaretçisinden sonra işaretçi değil sayı geliyorsa (yoksa sürüme göre).
        var bodyRecord = raw.FirstOrDefault(r => r[0] == "body");
        var hasId = bodyRecord is { Count: >= 3 }
            ? bodyRecord[1].StartsWith('$') && !bodyRecord[2].StartsWith('$')
            : version >= 700;

        var records = new List<Record>(raw.Count);
        foreach (var r in raw)
        {
            var record = new Record { Name = r[0] };
            var numbers = new List<double>();
            var skipId = hasId;
            for (var k = 1; k < r.Count; k++)
            {
                var t = r[k];
                if (t.StartsWith('$'))
                {
                    if (int.TryParse(t.AsSpan(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var p))
                    {
                        record.Pointers.Add(p);
                    }

                    continue;
                }
                if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                {
                    if (skipId && k == 2)
                    {
                        skipId = false;
                        continue;
                    }
                    numbers.Add(v);
                    continue;
                }
                if (t is "reversed")
                {
                    record.Bools.Add(true);
                }
                else if (t is "forward")
                {
                    record.Bools.Add(false);
                }
            }
            Vector3 V(int at) => new(numbers[at], numbers[at + 1], numbers[at + 2]);
            switch (record.Name)
            {
                case "point" when numbers.Count >= 3:
                    record.Positions.Add(V(0));
                    break;
                case "ellipse-curve" when numbers.Count >= 10:
                    record.Positions.Add(V(0));
                    record.Vectors.Add(V(3));
                    record.Vectors.Add(V(6));
                    record.Doubles.Add(numbers[9]);
                    break;
                case "transform" when numbers.Count >= 13:
                    record.Vectors.AddRange([V(0), V(3), V(6), V(9)]);
                    record.Doubles.Add(numbers[12]);
                    break;
                case "edge":
                    // Başlangıç ve bitiş parametreleri (ACIS 6 öncesinde yazılmaz).
                    if (numbers.Count >= 2)
                    {
                        record.Doubles.AddRange([numbers[0], numbers[1]]);
                    }

                    break;
            }
            records.Add(record);
        }
        return records;
    }

    /// <summary>Kayıtlar; imza ya da bir değer tanınmazsa ya da veri bitiş kaydından ("End-of-…") önce biterse null.</summary>
    private static List<Record>? Read(ReadOnlySpan<byte> data)
    {
        if (
            data.Length < HeaderLength
            || !(data[..15].SequenceEqual(AsmSignature) || data[..15].SequenceEqual(AcisSignature))
        )
        {
            return null;
        }

        var i = HeaderLength;
        // Başlık: ürün, ACIS sürümü ve tarih dizgileri; birim (mm), mutlak ve açısal tolerans.
        var record = new Record();
        for (var k = 0; k < 6; k++)
        {
            if (!Value(data, ref i, record, out _))
            {
                return null;
            }
        }

        var records = new List<Record>();
        record = new Record();
        var named = false;
        var depth = 0;
        while (i < data.Length)
        {
            var tag = data[i];
            if (!Value(data, ref i, record, out var text))
            {
                return null;
            }

            switch (tag)
            {
                case 0x0D or 0x0E when !named && depth == 0:
                    record.Name = record.Name.Length == 0 ? text! : record.Name + "-" + text;
                    named = tag == 0x0D;
                    // Bitiş kaydı ("End-of-ASM-data") kayıt sonu (0x11) olmadan verinin sonudur.
                    if (named && record.Name.StartsWith("End-of-", StringComparison.Ordinal))
                    {
                        return records;
                    }

                    break;
                case 0x0F:
                    depth++;
                    break;
                case 0x10:
                    depth--;
                    break;
                case 0x11:
                    records.Add(record);
                    (record, named, depth) = (new Record(), false, 0);
                    break;
            }
        }
        return null;
    }

    /// <summary>Bir değeri okur ve kaydın listelerine ekler; dizgiler <paramref name="text"/>'e yazılır.</summary>
    private static bool Value(ReadOnlySpan<byte> data, ref int i, Record record, out string? text)
    {
        text = null;
        if (i >= data.Length)
        {
            return false;
        }

        var tag = data[i++];
        switch (tag)
        {
            case 0x04 or 0x15: // tamsayı, sıralama değeri
                if (i + 4 > data.Length)
                {
                    return false;
                }

                i += 4;
                return true;
            case 0x06 or 0x17: // sayı
                if (i + 8 > data.Length)
                {
                    return false;
                }

                record.Doubles.Add(BinaryPrimitives.ReadDoubleLittleEndian(data[i..]));
                i += 8;
                return true;
            case 0x07 or 0x0D or 0x0E: // 1 bayt uzunluklu dizgi, tür adı, alt tür adı
            {
                if (i >= data.Length)
                {
                    return false;
                }

                var n = data[i++];
                if (i + n > data.Length)
                {
                    return false;
                }

                text = System.Text.Encoding.Latin1.GetString(data.Slice(i, n));
                i += n;
                return true;
            }
            case 0x08 or 0x12: // 2 ve 4 bayt uzunluklu dizgiler
            {
                var size = tag == 0x08 ? 2 : 4;
                if (i + size > data.Length)
                {
                    return false;
                }

                var n =
                    size == 2
                        ? BinaryPrimitives.ReadUInt16LittleEndian(data[i..])
                        : BinaryPrimitives.ReadInt32LittleEndian(data[i..]);
                i += size;
                if (n < 0 || i + n > data.Length)
                {
                    return false;
                }

                text = System.Text.Encoding.Latin1.GetString(data.Slice(i, n));
                i += n;
                return true;
            }
            case 0x0A or 0x0B: // doğru, yanlış (ör. kenar yönü: 0x0A ters)
                record.Bools.Add(tag == 0x0A);
                return true;
            case 0x0C: // işaretçi
                if (i + 4 > data.Length)
                {
                    return false;
                }

                record.Pointers.Add(BinaryPrimitives.ReadInt32LittleEndian(data[i..]));
                i += 4;
                return true;
            case 0x13 or 0x14: // konum, yön
            {
                if (i + 24 > data.Length)
                {
                    return false;
                }

                var v = new Vector3(
                    BinaryPrimitives.ReadDoubleLittleEndian(data[i..]),
                    BinaryPrimitives.ReadDoubleLittleEndian(data[(i + 8)..]),
                    BinaryPrimitives.ReadDoubleLittleEndian(data[(i + 16)..])
                );
                (tag == 0x13 ? record.Positions : record.Vectors).Add(v);
                i += 24;
                return true;
            }
            case 0x0F or 0x10 or 0x11: // alt tür başı ve sonu, kayıt sonu
                return true;
            default:
                return false;
        }
    }
}
