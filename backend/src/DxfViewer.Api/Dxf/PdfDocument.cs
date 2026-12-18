using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace DxfViewer.Api.Dxf;

/// <summary>PDF yapısı okunamadığında (bozuk, eksik ya da desteklenmeyen dosya); ileti kullanıcıya gösterilir.</summary>
public sealed class PdfException(string tr, string en, bool notPdf = false) : Exception
{
    public override string Message => UiText.Of(tr, en);

    /// <summary>Dosya hiç PDF değil (%PDF başlığı yok); diğer durumlarda PDF bozuk ya da desteklenmiyor.</summary>
    public bool NotPdf { get; } = notPdf;
}

/// <summary>
/// PDF'e gömülü dosya: adı, MIME türü, PDF/A-3 ilişkisi (AFRelationship: Source, Data…), beyan edilen boyutu ve
/// açıklaması. İçeriği <see cref="PdfDocument.OpenEmbeddedFile"/> ile açılır.
/// </summary>
public sealed record PdfEmbeddedFile(
    string Name,
    string? MimeType,
    string? Relationship,
    long? DeclaredSize,
    string? Description
)
{
    internal PdfStreamObject Data { get; init; } = null!;
}

/// <summary>
/// PDF dosyasının nesne yapısını okur: çapraz başvuru tablosu ya da akışı (artımlı kayıtlar dahil, /Prev zinciri),
/// sıkıştırılmış nesne akışları, katalog, XMP üst verisindeki PDF/A tanımlayıcısı ve gömülü dosyalar. Gömülü dosyalar
/// üç yerden toplanır: ad ağacı (/Names /EmbeddedFiles), PDF/A-3 ilişkili dosyaları (katalogda ve sayfalarda /AF) ve
/// dosya eki açıklamaları (/FileAttachment). Akış süzgeçlerinden FlateDecode (PNG tahmincisi dahil) desteklenir.
/// Yalnızca okunur; tam PDF/A (ISO 19005) uygunluk doğrulaması değildir (üretimde veraPDF gibi bir doğrulayıcı).
/// Dosya güvenilmeyen kaynaktan gelir: iç içe derinlik, ağaç büyüklüğü ve açılan veri boyutu sınırlanır.
/// </summary>
public sealed partial class PdfDocument
{
    private const int MaxDepth = 64;
    private const int MaxDecodedBytes = 256 << 20;
    private const int MaxTreeNodes = 200_000;

    private readonly Stream _stream;
    private readonly StreamSource _file;
    private readonly Dictionary<int, XrefEntry> _xref = [];
    private readonly Dictionary<int, object?> _objects = [];
    private readonly Dictionary<int, (byte[] Data, int First, int[] Offsets)> _objectStreams = [];
    private readonly HashSet<int> _resolving = [];
    private PdfDict _trailer = new();

    private readonly record struct XrefEntry(byte Type, long Field2, int Field3);

    /// <summary>Başlıktaki PDF sürümü (ör. "1.7").</summary>
    public string Version { get; private set; } = "";

    /// <summary>Dosya şifreli mi (/Encrypt): şifreli dosyanın içeriği okunamaz ve PDF/A olamaz.</summary>
    public bool IsEncrypted => _trailer.ContainsKey("Encrypt");

    private PdfDocument(Stream stream)
    {
        _stream = stream;
        _file = new StreamSource(stream);
    }

    /// <summary>Dosyayı açar ve çapraz başvuru yapısını okur; okunamazsa <see cref="PdfException"/>.</summary>
    public static PdfDocument Open(Stream stream)
    {
        if (!stream.CanSeek || !stream.CanRead)
        {
            throw new ArgumentException("PDF akışı okunabilir ve konumlanabilir olmalıdır.", nameof(stream));
        }

        var d = new PdfDocument(stream);
        d.ReadHeader();
        d.ReadXref();
        return d;
    }

    private void ReadHeader()
    {
        var head = new byte[1024];
        _stream.Position = 0;
        var n = _stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        var text = Encoding.Latin1.GetString(head, 0, n);
        var at = text.IndexOf("%PDF-", StringComparison.Ordinal);
        if (at < 0)
        {
            throw new PdfException(
                "Dosya geçerli bir PDF değil (%PDF başlığı yok).",
                "The file is not a valid PDF (no %PDF header).",
                notPdf: true
            );
        }

        Version = new string(text.Skip(at + 5).TakeWhile(c => char.IsAsciiDigit(c) || c == '.').ToArray());
    }

    // ---------------- Çapraz başvuru ----------------

