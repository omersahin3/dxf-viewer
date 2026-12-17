using System.Buffers.Binary;
using System.Text;

namespace DxfViewer.Api.Dxf;

/// <summary>
/// Örnek OLE nesnesinin ikili verisi: AutoCAD'in 128 baytlık başlığı ve OLE bileşik belgesi (CFB). Belgenin
/// "\x02OlePres000" akışında WMF önizleme resmi vardır; Excel'den yapıştırılan tablo AutoCAD'de bu resimle görünür.
/// Biçimler: MS-CFB (bileşik belge), MS-OLEDS (sunum akışı), MS-WMF (resim).
/// </summary>
public static class OleData
{
    /// <summary>OLE2FRAME verisi: çerçevenin dört köşesini (sol üst, sağ üst, sağ alt, sol alt) taşıyan başlık + belge.</summary>
    public static byte[] Frame(double left, double top, double right, double bottom, byte[] wmf)
    {
        var header = new byte[128];
        header[0] = 0x80;
        header[1] = 0x55;
        double[] corners = [left, top, 0, right, top, 0, right, bottom, 0, left, bottom, 0];
        for (var i = 0; i < corners.Length; i++)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(header.AsSpan(2 + 8 * i), corners[i]);
        }

        return [.. header, .. Cfb(("\u0001CompObj", new byte[40]), ("\u0002OlePres000", Presentation(wmf)))];
    }

    /// <summary>OLE sunum akışı: pano biçimi 14 (verisi WMF), hedef aygıt yok, içerik görünüşü.</summary>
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
    /// Bileşik belge (CFB sürüm 3, 512 baytlık sektörler; sektör 0 FAT). Kesme boyundan (4096) küçük akışlar kök
    /// girdisinin mini akışındadır (64 baytlık parçalar). Dizin ağacı kurulmaz: girdiler sırayla okunabilir.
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
        var miniFatStart = Allocate([.. miniFat.SelectMany(BitConverter.GetBytes)]);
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

    /// <summary>Türkçe metnin Windows-1254 baytları (WMF yazıları karakter kümesi 162 ile bu kod sayfasındadır).</summary>
    public static byte[] Cp1254(string text) =>
        [
            .. text.Select(c =>
                c switch
                {
                    'ç' => (byte)0xE7,
                    'Ç' => (byte)0xC7,
                    'ğ' => (byte)0xF0,
                    'Ğ' => (byte)0xD0,
                    'ı' => (byte)0xFD,
                    'İ' => (byte)0xDD,
                    'ö' => (byte)0xF6,
                    'Ö' => (byte)0xD6,
                    'ş' => (byte)0xFE,
                    'Ş' => (byte)0xDE,
                    'ü' => (byte)0xFC,
                    'Ü' => (byte)0xDC,
                    '²' => (byte)0xB2,
                    _ => c < 128 ? (byte)c : (byte)'?',
                }
            ),
        ];

    /// <summary>WMF (MS-WMF) yazıcısı: 9 sözcüklük başlık, kayıtlar (sözcük sayısı, işlev, parametreler) ve dosya sonu kaydı.</summary>
    public sealed class Wmf
    {
        private readonly List<byte> _records = [];

        public Wmf Record(ushort function, params short[] words) =>
            Raw(function, [.. words.SelectMany(BitConverter.GetBytes)]);

        public Wmf Raw(ushort function, byte[] parameters)
        {
            var padded = parameters.Length % 2 == 0 ? parameters : [.. parameters, 0];
            _records.AddRange(BitConverter.GetBytes((uint)(3 + padded.Length / 2)));
            _records.AddRange(BitConverter.GetBytes(function));
            _records.AddRange(padded);
            return this;
        }

        /// <summary>Pencere: SETMAPMODE (MM_ANISOTROPIC), başlangıç (0, 0) ve boyut; çerçeve bu pencereye oturur.</summary>
        public Wmf Window(short width, short height) =>
            Record(0x0103, 8).Record(0x020B, 0, 0).Record(0x020C, height, width);

        private static byte[] ColorRef(int rgb) => [(byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 0];

        /// <summary>CREATEBRUSHINDIRECT: düz fırça (nesne tablosunun ilk boş yerine).</summary>
        public Wmf Brush(int rgb) => Raw(0x02FC, [0, 0, .. ColorRef(rgb), 0, 0]);

        /// <summary>CREATEPENINDIRECT: kalem (biçim 0 düz, genişlik birim).</summary>
        public Wmf Pen(short width, int rgb) =>
            Raw(0x02FA, [0, 0, .. BitConverter.GetBytes(width), 0, 0, .. ColorRef(rgb)]);

        /// <summary>CREATEFONTINDIRECT: yükseklik (eksi: harf yüksekliği), kalınlık (400 normal, 700 kalın), karakter kümesi, aile.</summary>
        public Wmf Font(short height, short weight, byte charset, string face)
        {
            var f = new byte[50];
            BinaryPrimitives.WriteInt16LittleEndian(f.AsSpan(0), height);
            BinaryPrimitives.WriteInt16LittleEndian(f.AsSpan(8), weight);
            f[13] = charset;
            Encoding.ASCII.GetBytes(face).CopyTo(f, 18);
            return Raw(0x02FB, f);
        }

        /// <summary>SELECTOBJECT: nesne tablosundaki nesneyi seçer. DELETEOBJECT yerini boşaltır.</summary>
        public Wmf Select(short index) => Record(0x012D, index);

        public Wmf Delete(short index) => Record(0x01F0, index);

        /// <summary>PATBLT ile seçili fırçayla dolu dikdörtgen.</summary>
        public Wmf Fill(short x, short y, short width, short height) =>
            Record(0x061D, unchecked((short)0x0021), 0x00F0, height, width, y, x);

        public Wmf Line(short x1, short y1, short x2, short y2) => Record(0x0214, y1, x1).Record(0x0213, y2, x2);

        public Wmf TextColor(int rgb) => Raw(0x0209, ColorRef(rgb));

        /// <summary>SETTEXTALIGN: 0 sol üst, 6 orta üst (TA_CENTER), 2 sağ üst (TA_RIGHT).</summary>
        public Wmf TextAlign(short align) => Record(0x012E, align);

        public Wmf Text(short x, short y, string text)
        {
            var bytes = Cp1254(text);
            var even = bytes.Length % 2 == 0 ? bytes : [.. bytes, 0];
            return Raw(
                0x0A32,
                [
                    .. BitConverter.GetBytes(y),
                    .. BitConverter.GetBytes(x),
                    .. BitConverter.GetBytes((short)bytes.Length),
                    0,
                    0,
                    .. even,
                ]
            );
        }

        public byte[] Build()
        {
            var records = _records.Concat(BitConverter.GetBytes(3u)).Concat(BitConverter.GetBytes((ushort)0)).ToArray();
            var header = new byte[18];
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(0), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(2), 9);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), 0x300);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(6), (uint)(header.Length + records.Length) / 2);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(10), 8);
            return [.. header, .. records];
        }
    }
}
