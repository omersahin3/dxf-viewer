using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

/// <summary>Katı modelleyici nesneleri (REGION; ACIS verisi ACDSDATA bölümünde) ve eski öncü (LEADER).</summary>
public class DxfModelerTests
{
    /// <summary>
    /// İkili ACIS (SAB) yazıcısı: gerçek dosyadaki yapıyla ("ASM BinaryFile4", ASM 229) kayıtlar. Her değerin önünde türü
    /// vardır; kayıt adı baştaki 0x0E/0x0D dizgileridir, kayıt 0x11 ile biter, işaretçiler kayıt sırasıdır.
    /// </summary>
    private sealed class Sab
    {
        private readonly MemoryStream _data = new();
        private readonly BinaryWriter _w;
        public int Count { get; private set; }

        public Sab()
        {
            _w = new BinaryWriter(_data);
            _w.Write("ASM BinaryFile4"u8);
            _w.Write(22300);
            _w.Write(0);
            _w.Write(0);
            _w.Write(4);
            Str("Autodesk AutoCAD");
            Str("ASM 229.2.0.65535 NT");
            Str("Wed May 21 15:22:48 2025");
            Dbl(1);
            Dbl(1e-6);
            Dbl(1e-10);
        }

        private void Str(string s)
        {
            _w.Write((byte)0x07);
            _w.Write((byte)s.Length);
            _w.Write(Encoding.ASCII.GetBytes(s));
        }

        private void Dbl(double v)
        {
            _w.Write((byte)0x06);
            _w.Write(v);
        }

        /// <summary>Kayıt: ad parçaları (sonuncusu tür), ardından değerler; sırası döner.</summary>
        public int Add(string name, params object[] values)
        {
            Name(name);
            foreach (var v in values)
            {
                Value(v);
            }

            _w.Write((byte)0x11);
            return Count++;
        }

        private void Name(string name)
        {
            var parts = name.Split('-');
            for (var i = 0; i < parts.Length; i++)
            {
                _w.Write((byte)(i == parts.Length - 1 ? 0x0D : 0x0E));
                _w.Write((byte)parts[i].Length);
                _w.Write(Encoding.ASCII.GetBytes(parts[i]));
            }
        }

        private void Value(object v)
        {
            switch (v)
            {
                case Ptr p:
                    _w.Write((byte)0x0C);
                    _w.Write(p.Index);
                    break;
                case int n:
                    _w.Write((byte)0x04);
                    _w.Write(n);
                    break;
                case double d:
                    Dbl(d);
                    break;
                case bool b:
                    _w.Write((byte)(b ? 0x0A : 0x0B));
                    break;
                case string s:
                    Str(s);
                    break;
                case Pos p:
                    _w.Write((byte)0x13);
                    _w.Write(p.X);
                    _w.Write(p.Y);
                    _w.Write(p.Z);
                    break;
                case Vec p:
                    _w.Write((byte)0x14);
                    _w.Write(p.X);
                    _w.Write(p.Y);
                    _w.Write(p.Z);
                    break;
            }
        }

        /// <summary>Veri, gerçek dosyalardaki gibi kayıt sonu (0x11) olmayan "End-of-ASM-data" adıyla biter.</summary>
        public byte[] Bytes()
        {
            Name("End-of-ASM-data");
            return _data.ToArray();
        }
    }

    private readonly record struct Ptr(int Index);

    private readonly record struct Pos(double X, double Y, double Z = 0);

    private readonly record struct Vec(double X, double Y, double Z = 0);

    private static readonly Ptr None = new(-1);

    /// <summary>Gövde, isteğe bağlı dönüşüm ve köşe noktaları; kenarları çağıran ekler.</summary>
    private static (Sab Sab, int[] Vertices) Body(Vec[]? transform, params Pos[] corners)
    {
        var s = new Sab();
        s.Add("asmheader", None, -1, "229.2.0.65535");
        s.Add("body", None, -1, None, None, None, new Ptr(transform is null ? -1 : 2));
        if (transform is not null)
        {
            s.Add("transform", [None, -1, .. transform.Cast<object>(), 1.0, true, false, false]);
        }

        var vertices = new int[corners.Length];
        for (var i = 0; i < corners.Length; i++)
        {
            var point = s.Add("point", None, -1, None, corners[i]);
            vertices[i] = s.Add("vertex", None, -1, None, None, 2, new Ptr(point));
        }
        return (s, vertices);
    }