    private void ReadXref()
    {
        var visited = new HashSet<long>();
        long? next = FindStartXref();
        var first = true;
        while (next is long offset)
        {
            if (offset < 0 || offset >= _file.Length || !visited.Add(offset) || visited.Count > 1000)
            {
                throw new PdfException(
                    "Çapraz başvuru tablosunun konumu geçersiz.",
                    "The position of the cross-reference table is invalid."
                );
            }

            _file.Position = offset;
            var p = new PdfParser(_file);
            p.SkipWhite();
            PdfDict trailer;
            if (p.TryKeyword("xref"))
            {
                ReadXrefTable(p);
                trailer =
                    p.ReadObject() as PdfDict
                    ?? throw new PdfException(
                        "Çapraz başvuru tablosundan sonra trailer sözlüğü yok.",
                        "There is no trailer dictionary after the cross-reference table."
                    );
                // Karma dosyalar: tablonun yanında, yeni okuyucular için bir çapraz başvuru akışı da bulunur.
                if (trailer.Long("XRefStm") is { } stm && stm > 0 && stm < _file.Length && visited.Add(stm))
                {
                    ReadXrefStream(
                        ReadIndirectAt(stm, null) as PdfStreamObject
                            ?? throw new PdfException("XRefStm bir akış değil.", "XRefStm is not a stream.")
                    );
                }
            }
            else
            {
                var s = ReadIndirectAt(offset, null) as PdfStreamObject;
                if (s?.Dict.Name("Type") != "XRef")
                {
                    throw new PdfException(
                        "Çapraz başvuru tablosu ya da akışı bulunamadı.",
                        "No cross-reference table or stream was found."
                    );
                }

                ReadXrefStream(s);
                trailer = s.Dict;
            }
            if (first)
            {
                _trailer = trailer;
            }
            else if (!_trailer.ContainsKey("Root") && trailer.TryGetValue("Root", out var root))
            {
                _trailer["Root"] = root;
            }

            first = false;
            next = trailer.Long("Prev");
        }
        if (!_trailer.ContainsKey("Root"))
        {
            throw new PdfException("PDF kataloğu (/Root) bulunamadı.", "The PDF catalog (/Root) was not found.");
        }
    }

