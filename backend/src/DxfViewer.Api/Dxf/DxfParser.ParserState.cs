using System.Text;

namespace DxfViewer.Api.Dxf;

public static partial class DxfParser
{
    private sealed class ParserState
    {
        public DxfDrawing Drawing { get; } = new();
        public Dictionary<string, Block> Blocks { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Model alanı kayıtları (dosyadaki sırayla), çizim sırası kimlikleri ve <see cref="DxfDrawing.Objects"/> sıraları.
        /// Dosya sonunda (<see cref="Build"/>) sıralanıp açılır: sıra tabloları OBJECTS bölümündedir, BLOCKS bölümü de
        /// ENTITIES'ten sonra gelebilir.
        /// </summary>
        public List<(object Item, ulong Key, int ObjectIndex)> Model { get; } = [];

        /// <summary>Kağıt alanları, blok adına göre ("*Paper_Space" etkin düzeninki).</summary>
        public Dictionary<string, PaperSpace> PaperSpaces { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>OBJECTS bölümündeki düzenler (LAYOUT), dosyadaki sırayla.</summary>
        public List<LayoutInfo> Layouts { get; } = [];

        /// <summary>LAYER tanıtıcısı → katman adı; görünüm penceresinde dondurulan katmanlar tanıtıcıyla anılır.</summary>
        public Dictionary<string, string> LayerHandles { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>BLOCK_RECORD tanıtıcısı → blok adı; MULTILEADER ok ve içerik blokları tanıtıcıyla anılır.</summary>
        public Dictionary<string, string> BlockNames { get; } = new(StringComparer.OrdinalIgnoreCase);

        public PaperSpace PaperSpaceOf(string blockName)
        {
            if (!PaperSpaces.TryGetValue(blockName, out var space))
            {
                PaperSpaces[blockName] = space = new PaperSpace();
            }

            return space;
        }

        /// <summary>BLOCK_RECORD tanıtıcısı → çizim sırası tablosu (varlık tanıtıcısı → sıralama tanıtıcısı).</summary>
        public Dictionary<string, Dictionary<ulong, ulong>> SortTables { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Yazı stilleri: ada (yazılar, ham hâliyle) ve tanıtıcıya (MULTILEADER) göre.</summary>
        public Dictionary<string, TextStyle> Styles { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, TextStyle> StylesByHandle { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, DimStyle> DimStyles { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Katı modelleyici nesnesinin tanıtıcısı → kenarları (ACDSDATA bölümünden).</summary>
        public Dictionary<ulong, List<Point[]>> ModelerEdges { get; } = [];
        private readonly Dictionary<string, string> _fontNames = new(StringComparer.Ordinal);

        private readonly Dictionary<string, string> _alignments = new(StringComparer.Ordinal);

        /// <summary>Paragraf hizası dizgisi, tek örnek olarak.</summary>
        public string? Alignment(string? value) =>
            value is null ? null
            : _alignments.TryGetValue(value, out var shared) ? shared
            : _alignments[value] = value;

        /// <summary>
        /// Yazı tipi adı: çözülür (<paramref name="decoded"/> ise çözülmüş gelir), Windows'un eski dil ekleri
        /// ("Arial Tur") atılır, yazım hataları ve SHX'in aile adı olarak yazılması düzeltilir (<see cref="FontNames"/>)
        /// ve tek örnek tutulur.
        /// </summary>
        public string? FontName(string? raw, bool decoded = false)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            var key = decoded ? "\0" + raw : raw;
            if (_fontNames.TryGetValue(key, out var shared))
            {
                return shared;
            }

            return _fontNames[key] = FontNames.Canonical(
                CharsetSuffix.Replace((decoded ? raw : Decode(raw)).Trim(), "")
            );
        }

        public List<(int Code, string Value)> Fields { get; } = [];

        /// <summary>Son okunan kaydın 1 ve 3 kodlu metinleri, kırpılmadan (bkz. <see cref="PairReader.RawValue"/>).</summary>
        public List<(int Code, string Value)> RawText { get; } = [];
        public List<(int Code, string Value)> Vertex { get; } = [];
        private readonly Dictionary<string, string> _layerNames = new(StringComparer.Ordinal);
        private readonly HashSet<Block> _expanding = [];

        /// <summary>2007 öncesi dosyalarda metinlerin kod sayfası ($DWGCODEPAGE); bildirilmemişse Türkçe Windows (1254).</summary>
        public Encoding CodePage { get; private set; } = FindCodePage(null);

        public void DetermineEncoding()
        {
            if (Drawing.Header.TryGetValue("$DWGCODEPAGE", out var k) && k.Count > 0)
            {
                CodePage = FindCodePage(k[0].Value);
            }
        }

        /// <summary>
        /// Latin-1 olarak okunmuş ham metni çözer. ASCII metin olduğu gibi döner; diğerleri önce UTF-8 olarak denenir
        /// (AutoCAD 2007 ve sonrası UTF-8 yazar, eski biçimde UTF-8 yazan programlar da vardır), geçersizse kod
        /// sayfasıyla çözülür. AutoCAD'in kod sayfasında olmayan karakterler için yazdığı \U+XXXX kaçışları da çevrilir.
        /// </summary>
        public string Decode(string raw)
        {
            var s = raw;
            if (s.AsSpan().IndexOfAnyExceptInRange('\0', '\x7f') >= 0)
            {
                var bytes = Encoding.Latin1.GetBytes(s);
                try
                {
                    s = StrictUtf8.GetString(bytes);
                }
                catch (DecoderFallbackException)
                {
                    s = CodePage.GetString(bytes);
                }
            }
            return s.Contains("\\U+", StringComparison.OrdinalIgnoreCase)
                ? UnicodeEscape.Replace(s, m => char.ConvertFromUtf32(Convert.ToInt32(m.Groups[1].Value, 16)))
                : s;
        }

        private readonly Dictionary<string, string> _typeNames = new(StringComparer.Ordinal);

        /// <summary>Nesne türü adı (büyük harf), tek örnek olarak.</summary>
        public string TypeName(string raw)
        {
            if (_typeNames.TryGetValue(raw, out var shared))
            {
                return shared;
            }

            return _typeNames[raw] = raw.ToUpperInvariant();
        }

        /// <summary>Katman adları milyonlarca varlıkta tekrarlanır; her ad bir kez çözülür ve tek örnek tutulur.</summary>
        public string Layer(string name)
        {
            if (_layerNames.TryGetValue(name, out var shared))
            {
                return shared;
            }

            var decoded = Decode(name);
            _layerNames[name] = decoded;
            return decoded;
        }

        /// <summary>Çizgi tipi adı (çözülmüş, tek örnek): "katmana göre" (ByLayer) ya da boşsa null; ByBlock ve Continuous tek yazımla.</summary>
        public string? LinetypeName(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw) || raw.Equals("ByLayer", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (raw.Equals("ByBlock", StringComparison.OrdinalIgnoreCase))
            {
                return "ByBlock";
            }

            if (raw.Equals("Continuous", StringComparison.OrdinalIgnoreCase))
            {
                return "Continuous";
            }

            return Layer(raw);
        }

        private Dictionary<string, DxfLayer>? _layersByName;

        /// <summary>Adı verilen katman (katman tablosu okunduktan sonra, blok açılırken sorulur); yoksa null.</summary>
        private DxfLayer? LayerOf(string layer)
        {
            _layersByName ??= Drawing
                .Layers.GroupBy(k => k.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            return _layersByName.GetValueOrDefault(layer);
        }

        /// <summary>Katmanın çizgi tipi.</summary>
        public string? LayerLinetype(string layer) => LayerOf(layer)?.Linetype;

        /// <summary>Katmanın çizgi kalınlığı; tanımsızsa varsayılan (-3).</summary>
        public int LayerLineweight(string layer) => LayerOf(layer)?.Lineweight ?? DefaultLineweight;

        /// <summary>Katmanın opaklığı; tanımsızsa opak (255).</summary>
        public int LayerAlpha(string layer) => LayerOf(layer)?.Alpha ?? Opaque;

        /// <summary>Kesikli çizilen (deseni olan) çizgi tipi mi.</summary>
        public bool Dashed(string? linetype) => linetype is not null && Drawing.Linetypes.ContainsKey(linetype);

        /// <summary>Açılan varlıkların eklendiği çizim: model alanı ya da açılmakta olan kağıt alanının içeriği.</summary>
        private DxfDrawing? _target;
        private DxfDrawing Target => _target ?? Drawing;

        /// <summary>Bütün alanlarda eklenen varlık ve açılan blok referansı sayısı (sınırlar çizimin tamamı içindir).</summary>
        private int _added,
            _references;

        public void Add(DxfEntity v)
        {
            if (++_added > MaxEntities)
            {
                throw new DxfException(
                    $"Çizim çok büyük: bloklar açıldığında {MaxEntities:N0} varlık sınırı aşılıyor.",
                    $"The drawing is too large: with blocks expanded it exceeds the limit of {MaxEntities:N0} entities."
                );
            }

            Target.Entities.Add(v);
        }

        /// <summary>
        /// Referansı <paramref name="outer"/> dönüşümüyle açar; 0 katmanı, BYBLOCK renk, çizgi tipi, çizgi kalınlığı ve
        /// opaklık dıştaki referanstan alınır. Referansın çizgi tipi, kalınlığı ya da opaklığı "katmana göre" ise
        /// katmanınki geçer. Kesikli çizilen nesnelerin çizgi tipi ölçeği blok ölçeğiyle büyür (desen bloğun içinde
        /// üretilip dönüştürülür); çizgi kalınlığı ise ekranda (ve kâğıtta) sabittir, ölçekle değişmez. Opaklıklar
        /// çarpılmaz: AutoCAD'deki gibi blok, yalnızca "bloğa göre" nesnelerini saydamlaştırır.
        /// </summary>
        public void Expand(
            BlockReference r,
            DxfTransform outer,
            string outerLayer,
            int? outerColor,
            string? outerLinetype,
            int outerLineweight,
            int outerAlpha,
            int depth
        )
        {
            if (!Blocks.TryGetValue(r.Name, out var block))
            {
                Target.UnsupportedEntityCount++;
                return;
            }
            if (depth >= MaxBlockDepth || !_expanding.Add(block))
            {
                throw new DxfException(
                    $"'{r.Name}' bloğu kendini içeriyor ya da {MaxBlockDepth} düzeyden derin iç içe.",
                    $"The block '{r.Name}' contains itself or is nested deeper than {MaxBlockDepth} levels."
                );
            }

            Target.UnsupportedEntityCount += block.Unsupported;
            var layer = r.Layer == "0" ? outerLayer : r.Layer;
            var color = r.Color == 0 ? outerColor : r.Color;
            var linetype = r.Linetype switch
            {
                null => LayerLinetype(layer),
                "ByBlock" => outerLinetype,
                var name => name,
            };
            var lineweight = r.Lineweight switch
            {
                null => LayerLineweight(layer),
                ByBlockLineweight => outerLineweight,
                var w => w.Value,
            };
            var alpha = r.Alpha switch
            {
                null => LayerAlpha(layer),
                ByBlockAlpha => outerAlpha,
                var a => a.Value,
            };
            for (var row = 0; row < r.Row; row++)
            {
                for (var column = 0; column < r.Column; column++)
                {
                    // Boş blokların iç içe dizileri varlık eklemeden de çok uzun sürebilir; açılan referanslar da sınırlanır.
                    Target.BlockReferenceCount++;
                    if (++_references > MaxEntities)
                    {
                        throw new DxfException(
                            $"Çizim çok büyük: {MaxEntities:N0}'den fazla blok referansı açılıyor.",
                            $"The drawing is too large: more than {MaxEntities:N0} block references are expanded."
                        );
                    }

                    var t = outer.Compose(r.Cell(column, row, block.BasePoint));
                    var lineScale = Math.Sqrt(Math.Abs(t.Determinant));
                    foreach (var item in block.Items)
                    {
                        if (item is DxfEntity v)
                        {
                            var entityLayer = v.Layer == "0" ? layer : v.Layer;
                            var entityLinetype = v.Linetype == "ByBlock" ? linetype : v.Linetype;
                            Add(
                                Transform(v, t) with
                                {
                                    Layer = entityLayer,
                                    Color = v.Color == 0 ? color : v.Color,
                                    Linetype = entityLinetype,
                                    Lineweight = v.Lineweight == ByBlockLineweight ? lineweight : v.Lineweight,
                                    // Katmanınkiyle aynı opaklık tutulmaz (ölçü bloklarındaki binlerce "bloğa göre" nesne).
                                    Alpha =
                                        v.Alpha == ByBlockAlpha
                                            ? (alpha == LayerAlpha(entityLayer) ? null : alpha)
                                            : v.Alpha,
                                    LinetypeScale =
                                        Stroked(v.Type) && Dashed(entityLinetype ?? LayerLinetype(entityLayer))
                                            ? LinetypeScaleOrNull((v.LinetypeScale ?? 1) * lineScale)
                                            : null,
                                }
                            );
                        }
                        else if (item is BlockReference inner)
                        {
                            Expand(inner, t, layer, color, linetype, lineweight, alpha, depth + 1);
                        }
                    }
                }
            }

            _expanding.Remove(block);
        }

        /// <summary>Katı modelleyici nesnesinin kenarları: doğrular ve yaylar; verisi yoksa ya da okunamadıysa null.</summary>
        private IReadOnlyList<DxfEntity>? Modeler(ModelerRef m) =>
            ModelerEdges.TryGetValue(m.Handle, out var edges)
                ? edges
                    .Select(n => new DxfEntity
                    {
                        Type = n.Length == 2 ? "LINE" : "ELLIPSE",
                        Layer = m.Layer,
                        Color = m.Color,
                        Points = n,
                        Linetype = m.Linetype,
                        LinetypeScale = m.LinetypeScale,
                        Lineweight = m.Lineweight,
                        Alpha = m.Alpha,
                    })
                    .ToArray()
                : null;

        /// <summary>
        /// Blokları, model alanını ve kağıt alanlarını çizim sırasına dizer; model alanını ve kağıt alanlarını açar,
        /// nesnelerin varlık aralıklarını yazar ve kağıt alanlarını düzenlere bağlar.
        /// </summary>
        public void Build()
        {
            foreach (var block in Blocks.Values)
            {
                block.ResolveModelers(Modeler);
            }

            Dictionary<ulong, ulong>? modelTable = null;
            var paperTables = new Dictionary<string, Dictionary<ulong, ulong>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (record, table) in SortTables)
            {
                if (!BlockNames.TryGetValue(record, out var name))
                {
                    continue;
                }

                if (name.Equals("*Model_Space", StringComparison.OrdinalIgnoreCase))
                {
                    modelTable = table;
                }
                else if (IsPaperSpace(name))
                {
                    paperTables[name] = table;
                }
                else if (Blocks.TryGetValue(name, out var block))
                {
                    block.Sort(table);
                }
            }

            Lay(Model, modelTable, viewport: null);
            Model.Clear();

            foreach (var (name, space) in PaperSpaces)
            {
                _target = space.Content;
                // İlk görünüm penceresi (dosyadaki sırayla) kağıt alanının kendi görünümüdür; kimliği (69) yalnızca
                // etkin düzende güvenilirdir (orada 1'dir, öteki düzenlerde bütün pencerelerinki 0 olabilir).
                var first = space.Items.Find(m => m.Item is ViewportRef).Item;
                Lay(space.Items, paperTables.GetValueOrDefault(name), v =>
                {
                    if (
                        v.Off
                        || v.Id == 1
                        || ReferenceEquals(v, first) && v.Id == 0
                        || v.ViewHeight <= 0
                        || v.Width <= 0
                        || v.Height <= 0
                    )
                    {
                        return;
                    }

                    var clip = v.Clip != 0 ? ClipBoundary(space, v.Clip) : null;
                    var order = space.Content.Entities.Count;
                    // Dikdörtgen pencerenin çerçevesi pencerenin katmanında çizilir; kırpılmış pencerenin çerçevesi
                    // kırpma sınırı olan varlığın kendisidir.
                    if (clip is null)
                    {
                        double x1 = v.Center.X - v.Width / 2,
                            x2 = v.Center.X + v.Width / 2,
                            y1 = v.Center.Y - v.Height / 2,
                            y2 = v.Center.Y + v.Height / 2;
                        Add(
                            new DxfEntity
                            {
                                Type = "LWPOLYLINE",
                                Layer = v.Layer,
                                Color = v.Color,
                                IsClosed = true,
                                Points = new Point[] { new(x1, y1), new(x2, y1), new(x2, y2), new(x1, y2) },
                            }
                        );
                    }
                    var frozen = v
                        .Frozen.Select(h => LayerHandles.GetValueOrDefault(h))
                        .OfType<string>()
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToArray();
                    space.Viewports.Add(
                        new DxfViewport(
                            v.Center,
                            v.Width,
                            v.Height,
                            v.ViewCenter,
                            v.Height / v.ViewHeight,
                            v.Twist,
                            frozen,
                            clip,
                            order
                        )
                    );
                });
                _target = null;
                space.Items.Clear();
            }

            // Düzenler sekme sırasıyla; LAYOUT nesnesi olmayan kağıt alanı (R12 gibi) "Kağıt alanı" adıyla sona eklenir.
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void AddLayout(string name, int tabOrder, PaperSpace space, (Point, Point)? paper, bool inches)
            {
                if (space.Content.Entities.Count == 0 && space.Viewports.Count == 0)
                {
                    return;
                }

                var layout = new DxfLayout
                {
                    Name = name,
                    TabOrder = tabOrder,
                    Paper = paper,
                    Inches = inches,
                    Content = space.Content,
                };
                layout.Viewports.AddRange(space.Viewports);
                Drawing.Layouts.Add(layout);
            }
            foreach (var info in Layouts.OrderBy(l => l.TabOrder))
            {
                if (
                    BlockNames.TryGetValue(info.Record, out var name)
                    && PaperSpaces.TryGetValue(name, out var space)
                    && used.Add(name)
                )
                {
                    AddLayout(info.Name, info.TabOrder, space, info.Paper, info.Inches);
                }
            }

            foreach (var (name, space) in PaperSpaces)
            {
                if (used.Add(name))
                {
                    AddLayout("Kağıt alanı", int.MaxValue, space, null, false);
                }
            }
        }

        /// <summary>
        /// Kayıtları çizim sırasıyla geçerli hedefe (<see cref="Target"/>) açar ve nesnelerinin varlık aralıklarını yazar.
        /// Görünüm pencereleri, sıraları geldiğinde <paramref name="viewport"/>'a verilir.
        /// </summary>
        private void Lay(
            List<(object Item, ulong Key, int ObjectIndex)> items,
            Dictionary<ulong, ulong>? table,
            Action<ViewportRef>? viewport
        )
        {
            var target = Target;
            foreach (var i in DrawOrder(items.Select(m => m.Key).ToArray(), table))
            {
                var (item, _, objectIndex) = items[i];
                var start = target.Entities.Count;
                switch (item)
                {
                    case DxfEntity v:
                        Add(v);
                        break;
                    case Compound g:
                        foreach (var part in g.Items)
                        {
                            if (part is DxfEntity pv)
                            {
                                Add(pv);
                            }
                            // Dosyada tanımı olmayan ok bloğu çizilmez (desteklenmeyen sayılmaz).
                            else if (part is BlockReference pr && Blocks.ContainsKey(pr.Name))
                            {
                                Expand(pr, DxfTransform.Identity, "0", null, null, DefaultLineweight, Opaque, 0);
                            }
                        }

                        break;
                    case BlockReference r:
                        Expand(r, DxfTransform.Identity, "0", null, null, DefaultLineweight, Opaque, 0);
                        break;
                    case ModelerRef m:
                        if (Modeler(m) is { } parts)
                        {
                            foreach (var part in parts)
                            {
                                Add(part);
                            }
                        }
                        else
                        {
                            target.UnsupportedEntityCount++;
                        }

                        break;
                    case ViewportRef v:
                        viewport?.Invoke(v);
                        break;
                }
                target.Objects[objectIndex] = target.Objects[objectIndex] with
                {
                    Start = start,
                    Count = target.Entities.Count - start,
                };
            }
        }

        /// <summary>
        /// Dikdörtgen olmayan görünüm penceresinin kırpma çokgeni: kağıt alanındaki sınır varlığının (kapalı çoklu çizgi,
        /// çember, elips, eğri…) noktaları; bulunamazsa ya da alan çevrelemiyorsa null (pencere dikdörtgen kırpılır).
        /// </summary>
        private static IReadOnlyList<Point>? ClipBoundary(PaperSpace space, ulong handle)
        {
            if (space.Items.Find(m => m.Key == handle && m.Item is DxfEntity).Item is not DxfEntity v)
            {
                return null;
            }

            if (v.Type == "CIRCLE" && v.Radius is > 0 and var r && v.Points.Count > 0)
            {
                var circle = new List<Point>();
                DxfGeometry.AddArc(
                    circle,
                    v.Points[0],
                    new Point(r, 0),
                    new Point(0, r),
                    0,
                    2 * Math.PI,
                    includeEnd: false
                );
                return circle;
            }
            return v.Points.Count >= 3 && v.Type is "LWPOLYLINE" or "POLYLINE" or "ELLIPSE" or "SPLINE"
                ? v.Points
                : null;
        }
    }
}
