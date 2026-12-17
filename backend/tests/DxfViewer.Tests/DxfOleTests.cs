using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

/// <summary>
/// OLE nesneleri (OLE2FRAME): kaydın ikili verisi, 128 baytlık başlık + OLE bileşik belgesi (CFB). Belgenin
/// "\x02OlePres000" akışındaki WMF önizleme resmi dolgu, çizgi ve yazılara açılır. Belge ve resim testte, biçim
/// tanımlarına (MS-CFB, MS-OLEDS, MS-WMF) göre üretilir.
/// </summary>
public class DxfOleTests
{
    private const string Description = "Microsoft Excel Çalışma Sayfası";

    /// <summary>Çerçeve: sol üst (1000, 600), sağ alt (1200, 500); resmin penceresi 100 × 50 → birim başına 2.</summary>
    private static Wmf Table() =>
        new Wmf()
            .Record(0x0103, 8) // SETMAPMODE: MM_ANISOTROPIC
            .Record(0x020B, 0, 0) // SETWINDOWORG
            .Record(0x020C, 50, 100) // SETWINDOWEXT: y, x
            .Brush(0xFFFF00) // 0: sarı fırça
            .Record(0x012D, 0)
            .Record(0x061D, Lo(0x00F00021), Hi(0x00F00021), 10, 20, 10, 10) // PATBLT: h, w, y, x
            .Pen(0, 0, 0xFF0000) // 1: kırmızı kalem
            .Record(0x012D, 1)
            .Record(0x0214, 25, 0) // MOVETO (0, 25)
            .Record(0x0213, 25, 120) // LINETO (120, 25): pencerenin dışına taşar
            .Font(-10, 700, 162, "Arial") // 2: Türkçe karakter kümesi
            .Record(0x012D, 2)
            .Record(0x0209, Lo(0xFF0000), Hi(0xFF0000)) // SETTEXTCOLOR: COLORREF 0x00BBGGRR → mavi
            .ExtTextOut(10, 30, [0xDE, 0x61, 0x68]) // "Şah" (1254), sol üst
            .Record(0x012E, 2 | 24) // SETTEXTALIGN: TA_RIGHT | TA_BASELINE
            .TextOut(90, 45, "Toplam"u8.ToArray())
            .Font(-10, 400, 0, "Arial", escapement: 900) // 3: 90° döndürülmüş
            .Record(0x012D, 3)
            .Record(0x012E, 0)
            .ExtTextOut(5, 45, "Kat"u8.ToArray());

    [Fact]
    public void Excel_table_preview_is_drawn_from_the_wmf_picture()
    {
        var c = Read(Ole("3A", Table().Build()));
        Assert.Equal(0, c.UnsupportedEntityCount);
        var ole = Assert.Single(c.Objects);
        Assert.Equal("OLE2FRAME", ole.Type);
        Assert.Equal(c.Entities.Count, ole.Count);

        // Önce çerçeveyi kaplayan beyaz zemin: renkler sabittir (koyu temada ters çevrilmez).
        var paper = c.Entities[0];
        Assert.Equal("SOLID", paper.Type);
        Assert.Equal(DxfColor.FixedRgb(0xFFFFFF), paper.Color);
        Assert.Equal(
            [new Point(1000, 600), new Point(1200, 600), new Point(1200, 500), new Point(1000, 500)],
            paper.Points
        );
        Assert.All(c.Entities, v => Assert.Equal("TABLO", v.Layer));

        var fill = c.Entities[1];
        Assert.Equal("SOLID", fill.Type);
        Assert.Equal(DxfColor.FixedRgb(0xFFFF00), fill.Color);
        Assert.Equal(
            [new Point(1020, 580), new Point(1060, 580), new Point(1060, 560), new Point(1020, 560)],
            fill.Points
        );

        // Bir piksellik çizgi pikselin ortasından geçer (yarım birim) ve pencerenin kenarında kesilir.
        var line = c.Entities[2];
        Assert.Equal("LINE", line.Type);
        Assert.Equal(DxfColor.FixedRgb(0xFF0000), line.Color);
        Assert.Equal(0, line.Lineweight);
        Assert.Equal([new Point(1001, 549), new Point(1200, 549)], line.Points);

        var texts = c.Entities.Where(v => v.Type == "TEXT").ToList();
        Assert.Equal(["Şah", "Toplam", "Kat"], texts.Select(v => v.Text));
        // Harf yüksekliği 10 birim = 20; büyük harf yüksekliği Arial'de 0,716 katı. TA_TOP: taban çizgisi üst paydan aşağıda.
        var top = texts[0];
        Near(20 * 0.716, top.Height!.Value);
        Near(1020, top.Points[0].X);
        Near(540 - 20 * 0.905, top.Points[0].Y);
        Assert.Equal("Arial", top.Font);
        Assert.True(top.Bold);
        Assert.Equal(DxfColor.FixedRgb(0x0000FF), top.Color);
        Assert.Null(top.Attachment);
        Assert.Null(top.WidthFactor);
        // TA_RIGHT | TA_BASELINE: taban çizgisinin sağ ucu.
        Assert.Equal(new Point(1180, 510), texts[1].Points[0]);
        Assert.Equal(9, texts[1].Attachment);
        Assert.Null(texts[1].Angle);
        Near(90, texts[2].Angle!.Value);
        Assert.False(texts[2].Bold);

        var stream = new MemoryStream();
        DxfBinary.Write(c, stream);
        stream.Position = 0;
        var cached = DxfBinary.Read(stream)!;
        Assert.Equal(c.Entities.Select(v => v.Color), cached.Entities.Select(v => v.Color));
    }