    private static void Line(Sab s, int from, int to, Pos root, Vec direction, double length)
    {
        var curve = s.Add("straight-curve", None, -1, None, root, direction, true, 0.0, true, length);
        s.Add("edge", None, -1, None, new Ptr(from), 0.0, new Ptr(to), length, None, new Ptr(curve), false, "unknown");
    }

    /// <summary>ACDSDATA kaydı: AutoCAD gibi 127 baytlık onaltılık parçalar.</summary>
    private static string Record(string owner, byte[] data)
    {
        var hex = Convert.ToHexString(data);
        var chunks = string.Concat(hex.Chunk(254).Select(c => "310\n" + new string(c) + "\n"));
        return $"0\nACDSRECORD\n90\n1\n2\nAcDbDs::ID\n280\n10\n320\n{owner}\n2\nASM_Data\n280\n15\n94\n{data.Length}\n{chunks}";
    }

    private static DxfDrawing Read(string entities, string records, string blocks = "", string tables = "") =>
        DxfParser.Parse(
            new MemoryStream(
                Encoding.UTF8.GetBytes(
                    tables
                        + blocks
                        + "0\nSECTION\n2\nENTITIES\n"
                        + entities
                        + "0\nENDSEC\n"
                        + "0\nSECTION\n2\nACDSDATA\n70\n2\n71\n6\n0\nACDSSCHEMA\n90\n0\n1\nAcDb3DSolid_ASM_Data\n"
                        + records
                        + "0\nENDSEC\n0\nEOF\n"
                )
            )
        );

    private static string Region(string handle, string layer = "E-FITIL") =>
        $"0\nREGION\n5\n{handle}\n100\nAcDbEntity\n8\n{layer}\n100\nAcDbModelerGeometry\n290\n1\n2\n{{f87a0fb3-4785-9445-85d7-0ed1c7f57f41}}\n";

    /// <summary>
    /// Üçgen (0,0)-(10,0)-(0,5); gövde dönüşümü 90° döndürüp (100, 0) öteler. ACIS satır vektörü düzenindedir:
    /// p' = p · R + t, R'nin satırları (0,1,0), (-1,0,0), (0,0,1).
    /// </summary>
    private static byte[] Triangle()
    {
        var (s, v) = Body(
            [new Vec(0, 1), new Vec(-1, 0), new Vec(0, 0, 1), new Vec(100, 0)],
            new Pos(0, 0),
            new Pos(10, 0),
            new Pos(0, 5)
        );
        Line(s, v[0], v[1], new Pos(0, 0), new Vec(1, 0), 10);
        Line(s, v[1], v[2], new Pos(10, 0), new Vec(-2 / Math.Sqrt(5), 1 / Math.Sqrt(5)), Math.Sqrt(125));
        Line(s, v[2], v[0], new Pos(0, 5), new Vec(0, -1), 5);
        return s.Bytes();
    }

    [Fact]
    public void Region_is_drawn_with_its_edges_in_the_body_transform()
    {
        var d = Read(Region("2A"), Record("2A", Triangle()));
        Assert.Equal(0, d.UnsupportedEntityCount);
        var region = Assert.Single(d.Objects);
        Assert.Equal(("REGION", 0, 3), (region.Type, region.Start, region.Count));
        Assert.All(d.Entities, v => Assert.Equal(("LINE", "E-FITIL"), (v.Type, v.Layer)));
        var corners = d
            .Entities.SelectMany(v => v.Points)
            .Select(p => (Math.Round(p.X, 9) + 0.0, Math.Round(p.Y, 9) + 0.0))
            .Distinct()
            .Order()
            .ToArray();
        Assert.Equal([(95.0, 0.0), (100.0, 0.0), (100.0, 10.0)], corners);
    }