    private long FindStartXref()
    {
        var length = (int)Math.Min(_file.Length, 4096);
        var tail = new byte[length];
        _stream.Position = _file.Length - length;
        _stream.ReadExactly(tail);
        var text = Encoding.Latin1.GetString(tail);
        var at = text.LastIndexOf("startxref", StringComparison.Ordinal);
        if (at < 0)
        {
            throw new PdfException(
                "PDF dosya sonu (startxref) bulunamadı; dosya eksik ya da yarıda kesilmiş.",
                "The PDF end of file (startxref) was not found; the file is incomplete or truncated."
            );
        }

        var digits = new string(text[(at + 9)..].SkipWhile(char.IsWhiteSpace).TakeWhile(char.IsAsciiDigit).ToArray());
        return long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var offset)
            ? offset
            : throw new PdfException("startxref değeri okunamadı.", "Could not read the startxref value.");
    }

    /// <summary>Klasik tablo: alt bölümler ("ilk sayı adet"), her satır "konum kuşak n|f". Yeni kayıtlar eskileri ezmez.</summary>
    private void ReadXrefTable(PdfParser p)
    {
        while (true)
        {
            p.SkipWhite();
            if (p.TryKeyword("trailer"))
            {
                return;
            }

            if (
                p.ReadObject() is not long start
                || p.ReadObject() is not long count
                || start < 0
                || count < 0
                || count > 10_000_000
            )
            {
                throw new PdfException("Çapraz başvuru tablosu bozuk.", "The cross-reference table is corrupt.");
            }

            for (long i = 0; i < count; i++)
            {
                if (
                    p.ReadObject() is not long offset
                    || p.ReadObject() is not long generation
                    || p.ReadObject() is not PdfKeyword kind
                )
                {
                    throw new PdfException("Çapraz başvuru tablosu bozuk.", "The cross-reference table is corrupt.");
                }

                var number = start + i;
                if (number > int.MaxValue)
                {
                    throw new PdfException("Çapraz başvuru tablosu bozuk.", "The cross-reference table is corrupt.");
                }

                if (!_xref.ContainsKey((int)number))
                {
                    _xref[(int)number] =
                        kind.Value == "n" ? new XrefEntry(1, offset, (int)generation) : new XrefEntry(0, 0, 0);
                }
            }
        }
    }

    /// <summary>Çapraz başvuru akışı: /W alan genişlikleri, /Index alt bölümleri; tür 1 dosya konumu, tür 2 nesne akışı.</summary>
    private void ReadXrefStream(PdfStreamObject s)
    {
        var w = (s.Dict.Get("W") as List<object?>)?.Select(x => x is long n ? (int)n : -1).ToArray();
        if (w is not { Length: 3 } || w.Any(x => x is < 0 or > 8))
        {
            throw new PdfException(
                "Çapraz başvuru akışının /W değeri geçersiz.",
                "The /W value of the cross-reference stream is invalid."
            );
        }

        var size = s.Dict.Long("Size") ?? 0;
        var index = (s.Dict.Get("Index") as List<object?>)?.Select(x => x as long? ?? -1).ToArray() ?? [0, size];
        var data = DecodeAll(s);
        var row = w[0] + w[1] + w[2];
        var at = 0;
        for (var k = 0; k + 1 < index.Length; k += 2)
        {
            if (index[k] < 0 || index[k + 1] < 0)
            {
                throw new PdfException(
                    "Çapraz başvuru akışının /Index değeri geçersiz.",
                    "The /Index value of the cross-reference stream is invalid."
                );
            }

            for (long i = 0; i < index[k + 1]; i++, at += row)
            {
                if (at + row > data.Length)
                {
                    throw new PdfException("Çapraz başvuru akışı eksik.", "The cross-reference stream is incomplete.");
                }

                var type = w[0] == 0 ? 1 : Field(data, at, w[0]);
                var number = index[k] + i;
                if (number > int.MaxValue)
                {
                    throw new PdfException("Çapraz başvuru akışı bozuk.", "The cross-reference stream is corrupt.");
                }

                if (!_xref.ContainsKey((int)number))
                {
                    _xref[(int)number] = new XrefEntry(
                        (byte)Math.Min(type, 255),
                        Field(data, at + w[0], w[1]),
                        (int)Field(data, at + w[0] + w[1], w[2])
                    );
                }
            }
        }
    }

    private static long Field(byte[] data, int at, int width)
    {
        long v = 0;
        for (var i = 0; i < width; i++)
        {
            v = (v << 8) | data[at + i];
        }

        return v;
    }

    // ---------------- Nesneler ----------------

    /// <summary>Dolaylı başvuruyu (N G R) çözer; başvuru değilse değerin kendisi. Tanımsız nesne null'dur.</summary>
    internal object? Resolve(object? value)
    {
        if (value is not PdfRef r)
        {
            return value;
        }

        if (_objects.TryGetValue(r.Number, out var cached))
        {
            return cached;
        }

        if (!_xref.TryGetValue(r.Number, out var entry) || entry.Type == 0)
        {
            return null;
        }

        if (!_resolving.Add(r.Number))
        {
            throw new PdfException(
                "PDF nesneleri birbirine döngüsel başvuruyor.",
                "PDF objects refer to each other in a loop."
            );
        }

        try
        {
            var result = entry.Type switch
            {
                1 => ReadIndirectAt(entry.Field2, r.Number),
                2 => ReadCompressed((int)entry.Field2, entry.Field3),
                _ => null,
            };
            _objects[r.Number] = result;
            return result;
        }
        finally
        {
            _resolving.Remove(r.Number);
        }
    }

    /// <summary>"N G obj … endobj"; sözlükten sonra "stream" geliyorsa verinin dosyadaki başlangıcı tutulur.</summary>
    private object? ReadIndirectAt(long offset, int? expectedNumber)
    {
        if (offset < 0 || offset >= _file.Length)
        {
            throw new PdfException("Nesne konumu dosyanın dışında.", "An object position is outside the file.");
        }

        _file.Position = offset;
        var p = new PdfParser(_file);
        if (
            p.ReadObject() is not long number
            || p.ReadObject() is not long
            || p.ReadObject() is not PdfKeyword { Value: "obj" }
        )
        {
            throw new PdfException(
                $"{expectedNumber?.ToString(CultureInfo.InvariantCulture) ?? "Bir"} numaralı nesne beklenen konumda değil; çapraz başvuru tablosu bozuk.",
                expectedNumber is { } n
                    ? $"Object {n.ToString(CultureInfo.InvariantCulture)} is not at the expected position; the cross-reference table is corrupt."
                    : "An object is not at the expected position; the cross-reference table is corrupt."
            );
        }

        if (expectedNumber is { } expected && number != expected)
        {
            throw new PdfException(
                $"{expected} numaralı nesne beklenen konumda değil; çapraz başvuru tablosu bozuk.",
                $"Object {expected} is not at the expected position; the cross-reference table is corrupt."
            );
        }

        var value = p.ReadObject();
        if (value is not PdfDict dict)
        {
            return value;
        }

        p.SkipWhite();
        if (!p.TryKeyword("stream"))
        {
            return value;
        }
        // "stream" anahtar sözcüğünden sonra CRLF ya da LF gelir; veri ondan sonra başlar.
        if (_file.Peek() == '\r')
        {
            _file.Read();
        }

        if (_file.Peek() == '\n')
        {
            _file.Read();
        }

        return new PdfStreamObject(dict, _file.Position);
    }

    private object? ReadCompressed(int streamNumber, int index)
    {
        if (!_objectStreams.TryGetValue(streamNumber, out var objectStream))
        {
            var s = Resolve(new PdfRef(streamNumber, 0)) as PdfStreamObject;
            if (s?.Dict.Name("Type") != "ObjStm")
            {
                throw new PdfException(
                    "Sıkıştırılmış nesne akışı bulunamadı.",
                    "The compressed object stream was not found."
                );
            }

            var n = s.Dict.Long("N") ?? 0;
            var first = s.Dict.Long("First") ?? -1;
            var data = DecodeAll(s);
            if (n < 0 || n > 1_000_000 || first < 0 || first > data.Length)
            {
                throw new PdfException("Nesne akışının başlığı geçersiz.", "The object stream header is invalid.");
            }

            var header = new PdfParser(new ArraySource(data));
            var offsets = new int[n];
            for (var i = 0; i < n; i++)
            {
                if (
                    header.ReadObject() is not long
                    || header.ReadObject() is not long at
                    || at < 0
                    || first + at > data.Length
                )
                {
                    throw new PdfException("Nesne akışının başlığı geçersiz.", "The object stream header is invalid.");
                }

                offsets[i] = (int)at;
            }
            _objectStreams[streamNumber] = objectStream = (data, (int)first, offsets);
        }
        if (index < 0 || index >= objectStream.Offsets.Length)
        {
            throw new PdfException(
                "Nesne akışında olmayan nesneye başvuru.",
                "Reference to an object that is not in the object stream."
            );
        }

        var source = new ArraySource(objectStream.Data) { Position = objectStream.First + objectStream.Offsets[index] };
        return new PdfParser(source).ReadObject();
    }

    // ---------------- Akışlar ----------------

    /// <summary>Akışın sıkıştırılmış verisinin uzunluğu (/Length); verinin ardından "endstream" gelmelidir.</summary>
    private long LengthOf(PdfStreamObject s)
    {
        if (s.Length is { } known)
        {
            return known;
        }

        var length =
            Resolve(s.Dict.Get("Length")) as long?
            ?? throw new PdfException("Akışın uzunluğu (/Length) yok.", "The stream has no length (/Length).");
        if (length < 0 || s.Offset + length > _file.Length)
        {
            throw new PdfException(
                "Akışın uzunluğu (/Length) dosyanın dışına taşıyor.",
                "The stream length (/Length) runs past the end of the file."
            );
        }

        _file.Position = s.Offset + length;
        var p = new PdfParser(_file);
        p.SkipWhite();
        if (!p.TryKeyword("endstream"))
        {
            throw new PdfException(
                "Akışın uzunluğu (/Length) hatalı: verinin sonunda endstream yok.",
                "The stream length (/Length) is wrong: there is no endstream after the data."
            );
        }

        s.Length = length;
        return length;
    }

    /// <summary>Akışın süzgeçleri çözülmüş verisi; bellekte açılan veriler <see cref="MaxDecodedBytes"/> ile sınırlıdır.</summary>
    private byte[] DecodeAll(PdfStreamObject s)
    {
        using var decoded = OpenDecoded(s);
        using var copy = new MemoryStream();
        var buffer = new byte[81920];
        int n;
        while ((n = decoded.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (copy.Length + n > MaxDecodedBytes)
            {
                throw new PdfException(
                    "PDF içindeki sıkıştırılmış veri çok büyük.",
                    "The compressed data in the PDF is too large."
                );
            }

            copy.Write(buffer, 0, n);
        }
        return copy.ToArray();
    }

    private Stream OpenDecoded(PdfStreamObject s)
    {
        Stream data = new WindowStream(_stream, s.Offset, LengthOf(s));
        var filters = Resolve(s.Dict.Get("Filter")) switch
        {
            null => [],
            PdfName name => [name.Value],
            List<object?> list => list.Select(x => (Resolve(x) as PdfName?)?.Value ?? "").ToList(),
            _ => throw new PdfException(
                "Akışın süzgeç (/Filter) değeri geçersiz.",
                "The stream filter (/Filter) value is invalid."
            ),
        };
        var parameters = Resolve(s.Dict.Get("DecodeParms")) switch
        {
            PdfDict one => [one],
            List<object?> list => list.Select(x => Resolve(x) as PdfDict).ToList(),
            _ => new List<PdfDict?>(),
        };
        for (var i = 0; i < filters.Count; i++)
        {
            data = filters[i] switch
            {
                "FlateDecode" or "Fl" => Inflate(data),
                var other => throw new PdfException(
                    $"Desteklenmeyen PDF sıkıştırması: {other}.",
                    $"Unsupported PDF compression: {other}."
                ),
            };
            if (i < parameters.Count && parameters[i] is { } parms && (parms.Long("Predictor") ?? 1) > 1)
            {
                var raw = new MemoryStream();
                data.CopyTo(raw);
                data.Dispose();
                data = new MemoryStream(Unpredict(raw.ToArray(), parms));
            }
        }
        return data;
    }

    /// <summary>FlateDecode: zlib (RFC 1950); bazı üreticilerin başlıksız yazdığı ham deflate de açılır.</summary>
    private static Stream Inflate(Stream data)
    {
        var head = new byte[2];
        var n = data.ReadAtLeast(head, 2, throwOnEndOfStream: false);
        var zlib = n == 2 && (head[0] & 0x0F) == 8 && (head[0] << 8 | head[1]) % 31 == 0;
        var rest = new PrefixStream(head[..n], data);
        return zlib
            ? new ZLibStream(rest, CompressionMode.Decompress)
            : new DeflateStream(rest, CompressionMode.Decompress);
    }

    /// <summary>PNG tahmincisi (Predictor 10–15): her satırın başındaki süzgeç baytına göre None/Sub/Up/Average/Paeth.</summary>
    private static byte[] Unpredict(byte[] data, PdfDict parms)
    {
        var predictor = parms.Long("Predictor") ?? 1;
        if (predictor < 10)
        {
            throw new PdfException("Desteklenmeyen PDF tahmincisi (TIFF).", "Unsupported PDF predictor (TIFF).");
        }

        var colors = (int)Math.Clamp(parms.Long("Colors") ?? 1, 1, 32);
        var bits = (int)Math.Clamp(parms.Long("BitsPerComponent") ?? 8, 1, 16);
        var columns = (int)Math.Clamp(parms.Long("Columns") ?? 1, 1, 1 << 20);
        var pixel = Math.Max(1, colors * bits / 8);
        var rowLength = (columns * colors * bits + 7) / 8;
        var rows = data.Length / (rowLength + 1);
        var output = new byte[rows * rowLength];
        var previous = new byte[rowLength];
        for (var r = 0; r < rows; r++)
        {
            var type = data[r * (rowLength + 1)];
            var row = output.AsSpan(r * rowLength, rowLength);
            data.AsSpan(r * (rowLength + 1) + 1, rowLength).CopyTo(row);
            for (var i = 0; i < rowLength; i++)
            {
                int left = i >= pixel ? row[i - pixel] : 0,
                    up = previous[i],
                    corner = i >= pixel ? previous[i - pixel] : 0;
                row[i] = (byte)(
                    row[i]
                    + type switch
                    {
                        0 => 0,
                        1 => left,
                        2 => up,
                        3 => (left + up) / 2,
                        4 => Paeth(left, up, corner),
                        _ => throw new PdfException(
                            "PNG tahmincisinin satır süzgeci geçersiz.",
                            "Invalid row filter in the PNG predictor."
                        ),
                    }
                );
            }
            row.CopyTo(previous);
        }
        return output;
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c,
            pa = Math.Abs(p - a),
            pb = Math.Abs(p - b),
            pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a
            : pb <= pc ? b
            : c;
    }

    // ---------------- Katalog, üst veri ve gömülü dosyalar ----------------

    private PdfDict Catalog =>
        Resolve(_trailer.Get("Root")) as PdfDict
        ?? throw new PdfException("PDF kataloğu okunamadı.", "Could not read the PDF catalog.");

    [GeneratedRegex(@"pdfaid:part\s*(?:=\s*[""']|>)\s*(\d)", RegexOptions.IgnoreCase)]
    private static partial Regex PdfAPartPattern();

    [GeneratedRegex(@"pdfaid:conformance\s*(?:=\s*[""']|>)\s*([ABUEFabuef])", RegexOptions.IgnoreCase)]
    private static partial Regex PdfAConformancePattern();

    /// <summary>Katalogdaki XMP üst verisinin PDF/A tanımlayıcısı (pdfaid:part, pdfaid:conformance); yoksa null.</summary>
    public (int Part, string? Conformance)? PdfAIdentification()
    {
        if (IsEncrypted)
        {
            return null;
        }

        if (Resolve(Catalog.Get("Metadata")) is not PdfStreamObject metadata)
        {
            return null;
        }

        var xmp = Encoding.UTF8.GetString(DecodeAll(metadata));
        if (PdfAPartPattern().Match(xmp) is not { Success: true } part)
        {
            return null;
        }

        var conformance = PdfAConformancePattern().Match(xmp);
        return (
            part.Groups[1].Value[0] - '0',
            conformance.Success ? conformance.Groups[1].Value.ToUpperInvariant() : null
        );
    }

    /// <summary>Gömülü dosyalar: ad ağacı, ilişkili dosyalar (/AF) ve dosya eki açıklamaları; aynı veri bir kez.</summary>
    public IReadOnlyList<PdfEmbeddedFile> EmbeddedFiles()
    {
        if (IsEncrypted)
        {
            return [];
        }

        var found = new List<PdfEmbeddedFile>();
        var seen = new HashSet<long>();
        var budget = MaxTreeNodes;
        void Add(object? spec, string? key)
        {
            if (FileSpec(spec, key) is { } f && seen.Add(f.Data.Offset))
            {
                found.Add(f);
            }
        }
        void AddAll(object? af)
        {
            if (Resolve(af) is List<object?> list)
            {
                foreach (var spec in list)
                {
                    Add(spec, null);
                }
            }
        }

        var catalog = Catalog;
        var names = Resolve(catalog.Get("Names")) as PdfDict;
        WalkNameTree(names?.Get("EmbeddedFiles"), Add, new HashSet<int>(), 0, ref budget);
        AddAll(catalog.Get("AF"));
        WalkPages(
            catalog.Get("Pages"),
            page =>
            {
                AddAll(page.Get("AF"));
                if (Resolve(page.Get("Annots")) is List<object?> annotations)
                {
                    foreach (var a in annotations)
                    {
                        if (Resolve(a) is PdfDict annotation && annotation.Name("Subtype") == "FileAttachment")
                        {
                            Add(annotation.Get("FS"), null);
                        }
                    }
                }
            },
            new HashSet<int>(),
            0,
            ref budget
        );
        return found;
    }

    private void WalkNameTree(
        object? node,
        Action<object?, string?> visit,
        HashSet<int> visited,
        int depth,
        ref int budget
    )
    {
        if (depth > MaxDepth || --budget < 0)
        {
            throw new PdfException(
                "PDF ad ağacı çok derin ya da çok büyük.",
                "The PDF name tree is too deep or too large."
            );
        }

        if (node is PdfRef r && !visited.Add(r.Number))
        {
            return;
        }

        if (Resolve(node) is not PdfDict dict)
        {
            return;
        }

        if (Resolve(dict.Get("Names")) is List<object?> pairs)
        {
            for (var i = 0; i + 1 < pairs.Count; i += 2)
            {
                visit(pairs[i + 1], Resolve(pairs[i]) is PdfString key ? key.Text() : null);
            }
        }

        if (Resolve(dict.Get("Kids")) is List<object?> kids)
        {
            foreach (var kid in kids)
            {
                WalkNameTree(kid, visit, visited, depth + 1, ref budget);
            }
        }
    }

    private void WalkPages(object? node, Action<PdfDict> visit, HashSet<int> visited, int depth, ref int budget)
    {
        if (depth > MaxDepth || --budget < 0)
        {
            throw new PdfException(
                "PDF sayfa ağacı çok derin ya da çok büyük.",
                "The PDF page tree is too deep or too large."
            );
        }

        if (node is PdfRef r && !visited.Add(r.Number))
        {
            return;
        }

        if (Resolve(node) is not PdfDict dict)
        {
            return;
        }

        if (Resolve(dict.Get("Kids")) is List<object?> kids)
        {
            foreach (var kid in kids)
            {
                WalkPages(kid, visit, visited, depth + 1, ref budget);
            }
        }
        else
        {
            visit(dict);
        }
    }

    /// <summary>Dosya belirtimi (/Filespec): adı /UF ya da /F'den, verisi /EF içindeki akıştan; verisi olmayanlar atlanır.</summary>
    private PdfEmbeddedFile? FileSpec(object? value, string? key)
    {
        if (Resolve(value) is not PdfDict spec)
        {
            return null;
        }

        if (Resolve(spec.Get("EF")) is not PdfDict ef)
        {
            return null;
        }

        if ((Resolve(ef.Get("F")) ?? Resolve(ef.Get("UF"))) is not PdfStreamObject data)
        {
            return null;
        }

        var name = (Resolve(spec.Get("UF")) as PdfString)?.Text()
            ?? (Resolve(spec.Get("F")) as PdfString)?.Text()
            ?? key
            ?? "";
        var parameters = Resolve(data.Dict.Get("Params")) as PdfDict;
        return new PdfEmbeddedFile(
            Path.GetFileName(name.Replace('\\', '/')),
            data.Dict.Name("Subtype"),
            spec.Name("AFRelationship"),
            parameters?.Long("Size"),
            (Resolve(spec.Get("Desc")) as PdfString)?.Text()
        )
        {
            Data = data,
        };
    }

    /// <summary>Gömülü dosyanın açılmış (süzgeçleri çözülmüş) içeriği; akış okundukça açılır.</summary>
    public Stream OpenEmbeddedFile(PdfEmbeddedFile file) => OpenDecoded(file.Data);
}