    [Fact]
    public void Large_presentation_is_read_from_regular_sectors_and_clipping_is_honoured()
    {
        // Kesme boyundan (4096) büyük akış mini akışta değil kendi sektörlerindedir. Kırpma dikdörtgeni SAVEDC ile
        // saklanır, RESTOREDC ile kalkar; silinen nesnenin yerini sonraki nesne alır.
        var wmf = new Wmf()
            .Record(0x020C, 50, 100)
            .Brush(0x00FF00) // 0
            .Brush(0x0000FF) // 1
            .Record(0x01F0, 0) // DELETEOBJECT 0
            .Brush(0xFF0000) // 0 yeniden: kırmızı
            .Record(0x012D, 0)
            .Record(0x001E) // SAVEDC
            .Record(0x0416, 50, 50, 0, 0) // INTERSECTCLIPRECT: alt, sağ, üst, sol
            .Record(0x0940, Lo(0x00F00021), Hi(0x00F00021), 0, 0, 0, 10, 20, 0, 40) // DIBBITBLT (bit eşlemsiz): 40..60 → 40..50
            .Record(0x0127, -1) // RESTOREDC
            .Record(0x0940, Lo(0x00F00021), Hi(0x00F00021), 0, 0, 0, 10, 20, 20, 40)
            .Record(0x0626, [15, 6000, .. new short[3000]]) // büyük ESCAPE (açıklama): akış 4096 baytı aşar
            .Build();
        Assert.True(wmf.Length > 4096);

        var fills = Read(Ole("3B", wmf)).Entities.Skip(1).ToList();
        Assert.Equal(2, fills.Count);
        Assert.All(fills, v => Assert.Equal(DxfColor.FixedRgb(0xFF0000), v.Color));
        Assert.Equal(1100, fills[0].Points.Max(p => p.X)); // kırpılmış: x 50'de biter
        Assert.Equal(1120, fills[1].Points.Max(p => p.X)); // kırpma kalktı: x 60
    }

    [Fact]
    public void Ole_without_a_readable_preview_shows_its_frame_and_kind()
    {
        var c = Read(Ole("3C", null));
        Assert.Equal(0, c.UnsupportedEntityCount);
        var frame = c.Entities.Single(v => v.Type == "LWPOLYLINE");
        Assert.True(frame.IsClosed);
        Assert.Equal(
            [new Point(1000, 600), new Point(1200, 600), new Point(1200, 500), new Point(1000, 500)],
            frame.Points
        );
        var label = c.Entities.Single(v => v.Type == "MTEXT");
        Assert.Equal($"OLE nesnesi: {Description}", label.Text);
        Assert.Equal(new Point(1100, 550), label.Points[0]);
        Assert.Equal(5, label.Attachment);
    }

    [Fact]
    public void Ole_without_position_or_data_is_skipped()
    {
        var c = Read("0\nOLE2FRAME\n5\n3D\n8\nTABLO\n70\n2\n1\nOLE\n");
        Assert.Empty(c.Entities);
        Assert.Equal(0, c.UnsupportedEntityCount);
    }

    private static void Near(double expected, double actual) => Assert.Equal(expected, actual, 6);

    private static short Lo(int value) => (short)(value & 0xFFFF);

    private static short Hi(int value) => (short)(value >> 16);

    private static DxfDrawing Read(string entities) =>
        DxfParser.Parse(
            new MemoryStream(
                Encoding.UTF8.GetBytes(
                    "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1032\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n"
                        + entities
                        + "0\nENDSEC\n0\nEOF\n"
                )
            )
        );