    /// <summary>Yarım çember (merkez 0,0; yarıçap 5) ve çapı. Ters yönlü kenarın parametreleri eksi işaretlidir.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Elliptic_edge_becomes_an_arc_ending_on_its_vertices(bool reversed)
    {
        var (s, v) = Body(null, new Pos(5, 0), new Pos(-5, 0.0001)); // köşe eğriden biraz sapabilir
        var circle = s.Add(
            "ellipse-curve",
            None,
            -1,
            None,
            new Pos(0, 0),
            new Vec(0, 0, 1),
            new Vec(5, 0),
            1.0,
            true,
            0.0,
            true,
            Math.PI
        );
        if (reversed)
        {
            s.Add(
                "edge",
                None,
                -1,
                None,
                new Ptr(v[1]),
                -Math.PI,
                new Ptr(v[0]),
                0.0,
                None,
                new Ptr(circle),
                true,
                "unknown"
            );
        }
        else
        {
            s.Add(
                "edge",
                None,
                -1,
                None,
                new Ptr(v[0]),
                0.0,
                new Ptr(v[1]),
                Math.PI,
                None,
                new Ptr(circle),
                false,
                "unknown"
            );
        }

        Line(s, v[1], v[0], new Pos(-5, 0), new Vec(1, 0), 10);

        var d = Read(Region("2A"), Record("2A", s.Bytes()));
        var arc = d.Entities.Single(e => e.Type == "ELLIPSE");
        var (first, last) = reversed
            ? (new Point(-5, 0.0001), new Point(5, 0))
            : (new Point(5, 0), new Point(-5, 0.0001));
        Assert.Equal((first, last), (arc.Points[0], arc.Points[^1]));
        // Üst yarı: tepe noktası (0, 5) yayın üzerindedir, hiçbir nokta X ekseninin altına inmez.
        Assert.Contains(arc.Points, p => Math.Abs(p.X) < 1e-9 && Math.Abs(p.Y - 5) < 1e-9);
        Assert.All(arc.Points, p => Assert.True(p.Y >= -1e-9));
    }

    [Fact]
    public void Region_in_a_block_follows_each_insert()
    {
        var blocks =
            "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nPROFIL\n70\n0\n10\n0\n20\n0\n"
            + Region("2A", layer: "0")
            + "0\nENDBLK\n8\n0\n0\nENDSEC\n";
        var inserts =
            "0\nINSERT\n5\nC1\n8\nCEPHE\n2\nPROFIL\n10\n0\n20\n0\n"
            + "0\nINSERT\n5\nC2\n8\nCEPHE\n2\nPROFIL\n10\n-100\n20\n50\n41\n2\n42\n2\n";
        var d = Read(inserts, Record("2A", Triangle()), blocks);
        Assert.Equal(0, d.UnsupportedEntityCount);
        Assert.Equal(6, d.Entities.Count);
        Assert.All(d.Entities, v => Assert.Equal("CEPHE", v.Layer)); // 0 katmanı referanstan
        var second = d.Entities.Skip(3).SelectMany(v => v.Points).Max(p => p.Y);
        Assert.Equal(70.0, second, 9); // 50 + 2 × 10
    }

    [Fact]
    public void Region_without_readable_data_is_counted_as_unsupported()
    {
        var broken = Triangle()[..60];
        var d = Read(Region("2A") + Region("2B") + Region("2C"), Record("2B", broken) + Record("2C", Triangle()));
        Assert.Equal(2, d.UnsupportedEntityCount); // 2A verisiz, 2B bozuk
        Assert.Equal(3, d.Entities.Count);
    }

    [Fact]
    public void Region_edges_survive_the_cache_and_comparison_sees_a_moved_region()
    {
        var d = Read(Region("2A"), Record("2A", Triangle()));
        using var entry = new MemoryStream();
        DxfBinary.Write(d, entry);
        entry.Position = 0;
        Assert.Equal(3, DxfBinary.Read(entry)!.Entities.Count);

        Assert.Empty(DxfCompare.Compare(d, Read(Region("2A"), Record("2A", Triangle()))).Changes);
        var (s, v) = Body(null, new Pos(0, 0), new Pos(10, 0), new Pos(0, 5));
        Line(s, v[0], v[1], new Pos(0, 0), new Vec(1, 0), 10);
        Line(s, v[1], v[2], new Pos(10, 0), new Vec(-2 / Math.Sqrt(5), 1 / Math.Sqrt(5)), Math.Sqrt(125));
        Line(s, v[2], v[0], new Pos(0, 5), new Vec(0, -1), 5);
        var moved = Assert.Single(DxfCompare.Compare(d, Read(Region("2A"), Record("2A", s.Bytes()))).Changes);
        Assert.Equal((DxfChangeKind.Changed, "REGION"), (moved.Kind, moved.Type));
    }