// ---------------- Nesne modeli ----------------

internal readonly record struct PdfName(string Value);

internal readonly record struct PdfRef(int Number, int Generation);

internal sealed record PdfKeyword(string Value);

internal sealed class PdfString(byte[] bytes)
{
    public byte[] Bytes { get; } = bytes;

    /// <summary>PDF metin dizgesi: UTF-16BE (FE FF), UTF-8 (EF BB BF) ya da PDFDocEncoding (Latin-1'e yakın).</summary>
    public string Text()
    {
        if (Bytes.Length >= 2 && Bytes[0] == 0xFE && Bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(Bytes, 2, Bytes.Length - 2);
        }

        if (Bytes.Length >= 3 && Bytes[0] == 0xEF && Bytes[1] == 0xBB && Bytes[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(Bytes, 3, Bytes.Length - 3);
        }

        return Encoding.Latin1.GetString(Bytes);
    }
}

internal sealed class PdfDict : Dictionary<string, object?>
{
    public object? Get(string key) => TryGetValue(key, out var v) ? v : null;

    public string? Name(string key) => Get(key) is PdfName n ? n.Value : null;

    public long? Long(string key) => Get(key) as long?;
}

/// <summary>Akış nesnesi: sözlüğü ve verisinin dosyadaki başlangıcı; uzunluğu ilk kullanımda doğrulanır.</summary>
internal sealed class PdfStreamObject(PdfDict dict, long offset)
{
    public PdfDict Dict { get; } = dict;
    public long Offset { get; } = offset;
    public long? Length { get; set; }
}

// ---------------- Okuma ----------------

internal abstract class ByteSource
{
    public long Position { get; set; }
    public abstract long Length { get; }
    public abstract int Peek();