    /// <summary>OLE2FRAME kaydı; <paramref name="wmf"/> boşsa ikili verisi yoktur.</summary>
    private static string Ole(string handle, byte[]? wmf)
    {
        var sb = new StringBuilder($"0\nOLE2FRAME\n5\n{handle}\n8\nTABLO\n70\n2\n3\n{Description}\n");
        sb.Append("10\n1000\n20\n600\n30\n0\n11\n1200\n21\n500\n31\n0\n71\n3\n72\n0\n");
        if (wmf is not null)
        {
            var data = Frame(Cfb(("\u0001CompObj", new byte[40]), ("\u0002OlePres000", Presentation(wmf))));
            sb.Append(CultureInfo.InvariantCulture, $"90\n{data.Length}\n");
            var hex = Convert.ToHexString(data);
            for (var i = 0; i < hex.Length; i += 254)
            {
                sb.Append(CultureInfo.InvariantCulture, $"310\n{hex.AsSpan(i, Math.Min(254, hex.Length - i))}\n");
            }
        }
        return sb.Append("1\nOLE\n").ToString();
    }

    /// <summary>AutoCAD'in 128 baytlık başlığı (2 bayt, dört köşe: sol üst, sağ üst, sağ alt, sol alt) ve belge.</summary>
    private static byte[] Frame(byte[] cfb)
    {
        var header = new byte[128];
        header[0] = 0x80;
        header[1] = 0x55;
        double[] corners = [1000, 600, 0, 1200, 600, 0, 1200, 500, 0, 1000, 500, 0];
        for (var i = 0; i < corners.Length; i++)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(header.AsSpan(2 + 8 * i), corners[i]);
        }

