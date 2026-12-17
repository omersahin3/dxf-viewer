using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

/// <summary>Testler için elle PDF yazar: klasik çapraz başvuru tablosu ya da sıkıştırılmış nesne akışlı çapraz başvuru akışı.</summary>
internal sealed class TestPdf
{
    private readonly List<byte[]> _objects = [];

    public int Count => _objects.Count;

    public int Add(string body) => Add(Encoding.Latin1.GetBytes(body));

    public int Add(byte[] body)
    {
        _objects.Add(body);
        return _objects.Count;
    }

    /// <summary>Akış nesnesi; <paramref name="dictionary"/> /Length dışındaki girdileri içerir (ör. "/Filter /FlateDecode").</summary>
    public int AddStream(string dictionary, byte[] data, int? declaredLength = null) =>
        Add([
            .. L($"<< {dictionary} /Length {declaredLength ?? data.Length} >>\nstream\n"),
            .. data,
            .. L("\nendstream"),
        ]);

    public void Set(int number, string body) => _objects[number - 1] = L(body);

    public static byte[] Zlib(byte[] data)
    {
        var m = new MemoryStream();
        using (var z = new ZLibStream(m, CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(data);
        }

        return m.ToArray();
    }

    public static byte[] RawDeflate(byte[] data)
    {
        var m = new MemoryStream();
        using (var z = new DeflateStream(m, CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(data);
        }

        return m.ToArray();
    }

    private static byte[] L(string s) => Encoding.Latin1.GetBytes(s);

    /// <summary>Klasik tablo ile yazar; <paramref name="trailer"/> /Size dışındaki trailer girdileridir.</summary>
    public byte[] Build(string trailer = "/Root 1 0 R")
    {
        var pdf = new MemoryStream();
        pdf.Write(L("%PDF-1.7\n%âãÏÓ\n"));
        var offsets = WriteObjects(pdf, Enumerable.Range(1, Count));
        var xref = pdf.Position;
        var sb = new StringBuilder($"xref\n0 {Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets)
        {
            sb.Append(o.Value.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        }

        sb.Append(
            CultureInfo.InvariantCulture,
            $"trailer\n<< /Size {Count + 1} {trailer} >>\nstartxref\n{xref}\n%%EOF\n"
        );
        pdf.Write(L(sb.ToString()));
        return pdf.ToArray();
    }

    /// <summary>
    /// PDF 1.5 biçimi: <paramref name="compressed"/> nesneleri sıkıştırılmış bir nesne akışına (/ObjStm) konur, çapraz
    /// başvurular PNG "Up" tahmincili ve Flate sıkıştırmalı bir akışta (/XRef) yazılır.
    /// </summary>
    public byte[] BuildWithXrefStream(IReadOnlyCollection<int> compressed, string trailer = "/Root 1 0 R")
    {
        var pdf = new MemoryStream();
        pdf.Write(L("%PDF-1.7\n%âãÏÓ\n"));
        var direct = Enumerable.Range(1, Count).Where(n => !compressed.Contains(n)).ToList();
        var offsets = WriteObjects(pdf, direct);

        // Nesne akışı
        var packed = compressed.ToList();
        var header = new StringBuilder();
        var bodies = new MemoryStream();
        foreach (var n in packed)
        {
            header.Append(n).Append(' ').Append(bodies.Length).Append(' ');
            bodies.Write(_objects[n - 1]);
            bodies.WriteByte((byte)'\n');
        }
        var objectStream = Count + 1;
        byte[] content = [.. L(header.ToString()), .. bodies.ToArray()];
        var data = Zlib(content);
        offsets[objectStream] = pdf.Position;
        pdf.Write(
            L(
                $"{objectStream} 0 obj\n<< /Type /ObjStm /N {packed.Count} /First {header.Length} /Filter /FlateDecode /Length {data.Length} >>\nstream\n"
            )
        );
        pdf.Write(data);
        pdf.Write(L("\nendstream\nendobj\n"));

        // Çapraz başvuru akışı: alanlar 1, 4, 2 bayt.
        var xrefNumber = Count + 2;
        var xrefOffset = pdf.Position;
        offsets[xrefNumber] = xrefOffset;
        var rows = new List<byte[]>();
        for (var n = 0; n <= xrefNumber; n++)
        {
            if (n == 0)
            {
                rows.Add([0, 0, 0, 0, 0, 0xFF, 0xFF]);
            }
            else if (packed.IndexOf(n) is var i and >= 0)
            {
                rows.Add([2, .. Be(objectStream, 4), .. Be(i, 2)]);
            }
            else
            {
                rows.Add([1, .. Be(offsets[n], 4), 0, 0]);
            }
        }
        var predicted = new MemoryStream();
        var previous = new byte[7];
        foreach (var row in rows)
        {
            predicted.WriteByte(2);
            for (var k = 0; k < 7; k++)
            {
                predicted.WriteByte((byte)(row[k] - previous[k]));
            }

            previous = row;
        }
        var xrefData = Zlib(predicted.ToArray());
        pdf.Write(
            L(
                $"{xrefNumber} 0 obj\n<< /Type /XRef /Size {xrefNumber + 1} {trailer} /W [1 4 2] /Filter /FlateDecode "
                    + $"/DecodeParms << /Predictor 12 /Columns 7 >> /Length {xrefData.Length} >>\nstream\n"
            )
        );
        pdf.Write(xrefData);
        pdf.Write(L($"\nendstream\nendobj\nstartxref\n{xrefOffset}\n%%EOF\n"));
        return pdf.ToArray();
    }

    /// <summary>Artımlı kayıt: <paramref name="original"/> sonuna değişen nesneler ve /Prev ile önceki tabloya bağlanan yeni tablo eklenir.</summary>
    public static byte[] AppendUpdate(
        byte[] original,
        IReadOnlyDictionary<int, string> objects,
        int size,
        string trailer = "/Root 1 0 R"
    )
    {
        var previous = long.Parse(
            Regex.Match(Encoding.Latin1.GetString(original), @"startxref\s+(\d+)\s+%%EOF\s*$").Groups[1].Value,
            CultureInfo.InvariantCulture
        );
        var pdf = new MemoryStream();
        pdf.Write(original);
        var offsets = new SortedDictionary<int, long>();
        foreach (var (n, body) in objects)
        {
            offsets[n] = pdf.Position;
            pdf.Write(L($"{n} 0 obj\n{body}\nendobj\n"));
        }
        var xref = pdf.Position;
        var sb = new StringBuilder("xref\n0 1\n0000000000 65535 f \n");
        foreach (var (n, o) in offsets)
        {
            sb.Append(CultureInfo.InvariantCulture, $"{n} 1\n")
                .Append(o.ToString("D10", CultureInfo.InvariantCulture))
                .Append(" 00000 n \n");
        }

        sb.Append(
            CultureInfo.InvariantCulture,
            $"trailer\n<< /Size {size} {trailer} /Prev {previous} >>\nstartxref\n{xref}\n%%EOF\n"
        );
        pdf.Write(L(sb.ToString()));
        return pdf.ToArray();
    }

    private Dictionary<int, long> WriteObjects(MemoryStream pdf, IEnumerable<int> numbers)
    {
        var offsets = new Dictionary<int, long>();
        foreach (var n in numbers)
        {
            offsets[n] = pdf.Position;
            pdf.Write(L($"{n} 0 obj\n"));
            pdf.Write(_objects[n - 1]);
            pdf.Write(L("\nendobj\n"));
        }
        return offsets;
    }

    private static byte[] Be(long value, int width)
    {
        var b = new byte[width];
        for (var i = width - 1; i >= 0; i--, value >>= 8)
        {
            b[i] = (byte)value;
        }

        return b;
    }

    public const string PdfA3 =
        """<x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/"><pdfaid:part>3</pdfaid:part><pdfaid:conformance>B</pdfaid:conformance></rdf:Description></rdf:RDF></x:xmpmeta>""";
}

public class PdfEmbeddedDxfTests
{
    private static readonly byte[] Drawing = SampleFiles.Dxf(new DxfSampleOptions());

    private static byte[] Decode(PdfDocument d, PdfEmbeddedFile f)
    {
        using var s = d.OpenEmbeddedFile(f);
        var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    private static ProjectPdfInspection Inspect(byte[] pdf) => ProjectPdf.Inspect(new MemoryStream(pdf));

    /// <summary>Katalog (1), sayfalar (2), sayfa (3), üst veri (4); <paramref name="catalogExtra"/> kataloğa, <paramref name="pageExtra"/> sayfaya eklenir.</summary>
    private static TestPdf Skeleton(string catalogExtra = "", string pageExtra = "", string xmp = TestPdf.PdfA3)
    {
        var pdf = new TestPdf();
        pdf.Add($"<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R {catalogExtra} >>");
        pdf.Add("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        pdf.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] {pageExtra} >>");
        pdf.AddStream("/Type /Metadata /Subtype /XML", Encoding.UTF8.GetBytes(xmp));
        return pdf;
    }

    [Fact]
    public void Sample_project_pdf_is_pdfa3_with_one_embedded_dxf()
    {
        var bytes = SampleFiles.ProjectPdf("Baslik", "Alt baslik", Drawing, "MIM-01.dxf");
        var r = Inspect(bytes);

        Assert.Null(r.Problem);
        Assert.Equal("PDF/A-3b", r.PdfAName);
        Assert.Equal("MIM-01.dxf", r.Dxf!.Name);
        Assert.Equal("image/vnd.dxf", r.Dxf.MimeType);
        Assert.Equal("Source", r.Dxf.Relationship);
        Assert.Equal(Drawing.Length, r.Dxf.DeclaredSize);
        Assert.Equal(Drawing, Decode(r.Document!, r.Dxf));
        // Eski ön inceleme de dosyayı PDF/A-3 olarak tanır.
        Assert.Equal(3, PdfInspector.Inspect(new MemoryStream(bytes)).PdfAPart);
    }

    [Fact]
    public void Xref_stream_object_streams_and_png_predictor_are_read()
    {
        // Dosya belirtimi ve katalog sıkıştırılmış nesne akışında; ad ağacı ara düğümlü (Kids / Limits).
        var pdf = Skeleton("/Names << /EmbeddedFiles 5 0 R >>");
        pdf.Add("<< /Kids [6 0 R] >>");
        pdf.Add("<< /Limits [(a.dxf) (a.dxf)] /Names [(a.dxf) 7 0 R] >>");
        pdf.Add("<< /Type /Filespec /F (a.dxf) /UF (a.dxf) /EF << /F 8 0 R >> /AFRelationship /Source >>");
        pdf.AddStream("/Type /EmbeddedFile /Filter /FlateDecode", TestPdf.Zlib(Drawing));
        var bytes = pdf.BuildWithXrefStream([1, 2, 3, 5, 6, 7]);

        var r = Inspect(bytes);
        Assert.Null(r.Problem);
        Assert.Equal("a.dxf", r.Dxf!.Name);
        Assert.Equal(Drawing, Decode(r.Document!, r.Dxf));
    }

    [Fact]
    public void Associated_files_and_file_attachment_annotations_are_found()
    {
        // Ad ağacı yok: yalnızca kataloğun /AF dizisi.
        var af = Skeleton("/AF [5 0 R]");
        af.Add("<< /Type /Filespec /F (plan.dxf) /EF << /F 6 0 R >> /AFRelationship /Source >>");
        af.AddStream("/Type /EmbeddedFile", Drawing);
        Assert.Equal("plan.dxf", Inspect(af.Build()).Dxf?.Name);

        // Ad ağacı ve /AF yok: sayfadaki dosya eki açıklaması; ad .dxf değil ama MIME türü DXF.
        var annotation = Skeleton(pageExtra: "/Annots [5 0 R]");
        annotation.Add("<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 6 0 R >>");
        annotation.Add("<< /Type /Filespec /F (cizim.bin) /EF << /F 7 0 R >> >>");
        annotation.AddStream("/Type /EmbeddedFile /Subtype /application#2Fdxf", Drawing);
        var r = Inspect(annotation.Build());
        Assert.Null(r.Problem);
        Assert.Equal("cizim.bin", r.Dxf!.Name);
        Assert.Equal("application/dxf", r.Dxf.MimeType);

        // Aynı dosya hem ad ağacında hem /AF'de: bir kez sayılır.
        var both = Skeleton("/Names << /EmbeddedFiles << /Names [(a.dxf) 5 0 R] >> >> /AF [5 0 R]");
        both.Add("<< /Type /Filespec /F (a.dxf) /EF << /F 6 0 R >> >>");
        both.AddStream("/Type /EmbeddedFile", Drawing);
        Assert.Null(Inspect(both.Build()).Problem);
    }

    [Fact]
    public void Incremental_update_replaces_the_embedded_dxf()
    {
        var pdf = Skeleton("/AF [5 0 R]");
        pdf.Add("<< /Type /Filespec /F (eski.dxf) /EF << /F 6 0 R >> >>");
        pdf.AddStream("/Type /EmbeddedFile", Drawing);
        var original = pdf.Build();

        var updated = SampleFiles.Dxf(new DxfSampleOptions { BuildingWidth = 12 });
        var stream =
            $"<< /Type /EmbeddedFile /Length {updated.Length} >>\nstream\n{Encoding.Latin1.GetString(updated)}\nendstream";
        var bytes = TestPdf.AppendUpdate(
            original,
            new Dictionary<int, string>
            {
                [5] = "<< /Type /Filespec /F (yeni.dxf) /EF << /F 7 0 R >> >>",
                [7] = stream,
            },
            size: 8
        );

        var r = Inspect(bytes);
        Assert.Null(r.Problem);
        Assert.Equal("yeni.dxf", r.Dxf!.Name);
        Assert.Equal(updated, Decode(r.Document!, r.Dxf));
    }

    [Fact]
    public void Unicode_names_hex_strings_and_raw_deflate_are_decoded()
    {
        var name = "Çatı planı.dxf";
        var hex = "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(name)) + ">";
        var pdf = Skeleton($"/AF [5 0 R]");
        pdf.Add($"<< /Type /Filespec /F (cati.dxf) /UF {hex} /EF << /F 6 0 R >> >>");
        // Başlıksız (ham) deflate: bazı üreticiler zlib başlığını yazmaz.
        pdf.AddStream("/Type /EmbeddedFile /Filter [/FlateDecode]", TestPdf.RawDeflate(Drawing));
        var r = Inspect(pdf.Build());

        Assert.Null(r.Problem);
        Assert.Equal(name, r.Dxf!.Name);
        Assert.Equal(Drawing, Decode(r.Document!, r.Dxf));

        // ProjectPdf de Türkçe adı UTF-16 olarak yazar.
        Assert.Equal("Kesit ÖĞÜŞ.dxf", Inspect(SampleFiles.ProjectPdf("a", "b", Drawing, "Kesit ÖĞÜŞ.dxf")).Dxf!.Name);
    }

    [Fact]
    public void Upload_messages_follow_the_requirements()
    {
        // KK-04.1: PDF/A değil.
        var plain = Inspect(SampleFiles.Pdf("a", "b", pdfA: false));
        Assert.StartsWith(ProjectPdf.NotPdfA, plain.Problem);
        Assert.Contains("pdfaid", plain.Problem);

        // KK-04.2: PDF/A ama DXF yok (eki olmayan ve yalnızca başka türden eki olan).
        Assert.Equal(ProjectPdf.NoEmbeddedDxf, Inspect(SampleFiles.Pdf("a", "b", 3)).Problem);
        var other = Inspect(
            SampleFiles.Pdf("a", "b", 3, new SampleAttachment("hesap.xml", "text/xml", "<a/>"u8.ToArray(), "Data"))
        );
        Assert.StartsWith(ProjectPdf.NoEmbeddedDxf, other.Problem);
        Assert.Contains("hesap.xml", other.Problem);

        // PDF/A-2 başka türden dosya gömülmesine izin vermez.
        var part2 = Inspect(SampleFiles.Pdf("a", "b", 2, new SampleAttachment("a.dxf", "image/vnd.dxf", Drawing)));
        Assert.StartsWith(ProjectPdf.NotPdfA, part2.Problem);
        Assert.Contains("PDF/A-3", part2.Problem);
        Assert.Contains("PDF/A-2b", part2.Problem);

        // Birden çok DXF.
        var two = Inspect(
            SampleFiles.Pdf(
                "a",
                "b",
                3,
                new SampleAttachment("a.dxf", "image/vnd.dxf", Drawing),
                new SampleAttachment("b.dxf", "image/vnd.dxf", Drawing)
            )
        );
        Assert.Contains("birden çok gömülü DXF", two.Problem);

        // PDF değil.
        var notPdf = Inspect(Drawing);
        Assert.StartsWith(ProjectPdf.NotPdfA, notPdf.Problem);
        Assert.Contains("%PDF", notPdf.Problem);
    }

    [Fact]
    public void Encrypted_pdf_is_not_pdfa()
    {
        var pdf = Skeleton("/AF [5 0 R]");
        pdf.Add("<< /Type /Filespec /F (a.dxf) /EF << /F 6 0 R >> >>");
        pdf.AddStream("/Type /EmbeddedFile", Drawing);
        pdf.Add("<< /Filter /Standard /V 2 /R 3 /O <00> /U <00> /P -4 >>");
        var r = Inspect(pdf.Build("/Root 1 0 R /Encrypt 7 0 R /ID [<01> <01>]"));
        Assert.StartsWith(ProjectPdf.NotPdfA, r.Problem);
        Assert.Contains("şifreli", r.Problem);
    }

    [Fact]
    public void Corrupt_files_are_reported_as_corrupt()
    {
        var good = SampleFiles.ProjectPdf("a", "b", Drawing);

        // Yarıda kesilmiş: dosya sonu (startxref) yok.
        var truncated = Inspect(good[..(good.Length / 2)]);
        Assert.StartsWith("Dosya bozuk ya da okunamıyor:", truncated.Problem);

        // Çapraz başvuru konumu yanlış.
        var text = Encoding.Latin1.GetString(good);
        var wrongOffset = Regex.Replace(text, @"startxref\n\d+", "startxref\n100");
        Assert.StartsWith("Dosya bozuk ya da okunamıyor:", Inspect(Encoding.Latin1.GetBytes(wrongOffset)).Problem);

        // Akış uzunluğu yanlış: veri sonunda endstream yok.
        var pdf = Skeleton("/AF [5 0 R]");
        pdf.Add("<< /Type /Filespec /F (a.dxf) /EF << /F 6 0 R >> >>");
        pdf.AddStream("/Type /EmbeddedFile", Drawing, declaredLength: Drawing.Length - 10);
        var r = Inspect(pdf.Build());
        Assert.Null(r.Problem); // Akış ancak açılırken okunur.
        var e = Assert.Throws<PdfException>(() => Decode(r.Document!, r.Dxf!));
        Assert.Contains("endstream", e.Message);

        // Bozuk sıkıştırılmış veri.
        var broken = Skeleton("/AF [5 0 R]");
        broken.Add("<< /Type /Filespec /F (a.dxf) /EF << /F 6 0 R >> >>");
        broken.AddStream("/Type /EmbeddedFile /Filter /FlateDecode", [0x78, 0x9C, 1, 2, 3, 4, 5, 6, 7, 8]);
        var b = Inspect(broken.Build());
        Assert.ThrowsAny<InvalidDataException>(() => Decode(b.Document!, b.Dxf!));
    }

    [Fact]
    public void Hostile_structures_do_not_hang_or_overflow()
    {
        // Kendine başvuran ad ağacı ve sayfa ağacı.
        var loop = Skeleton("/Names << /EmbeddedFiles 5 0 R >>");
        loop.Set(2, "<< /Type /Pages /Kids [2 0 R 3 0 R] /Count 1 >>");
        loop.Add("<< /Kids [5 0 R] >>");
        Assert.Equal(ProjectPdf.NoEmbeddedDxf, Inspect(loop.Build()).Problem);

        // Çok derin iç içe dizi.
        var deep = Skeleton($"/X {new string('[', 5000)}{new string(']', 5000)}");
        Assert.StartsWith("Dosya bozuk ya da okunamıyor:", Inspect(deep.Build()).Problem);
    }

    [Theory]
    [InlineData("AC1009", "AC1009")]
    [InlineData("AC1032", "AC1032")]
    [InlineData("ac1027", "AC1027")]
    public void Dxf_version_is_read_from_header(string written, string expected) =>
        Assert.Equal(
            expected,
            DxfParser.ReadVersion(new MemoryStream(SampleFiles.Dxf(new DxfSampleOptions { Version = written })))
        );

    [Fact]
    public void Dxf_without_version_counts_as_r12()
    {
        Assert.Equal(
            "AC1009",
            DxfParser.ReadVersion(new MemoryStream("0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n"u8.ToArray()))
        );
        Assert.Equal(
            "AC1009",
            DxfParser.ReadVersion(
                new MemoryStream("0\nSECTION\n2\nHEADER\n9\n$INSUNITS\n70\n6\n0\nENDSEC\n0\nEOF\n"u8.ToArray())
            )
        );
        Assert.Null(DxfParser.ReadVersion(new MemoryStream("bu bir dxf degil\nx\n"u8.ToArray())));
    }
}