    public int Read()
    {
        var b = Peek();
        if (b >= 0)
        {
            Position++;
        }

        return b;
    }
}

internal sealed class ArraySource(byte[] data) : ByteSource
{
    public override long Length => data.Length;

    public override int Peek() => Position >= 0 && Position < data.Length ? data[Position] : -1;
}

/// <summary>Dosya üzerinde tamponlu, rastgele erişimli okuma.</summary>
internal sealed class StreamSource(Stream stream) : ByteSource
{
    private readonly byte[] _buffer = new byte[1 << 16];
    private long _start = -1;
    private int _count;

    public override long Length { get; } = stream.Length;

    public override int Peek()
    {
        if (Position < 0 || Position >= Length)
        {
            return -1;
        }

        if (_start < 0 || Position < _start || Position >= _start + _count)
        {
            stream.Position = Position;
            _count = stream.ReadAtLeast(_buffer, _buffer.Length, throwOnEndOfStream: false);
            _start = Position;
            if (_count == 0)
            {
                return -1;
            }
        }
        return _buffer[Position - _start];
    }
}

/// <summary>PDF sözdizimi: sayılar, adlar, dizgeler, diziler, sözlükler, başvurular ve anahtar sözcükler.</summary>
internal sealed class PdfParser(ByteSource source)
{
    private const int MaxDepth = 100;
    private const int MaxStringBytes = 16 << 20;