        return [.. header, .. cfb];
    }

    /// <summary>OLE sunum akışı: pano biçimi 14 (CF_ENHMETAFILE, verisi WMF), hedef aygıt yok, içerik görünüşü.</summary>
    private static byte[] Presentation(byte[] wmf)
    {
        var s = new List<byte>();
        foreach (var value in new uint[] { 0xFFFFFFFF, 14, 4, 1, 0xFFFFFFFF, 2, 0, 5000, 2500, (uint)wmf.Length })
        {
            s.AddRange(BitConverter.GetBytes(value));
        }

        return [.. s, .. wmf];
    }

    /// <summary>
    /// Bileşik belge (CFB sürüm 3, 512 baytlık sektörler; sektör 0 FAT). Kesme boyundan küçük akışlar kök girdisinin
    /// mini akışında (64 baytlık parçalar). Dizin ağacı kurulmaz: okuyucu girdileri sırayla tarar.
    /// </summary>
    private static byte[] Cfb(params (string Name, byte[] Data)[] streams)
    {
        const int Size = 512,
            Mini = 64,
            Cutoff = 4096;
        const uint End = 0xFFFFFFFE,
            Free = 0xFFFFFFFF;
        var sectors = new List<byte[]> { new byte[Size] };
        var fat = new List<uint> { 0xFFFFFFFD };
        uint Allocate(byte[] bytes)
        {
            var first = (uint)sectors.Count;
            var count = Math.Max(1, (bytes.Length + Size - 1) / Size);
            for (var i = 0; i < count; i++)
            {
                var sector = new byte[Size];
                Array.Copy(bytes, i * Size, sector, 0, Math.Clamp(bytes.Length - i * Size, 0, Size));
                sectors.Add(sector);
                fat.Add(i + 1 < count ? (uint)sectors.Count : End);
            }
            return first;
        }

        var miniStream = new List<byte>();
        var miniFat = new List<uint>();
        var entries = new List<(string Name, byte Type, uint Start, uint Size)>();
        foreach (var (name, data) in streams.Where(s => s.Data.Length < Cutoff))
        {
            var first = (uint)(miniStream.Count / Mini);
            var count = Math.Max(1, (data.Length + Mini - 1) / Mini);
            miniStream.AddRange(data);
            miniStream.AddRange(new byte[count * Mini - data.Length]);
            for (var i = 0; i < count; i++)
            {
                miniFat.Add(i + 1 < count ? first + (uint)i + 1 : End);
            }

            entries.Add((name, 2, first, (uint)data.Length));
        }
        var miniStart = Allocate([.. miniStream]);
        var miniFatStart = Allocate([.. miniFat.SelectMany(v => BitConverter.GetBytes(v))]);
        foreach (var (name, data) in streams.Where(s => s.Data.Length >= Cutoff))
        {
            entries.Add((name, 2, Allocate(data), (uint)data.Length));
        }

        entries.Insert(0, ("Root Entry", 5, miniStart, (uint)miniStream.Count));

        var directory = new byte[entries.Count * 128];
        for (var k = 0; k < entries.Count; k++)
        {
            var e = directory.AsSpan(128 * k, 128);
            var name = Encoding.Unicode.GetBytes(entries[k].Name + "\0");
            name.CopyTo(e);
            BinaryPrimitives.WriteUInt16LittleEndian(e[64..], (ushort)name.Length);
            e[66] = entries[k].Type;
            e[67] = 1;
            BinaryPrimitives.WriteUInt32LittleEndian(e[68..], Free);
            BinaryPrimitives.WriteUInt32LittleEndian(e[72..], Free);
            BinaryPrimitives.WriteUInt32LittleEndian(e[76..], Free);
            BinaryPrimitives.WriteUInt32LittleEndian(e[116..], entries[k].Start);
            BinaryPrimitives.WriteUInt32LittleEndian(e[120..], entries[k].Size);
        }
        var directoryStart = Allocate(directory);
        for (var i = 0; i < Size / 4; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(sectors[0].AsSpan(4 * i), i < fat.Count ? fat[i] : Free);
        }

        var header = new byte[Size];
        byte[] signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
        signature.CopyTo(header, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(24), 0x3E);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(26), 3);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(28), 0xFFFE);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(30), 9);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(32), 6);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(44), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(48), directoryStart);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(56), Cutoff);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(60), miniFatStart);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(64), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(68), End);
        for (var i = 0; i < 109; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(76 + 4 * i), i == 0 ? 0 : Free);
        }

        return [.. header, .. sectors.SelectMany(s => s)];
    }

    /// <summary>WMF (MS-WMF): 9 sözcüklük başlık, kayıtlar (sözcük sayısı, işlev, parametreler) ve dosya sonu kaydı.</summary>
    private sealed class Wmf
    {
        private readonly List<byte> _records = [];

        public Wmf Record(ushort function, params short[] words) =>
            Raw(function, [.. words.SelectMany(w => BitConverter.GetBytes(w))]);

        public Wmf Raw(ushort function, byte[] parameters)
        {
            var padded = parameters.Length % 2 == 0 ? parameters : [.. parameters, 0];
            _records.AddRange(BitConverter.GetBytes((uint)(3 + padded.Length / 2)));
            _records.AddRange(BitConverter.GetBytes(function));
            _records.AddRange(padded);
            return this;
        }

        private static byte[] ColorRef(int rgb) => [(byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 0];

        public Wmf Brush(int rgb) => Raw(0x02FC, [0, 0, .. ColorRef(rgb), 0, 0]);

        public Wmf Pen(short style, short width, int rgb) =>
            Raw(0x02FA, [.. BitConverter.GetBytes(style), .. BitConverter.GetBytes(width), 0, 0, .. ColorRef(rgb)]);

        public Wmf Font(short height, short weight, byte charset, string face, short escapement = 0)
        {
            var f = new byte[50];
            BinaryPrimitives.WriteInt16LittleEndian(f.AsSpan(0), height);
            BinaryPrimitives.WriteInt16LittleEndian(f.AsSpan(4), escapement);
            BinaryPrimitives.WriteInt16LittleEndian(f.AsSpan(6), escapement);
            BinaryPrimitives.WriteInt16LittleEndian(f.AsSpan(8), weight);
            f[13] = charset;
            Encoding.ASCII.GetBytes(face).CopyTo(f, 18);
            return Raw(0x02FB, f);
        }

        public Wmf ExtTextOut(short x, short y, byte[] text) =>
            Raw(
                0x0A32,
                [
                    .. BitConverter.GetBytes(y),
                    .. BitConverter.GetBytes(x),
                    .. BitConverter.GetBytes((short)text.Length),
                    0,
                    0,
                    .. Even(text),
                ]
            );

        public Wmf TextOut(short x, short y, byte[] text) =>
            Raw(
                0x0521,
                [
                    .. BitConverter.GetBytes((short)text.Length),
                    .. Even(text),
                    .. BitConverter.GetBytes(y),
                    .. BitConverter.GetBytes(x),
                ]
            );

        private static byte[] Even(byte[] b) => b.Length % 2 == 0 ? b : [.. b, 0];

        public byte[] Build()
        {
            var records = _records.Concat(BitConverter.GetBytes(3u)).Concat(BitConverter.GetBytes((ushort)0)).ToArray();
            var header = new byte[18];
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(0), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(2), 9);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), 0x300);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(6), (uint)(header.Length + records.Length) / 2);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(10), 4);
            return [.. header, .. records];
        }
    }
}