    /// <summary>"ISO-25": ok boyu 2,5, ölçek 1; "MIMARI": ok bloğu _ArchTick (çapraz çizgi), ok boyu 4, ölçek 0 (= 1).</summary>
    private const string DimTables =
        "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nDIMSTYLE\n"
        + "0\nDIMSTYLE\n105\n27\n2\nISO-25\n70\n0\n40\n1.0\n41\n2.5\n"
        + "0\nDIMSTYLE\n105\n28\n2\nMIMARI\n70\n0\n40\n0.0\n41\n4.0\n341\n1A\n"
        + "0\nENDTAB\n0\nTABLE\n2\nBLOCK_RECORD\n0\nBLOCK_RECORD\n5\n1A\n2\n_ArchTick\n0\nENDTAB\n0\nENDSEC\n";

    private const string ArchTick =
        "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\n_ArchTick\n70\n0\n10\n0\n20\n0\n"
        + "0\nLWPOLYLINE\n8\n0\n62\n0\n90\n2\n70\n0\n10\n-0.5\n20\n-0.5\n10\n0.5\n20\n0.5\n0\nENDBLK\n8\n0\n0\nENDSEC\n";

    private static string Leader(string style, string extra = "", string xdata = "") =>
        $"0\nLEADER\n5\n3B\n100\nAcDbEntity\n8\nNOT\n100\nAcDbLeader\n3\n{style}\n{extra}73\n0\n76\n3\n"
        + "10\n0\n20\n0\n30\n0\n10\n10\n20\n10\n30\n0\n10\n20\n20\n10\n30\n0\n"
        + xdata;

    private static DxfDrawing ReadLeader(string leader) => Read(leader, "", ArchTick, DimTables);

    [Fact]
    public void Leader_is_a_line_with_a_filled_arrow_at_its_first_vertex()
    {
        var d = ReadLeader(Leader("ISO-25"));
        Assert.Equal(0, d.UnsupportedEntityCount);
        var line = d.Entities.Single(v => v.Type == "LEADER");
        Assert.Equal([new Point(0, 0), new Point(10, 10), new Point(20, 10)], line.Points);
        var arrow = d.Entities.Single(v => v.Type == "SOLID");
        Assert.Equal(new Point(0, 0), arrow.Points[0]); // ucu ilk köşede
        var back = 2.5 / Math.Sqrt(2); // taban 2,5 birim geride
        Assert.Equal(back, (arrow.Points[1].X + arrow.Points[2].X) / 2, 9);
    }

    [Fact]
    public void Leader_arrow_follows_the_style_block_and_overrides()
    {
        // _ArchTick: ok bloğu ok boyunda (4) ölçeklenip öncü yönünde döndürülür.
        var tick = ReadLeader(Leader("MIMARI")).Entities.Single(v => v.Type == "LWPOLYLINE");
        var (a, b) = (tick.Points[0], tick.Points[1]);
        Assert.Equal(4 * Math.Sqrt(2), Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)), 9);

        // DSTYLE: ok boyu 5 × ölçek 2 = 10; ilk parça (14,1) ok boyunun iki katından kısa: ok çizilmez.
        const string LargeArrowStyle =
            "1001\nACAD\n1000\nDSTYLE\n1002\n{\n1070\n41\n1040\n5.0\n1070\n40\n1040\n2.0\n1002\n}\n";
        Assert.Equal(["LEADER"], ReadLeader(Leader("ISO-25", xdata: LargeArrowStyle)).Entities.Select(v => v.Type));
        // Ok kapalı (71 = 0).
        Assert.Equal(["LEADER"], ReadLeader(Leader("ISO-25", extra: "71\n0\n")).Entities.Select(v => v.Type));
    }
}