    private static bool IsWhite(int c) => c is 0 or 9 or 10 or 12 or 13 or 32;

    private static bool IsDelimiter(int c) => c is '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%';

    private static bool IsRegular(int c) => c >= 0 && !IsWhite(c) && !IsDelimiter(c);

    public void SkipWhite()
    {
        while (true)
        {
            var c = source.Peek();
            if (IsWhite(c))
            {
                source.Read();
            }
            else if (c == '%')
            {
                while (source.Peek() is not (-1 or '\n' or '\r'))
                {
                    source.Read();
                }
            }
            else
            {
                return;
            }
        }
    }

    /// <summary>Sıradaki sözcük <paramref name="keyword"/> ise okur.</summary>
    public bool TryKeyword(string keyword)
    {
        var start = source.Position;
        foreach (var ch in keyword)
        {
            if (source.Read() != ch)
            {
                source.Position = start;
                return false;
            }
        }

        if (IsRegular(source.Peek()))
        {
            source.Position = start;
            return false;
        }
        return true;
    }

    public object? ReadObject(int depth = 0)
    {
        if (depth > MaxDepth)
        {
            throw new PdfException("PDF nesneleri çok derin iç içe.", "PDF objects are nested too deeply.");
        }

        SkipWhite();
        var c = source.Peek();
        switch (c)
        {
            case -1:
                throw new PdfException("PDF dosyası beklenmedik yerde bitiyor.", "The PDF file ends unexpectedly.");
            case '/':
                source.Read();
                return ReadName();
            case '(':
                source.Read();
                return ReadLiteral();
            case '[':
            {
                source.Read();
                var list = new List<object?>();
                while (true)
                {
                    SkipWhite();
                    if (source.Peek() == ']')
                    {
                        source.Read();
                        return list;
                    }
                    list.Add(ReadObject(depth + 1));
                }
            }
            case '<':
                source.Read();
                if (source.Peek() != '<')
                {
                    return ReadHex();
                }

                source.Read();
                return ReadDictionary(depth);
            case ')' or '>' or ']' or '{' or '}':
                throw new PdfException("PDF sözdizimi hatalı.", "PDF syntax error.");
        }
        if (char.IsAsciiDigit((char)c) || c is '+' or '-' or '.')
        {
            var number = ReadNumber();
            if (number is long n && n >= 0 && n <= int.MaxValue)
            {
                return TryReference((int)n) ?? number;
            }

            return number;
        }
        var word = ReadRegular();
        return word switch
        {
            "true" => true,
            "false" => false,
            "null" => null,
            _ => new PdfKeyword(word),
        };
    }

