namespace DxfViewer.Api.Dxf;

public static partial class DxfParser
{
    private sealed class Block
    {
        public Point BasePoint { get; init; }

        /// <summary>
        /// Bloğun varlıkları (<see cref="DxfEntity"/>) ve iç içe blok referansları (<see cref="BlockReference"/>):
        /// okunurken dosyadaki, <see cref="Sort"/>'tan sonra çizim sırasıyla.
        /// </summary>
        public List<object> Items { get; } = [];

        /// <summary><see cref="Items"/> ile aynı sırada çizim sırası kimlikleri (bkz. <see cref="SortIdentity"/>).</summary>
        public List<ulong> Keys { get; } = [];

        public int Unsupported { get; set; }

        public void Add(object item, ulong key)
        {
            Items.Add(item);
            Keys.Add(key);
        }

        /// <summary>Katı modelleyici nesnelerini (<see cref="ModelerRef"/>) kenarlarına açar; verisi olmayanlar desteklenmeyen sayılır.</summary>
        public void ResolveModelers(Func<ModelerRef, IReadOnlyList<DxfEntity>?> edges)
        {
            if (!Items.Exists(item => item is ModelerRef))
            {
                return;
            }

            var (items, keys) = (Items.ToArray(), Keys.ToArray());
            Items.Clear();
            Keys.Clear();
            for (var i = 0; i < items.Length; i++)
            {
                if (items[i] is not ModelerRef m)
                {
                    Add(items[i], keys[i]);
                }
                else if (edges(m) is { } parts)
                {
                    foreach (var part in parts)
                    {
                        Add(part, keys[i]);
                    }
                }
                else
                {
                    Unsupported++;
                }
            }
        }

        public void Sort(Dictionary<ulong, ulong> table)
        {
            var order = DrawOrder(Keys, table);
            var items = order.Select(i => Items[i]).ToArray();
            var keys = order.Select(i => Keys[i]).ToArray();
            Items.Clear();
            Items.AddRange(items);
            Keys.Clear();
            Keys.AddRange(keys);
        }
    }

    /// <summary>
    /// INSERT (dizi ekleme dahil), DIMENSION ya da ACAD_TABLE'ın çizdiği blok. Çizgi tipi, kalınlığı ve opaklığı, içerikteki
    /// "bloğa göre" nesnelere geçer; boşsa katmanınkidir.
    /// </summary>
    private sealed record BlockReference(
        string Name,
        string Layer,
        int? Color,
        Point InsertionPoint,
        double ScaleX,
        double ScaleY,
        double Angle,
        int Column,
        int Row,
        double ColumnSpacing,
        double RowSpacing,
        bool MirroredOcs,
        bool IsDimension,
        string? Linetype = null,
        int? Lineweight = null,
        int? Alpha = null
    )
    {
        public DxfTransform Cell(int column, int row, Point basePoint)
        {
            // Ölçü blokları (*D...) dünya koordinatlarında çizilmiştir.
            if (IsDimension)
            {
                return DxfTransform.Identity;
            }

            var t = DxfTransform.ForInsert(
                InsertionPoint,
                ScaleX,
                ScaleY,
                Angle,
                basePoint,
                column * ColumnSpacing,
                row * RowSpacing
            );
            return MirroredOcs ? DxfTransform.MirrorX.Compose(t) : t;
        }
    }

    /// <summary>Kayıt okunmuş ama çizime bir şey eklemiyor (VERTEX, SEQEND, ATTDEF, görünmez ATTRIB, konumsuz OLE2FRAME).</summary>
    private static readonly object Ignored = new();

    /// <summary>Birden çok parçaya açılan kayıt (MULTILEADER, LEADER, OLE2FRAME): varlıklar ve blok referansları, çizim sırasıyla.</summary>
    private sealed record Compound(IReadOnlyList<object> Items);

    /// <summary>
    /// Katı modelleyici nesnesi (REGION, 3DSOLID, BODY): geometrisi AutoCAD 2013 ve sonrasında dosyanın sonlarındaki
    /// ACDSDATA bölümünde, daha eskilerde kaydın içindeki SAT metnindedir; <see cref="ParserState.Build"/>'de kenarlarına açılır.
    /// </summary>
    private sealed record ModelerRef(
        ulong Handle,
        string Layer,
        int? Color,
        string? Linetype = null,
        double? LinetypeScale = null,
        int? Lineweight = null,
        int? Alpha = null
    );

    /// <summary>
    /// Kağıt alanındaki görünüm penceresi kaydı (VIEWPORT): <paramref name="ViewCenter"/> modelde (dünya koordinatı),
    /// <paramref name="Frozen"/> pencerede dondurulmuş katmanların tanıtıcıları, <paramref name="Clip"/> dikdörtgen
    /// olmayan pencerenin kırpma sınırı olan varlığın tanıtıcısı (yoksa 0). <see cref="ParserState.Build"/>'de
    /// <see cref="DxfViewport"/>'a çevrilir.
    /// </summary>
    private sealed record ViewportRef(
        string Layer,
        int? Color,
        int Id,
        Point Center,
        double Width,
        double Height,
        Point ViewCenter,
        double ViewHeight,
        double Twist,
        bool Off,
        IReadOnlyList<string> Frozen,
        ulong Clip
    );

    /// <summary>
    /// Bir kağıt alanının kayıtları (dosyadaki sırayla, çizim sırası kimlikleri ve <see cref="DxfDrawing.Objects"/>
    /// sıralarıyla) ve açıldıkları içerik.
    /// </summary>
    private sealed class PaperSpace
    {
        public List<(object Item, ulong Key, int ObjectIndex)> Items { get; } = [];
        public DxfDrawing Content { get; } = new();
        public List<DxfViewport> Viewports { get; } = [];
    }

    /// <summary>
    /// OBJECTS bölümündeki düzen (LAYOUT): adı, sekme sırası, kağıt alanı bloğunun BLOCK_RECORD tanıtıcısı, kâğıdın
    /// kenarları (kağıt biriminde) ve kağıt biriminin inç olup olmadığı.
    /// </summary>
    private sealed record LayoutInfo(
        string Name,
        int TabOrder,
        string Record,
        (Point Min, Point Max)? Paper,
        bool Inches
    );

    /// <summary>Etkin düzenin kağıt alanı bloğu: ENTITIES'teki 67 bayraklı kayıtlar ona aittir.</summary>
    private const string ActivePaperSpace = "*Paper_Space";

    /// <summary>Kağıt alanı bloğu mu ("*Paper_Space", "*Paper_Space0"…; R12'de "$PAPER_SPACE").</summary>
    private static bool IsPaperSpace(string blockName) =>
        blockName.StartsWith("*Paper_Space", StringComparison.OrdinalIgnoreCase)
        || blockName.StartsWith("$Paper_Space", StringComparison.OrdinalIgnoreCase);

    /// <summary>Ölçü stili: ok boyu (DIMASZ), genel ölçek (DIMSCALE) ve öncü ok bloğu (DIMLDRBLK, BLOCK_RECORD tanıtıcısı).</summary>
    private sealed record DimStyle(double ArrowSize, double Scale, string? LeaderArrow);

    /// <summary>MULTILEADER'ın bir öncüsü: çizgiler (ilk noktası ok ucu), son öncü noktası ve kırık (dogleg).</summary>
    private sealed class LeaderData
    {
        public Point? Last { get; set; }
        public Point Dogleg { get; set; }
        public double DoglegLength { get; set; }
        public List<List<Point>> Lines { get; } = [];
    }
}