    /// <summary>Tam sayıdan sonra "kuşak R" geliyorsa dolaylı başvuru; değilse konum geri alınır.</summary>
    private PdfRef? TryReference(int number)
    {
        var start = source.Position;
        SkipWhite();
        if (char.IsAsciiDigit((char)Math.Max(0, source.Peek())))
        {
            var generation = ReadNumber();
            SkipWhite();
            if (generation is long g && g is >= 0 and <= 65535 && source.Peek() == 'R')
            {
                source.Read();
                if (!IsRegular(source.Peek()))
                {
                    return new PdfRef(number, (int)g);
                }
            }
        }
        source.Position = start;
        return null;
    }

    private object ReadNumber()
    {
        var text = ReadRegular();
        if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n))
        {
            return n;
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0L;
    }

    private string ReadRegular()
    {
        var sb = new StringBuilder();
        while (IsRegular(source.Peek()) && sb.Length < 4096)
        {
            sb.Append((char)source.Read());
        }

        return sb.ToString();
    }

    private PdfName ReadName()
    {
        var bytes = new List<byte>();
        while (IsRegular(source.Peek()) && bytes.Count < 4096)
        {
            var b = source.Read();
            if (b == '#' && HexValue(source.Peek()) >= 0)
            {
                var high = HexValue(source.Read());
                var low = HexValue(source.Peek());
                if (low >= 0)
                {
                    source.Read();
                    b = high * 16 + low;
                }
                else
                {
                    b = high;
                }
            }
            bytes.Add((byte)b);
        }
        return new PdfName(Encoding.UTF8.GetString(bytes.ToArray()));
    }

    private static int HexValue(int c) =>
        c switch
        {
            >= '0' and <= '9' => c - '0',
            >= 'a' and <= 'f' => c - 'a' + 10,
            >= 'A' and <= 'F' => c - 'A' + 10,
            _ => -1,
        };

    private PdfString ReadLiteral()
    {
        var bytes = new List<byte>();
        var nesting = 1;
        while (true)
        {
            if (bytes.Count > MaxStringBytes)
            {
                throw new PdfException("PDF dizgesi çok uzun.", "A PDF string is too long.");
            }

            var c = source.Read();
            switch (c)
            {
                case -1:
                    throw new PdfException(
                        "PDF dizgesi kapanmadan dosya bitiyor.",
                        "The file ends before a PDF string is closed."
                    );
                case '(':
                    nesting++;
                    bytes.Add((byte)c);
                    continue;
                case ')':
                    if (--nesting == 0)
                    {
                        return new PdfString(bytes.ToArray());
                    }

                    bytes.Add((byte)c);
                    continue;
                case '\r':
                    if (source.Peek() == '\n')
                    {
                        source.Read();
                    }

                    bytes.Add((byte)'\n');
                    continue;
                case '\\':
                    break;
                default:
                    bytes.Add((byte)c);
                    continue;
            }
            var e = source.Read();
            switch (e)
            {
                case 'n':
                    bytes.Add((byte)'\n');
                    break;
                case 'r':
                    bytes.Add((byte)'\r');
                    break;
                case 't':
                    bytes.Add((byte)'\t');
                    break;
                case 'b':
                    bytes.Add((byte)'\b');
                    break;
                case 'f':
                    bytes.Add((byte)'\f');
                    break;
                case '\r':
                    if (source.Peek() == '\n')
                    {
                        source.Read();
                    }
                    break; // satır devamı
                case '\n':
                    break;
                case >= '0' and <= '7':
                {
                    var v = e - '0';
                    for (var i = 0; i < 2 && source.Peek() is >= '0' and <= '7'; i++)
                    {
                        v = v * 8 + (source.Read() - '0');
                    }

                    bytes.Add((byte)v);
                    break;
                }
                case -1:
                    throw new PdfException(
                        "PDF dizgesi kapanmadan dosya bitiyor.",
                        "The file ends before a PDF string is closed."
                    );
                default:
                    bytes.Add((byte)e);
                    break;
            }
        }
    }

    private PdfString ReadHex()
    {
        var bytes = new List<byte>();
        var high = -1;
        while (true)
        {
            var c = source.Read();
            if (c == -1)
            {
                throw new PdfException(
                    "PDF onaltılık dizgesi kapanmadan dosya bitiyor.",
                    "The file ends before a PDF hex string is closed."
                );
            }

            if (c == '>')
            {
                break;
            }

            var v = HexValue(c);
            if (v < 0)
            {
                continue;
            }

            if (high < 0)
            {
                high = v;
            }
            else
            {
                bytes.Add((byte)(high * 16 + v));
                high = -1;
            }
            if (bytes.Count > MaxStringBytes)
            {
                throw new PdfException("PDF dizgesi çok uzun.", "A PDF string is too long.");
            }
        }
        if (high >= 0)
        {
            bytes.Add((byte)(high * 16));
        }

        return new PdfString(bytes.ToArray());
    }

    private PdfDict ReadDictionary(int depth)
    {
        var dict = new PdfDict();
        while (true)
        {
            SkipWhite();
            if (source.Peek() == '>')
            {
                source.Read();
                if (source.Read() != '>')
                {
                    throw new PdfException("PDF sözlüğü hatalı kapanıyor.", "A PDF dictionary is closed incorrectly.");
                }

                return dict;
            }
            if (ReadObject(depth + 1) is not PdfName key)
            {
                throw new PdfException("PDF sözlüğünde anahtar ad değil.", "A PDF dictionary key is not a name.");
            }

            var value = ReadObject(depth + 1);
            if (value is PdfKeyword)
            {
                throw new PdfException("PDF sözlüğünde değer eksik.", "A PDF dictionary value is missing.");
            }

            dict[key.Value] = value;
        }
    }
}

/// <summary>Temel akışın bir bölümü, salt okunur; her okumada konum yeniden kurulur (aynı akışı paylaşanlar için).</summary>
internal sealed class WindowStream(Stream inner, long offset, long length) : Stream
{
    private long _position;

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => length;

    public override long Position
    {
        get => _position;
        set => _position = Math.Clamp(value, 0, length);
    }

    public override int Read(byte[] buffer, int index, int count)
    {
        var n = (int)Math.Min(count, length - _position);
        if (n <= 0)
        {
            return 0;
        }

        inner.Position = offset + _position;
        n = inner.Read(buffer, index, n);
        _position += n;
        return n;
    }

    public override long Seek(long to, SeekOrigin origin) =>
        Position = origin switch
        {
            SeekOrigin.Begin => to,
            SeekOrigin.Current => _position + to,
            _ => length + to,
        };

    public override void Flush() { }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int index, int count) => throw new NotSupportedException();
}

/// <summary>Önceden okunmuş birkaç baytı akışın başına geri koyar.</summary>
internal sealed class PrefixStream(byte[] prefix, Stream rest) : Stream
{
    private int _used;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int index, int count)
    {
        if (_used < prefix.Length)
        {
            var n = Math.Min(count, prefix.Length - _used);
            Array.Copy(prefix, _used, buffer, index, n);
            _used += n;
            return n;
        }
        return rest.Read(buffer, index, count);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            rest.Dispose();
        }

        base.Dispose(disposing);
    }

    public override void Flush() { }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int index, int count) => throw new NotSupportedException();
}
