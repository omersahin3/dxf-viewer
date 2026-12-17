using System.IO.Compression;
using System.Text;

namespace DxfViewer.Api.Dxf;

/// <summary>
/// Ayrıştırılmış çizimin sıkıştırılmış ikili biçimi: yüzlerce MB'lık DXF'in yeniden ayrıştırılması yerine diskten
/// birkaç saniyede yüklenmesi için türetilmiş veri. Tür, katman ve desen adları bir ad tablosunda tutulur; okunan
/// çizimde de tek örnek olarak paylaşılırlar.
/// </summary>
public static class DxfBinary
{
    /// <summary>
    /// Biçim ve ayrıştırıcı sürümü. Ayrıştırıcının ürettiği çizim değiştiğinde (yeni varlık türü, düzeltme) artırılır;
    /// eski sürümle yazılmış kayıtlar okunmaz, çizim yeniden ayrıştırılır.
    /// </summary>
    public const int Version = 33; // 2: SPLINE; 3: model alanı nesneleri (sürüm karşılaştırması); 4: içerik özetinde koordinat yok; 5: MULTILEADER, yazı bağlantı noktası; 6: yazı genişliği; 7: WIPEOUT, çizim sırası (SORTENTSTABLE); 8: yazı genişlik çarpanı; 9: yazı tipi; 10: MTEXT gömülü nesne bölümü okunmaz; 11: MTEXT başındaki \H yükseklik kodu; 12: ters yazı, alan bayrakları değişken uzunlukta; 13: REGION/3DSOLID kenarları (ACIS), LEADER; 14: MTEXT paragraf hizası; 15: MTEXT paragraf girintisi ve sekmeleri; 16: yazının ortasındaki biçim kodları (bölümler); 17: çizgi tipleri; 18: çizgi kalınlıkları; 19: gerçek renk; 20: çoklu çizgi genişliği; 21: tarama desen çizgileri; 22: saydamlık; 23: nesnenin blok adı; 24: kağıt alanı düzenleri; 25: degrade dolgular; 26: SHX yazı tipi adları; 27: karmaşık çizgi tiplerinin şekil ve yazıları; 28: genişletilmiş (\px) paragraf girintileri yükseklik katı; 29: yazı tipi adlarının düzeltilmesi; 30: 2013 öncesi bölge ve katıların SAT kenarları; 31: OLE nesnelerinin önizleme resmi; 32: AutoCAD tabloları (ACAD_TABLE), yay uzunluğu ve kırık yarıçap ölçüleri; 33: boşluksuz karmaşık çizgi tipleri (TRACKS)

    private const uint Magic = 0x46584445; // "EDXF"

    [Flags]
    private enum Field : uint
    {
        Color = 1,
        IsClosed = 2,
        Radius = 4,
        StartAngle = 8,
        EndAngle = 16,
        Text = 32,
        Height = 64,
        Angle = 128,
        Rings = 256,
        Pattern = 512,
        Attachment = 1024,
        Width = 2048,
        WidthFactor = 4096,
        Font = 8192,
        Bold = 16384,
        Italic = 32768,
        Backward = 65536,
        Alignment = 131072,
        Paragraphs = 262144,
        Spans = 524288,
        Linetype = 1048576,
        LinetypeScale = 2097152,
        Lineweight = 4194304,
        Widths = 8388608,
        PatternLines = 16777216,
        Alpha = 33554432,
        Gradient = 67108864,
    }

    /// <summary>
    /// Biçim: imza, sürüm ve açılmış yükün uzunluğu sıkıştırılmadan; ardından Brotli ile sıkıştırılmış yük. Uzunluk,
    /// okurken yükü tek seferde belleğe açmak içindir (akış üzerinde milyonlarca küçük okuma çok daha yavaştır).
    /// </summary>
    public static void Write(DxfDrawing c, Stream target)
    {
        var payload = new MemoryStream();
        using (var w = new BinaryWriter(payload, Encoding.UTF8, leaveOpen: true))
        {
            WritePayload(c, w);
        }

        using (var b = new BinaryWriter(target, Encoding.UTF8, leaveOpen: true))
        {
            b.Write(Magic);
            b.Write(Version);
            b.Write(payload.Length);
        }
        payload.Position = 0;
        using var z = new BrotliStream(target, CompressionLevel.Fastest, leaveOpen: true);
        payload.CopyTo(z);
    }

    private static void WritePayload(DxfDrawing c, BinaryWriter w)
    {
        NullableString(w, c.Version);
        w.Write(c.UnsupportedEntityCount);
        w.Write(c.BlockReferenceCount);

        w.Write(c.Header.Count);
        foreach (var (name, values) in c.Header)
        {
            w.Write(name);
            w.Write(values.Count);
            foreach (var (code, value) in values)
            {
                w.Write(code);
                w.Write(value);
            }
        }
        w.Write(c.Layers.Count);
        foreach (var k in c.Layers)
        {
            w.Write(k.Name);
            w.Write(k.Color);
            w.Write(k.IsOff);
            w.Write(k.IsFrozen);
            NullableString(w, k.Linetype);
            w.Write((short)(k.Lineweight ?? -1));
            w.Write((short)(k.Alpha ?? -1));
        }
        w.Write(c.Linetypes.Count);
        foreach (var (name, pattern) in c.Linetypes)
        {
            w.Write(name);
            w.Write7BitEncodedInt(pattern.Length);
            foreach (var e in pattern)
            {
                w.Write(e);
            }
        }
        w.Write(c.LinetypeShapes.Count);
        foreach (var (name, shapes) in c.LinetypeShapes)
        {
            w.Write(name);
            w.Write7BitEncodedInt(shapes.Length);
            foreach (var s in shapes)
            {
                w.Write7BitEncodedInt(s.Element);
                w.Write(s.X);
                w.Write(s.Y);
                w.Write(s.Rotation);
                w.Write(s.Absolute);
                w.Write(s.Scale);
                w.Write(s.Shape ?? -1);
                NullableString(w, s.File);
                NullableString(w, s.Text);
                w.Write(s.Height);
                w.Write(s.WidthFactor);
                NullableString(w, s.Font);
            }
        }

        var names = new Dictionary<string, int>(StringComparer.Ordinal);
        int NameIndex(string s)
        {
            if (!names.TryGetValue(s, out var i))
            {
                names[s] = i = names.Count;
            }

            return i;
        }
        foreach (var v in c.Entities.Concat(c.Layouts.SelectMany(l => l.Content.Entities)))
        {
            NameIndex(v.Type);
            NameIndex(v.Layer);
            if (v.Pattern is { } d)
            {
                NameIndex(d);
            }

            if (v.Font is { } f)
            {
                NameIndex(f);
            }

            if (v.Alignment is { } al)
            {
                NameIndex(al);
            }

            if (v.Spans is { } sp)
            {
                foreach (var s in sp)
                {
                    if (s.Font is { } sf)
                    {
                        NameIndex(sf);
                    }
                }
            }

            if (v.Linetype is { } lt)
            {
                NameIndex(lt);
            }

            if (v.Gradient is { } gr)
            {
                NameIndex(gr.Name);
            }
        }
        foreach (var o in c.Objects.Concat(c.Layouts.SelectMany(l => l.Content.Objects)))
        {
            NameIndex(o.Type);
            if (o.BlockName is { } b)
            {
                NameIndex(b);
            }
        }
        w.Write(names.Count);
        foreach (var name in names.OrderBy(a => a.Value).Select(a => a.Key))
        {
            w.Write(name);
        }

        WriteEntities(w, c.Entities, names);
        WriteObjects(w, c.Objects, names);

        w.Write(c.Layouts.Count);
        foreach (var l in c.Layouts)
        {
            w.Write(l.Name);
            w.Write(l.TabOrder);
            w.Write(l.Inches);
            w.Write(l.Paper is not null);
            if (l.Paper is var (min, max))
            {
                w.Write(min.X);
                w.Write(min.Y);
                w.Write(max.X);
                w.Write(max.Y);
            }
            w.Write(l.Content.UnsupportedEntityCount);
            w.Write(l.Content.BlockReferenceCount);
            WriteEntities(w, l.Content.Entities, names);
            WriteObjects(w, l.Content.Objects, names);
            w.Write7BitEncodedInt(l.Viewports.Count);
            foreach (var v in l.Viewports)
            {
                w.Write(v.Center.X);
                w.Write(v.Center.Y);
                w.Write(v.Width);
                w.Write(v.Height);
                w.Write(v.ViewCenter.X);
                w.Write(v.ViewCenter.Y);
                w.Write(v.Scale);
                w.Write(v.Twist);
                w.Write7BitEncodedInt(v.Order);
                w.Write7BitEncodedInt(v.FrozenLayers.Count);
                foreach (var layer in v.FrozenLayers)
                {
                    w.Write(layer);
                }

                w.Write7BitEncodedInt(v.Clip?.Count ?? 0);
                foreach (var n in v.Clip ?? [])
                {
                    w.Write(n.X);
                    w.Write(n.Y);
                }
            }
        }
    }

    private static void WriteEntities(BinaryWriter w, List<DxfEntity> entities, Dictionary<string, int> names)
    {
        w.Write(entities.Count);
        foreach (var v in entities)
        {
            var fields =
                (v.Color is null ? 0 : Field.Color)
                | (v.IsClosed ? Field.IsClosed : 0)
                | (v.Radius is null ? 0 : Field.Radius)
                | (v.StartAngle is null ? 0 : Field.StartAngle)
                | (v.EndAngle is null ? 0 : Field.EndAngle)
                | (v.Text is null ? 0 : Field.Text)
                | (v.Height is null ? 0 : Field.Height)
                | (v.Angle is null ? 0 : Field.Angle)
                | (v.Rings is null ? 0 : Field.Rings)
                | (v.Pattern is null ? 0 : Field.Pattern)
                | (v.Attachment is null ? 0 : Field.Attachment)
                | (v.Width is null ? 0 : Field.Width)
                | (v.WidthFactor is null ? 0 : Field.WidthFactor)
                | (v.Font is null ? 0 : Field.Font)
                | (v.Bold ? Field.Bold : 0)
                | (v.Italic ? Field.Italic : 0)
                | (v.Backward ? Field.Backward : 0)
                | (v.Alignment is null ? 0 : Field.Alignment)
                | (v.Paragraphs is null ? 0 : Field.Paragraphs)
                | (v.Spans is null ? 0 : Field.Spans)
                | (v.Linetype is null ? 0 : Field.Linetype)
                | (v.LinetypeScale is null ? 0 : Field.LinetypeScale)
                | (v.Lineweight is null ? 0 : Field.Lineweight)
                | (v.Widths is null ? 0 : Field.Widths)
                | (v.PatternLines is null ? 0 : Field.PatternLines)
                | (v.Alpha is null ? 0 : Field.Alpha)
                | (v.Gradient is null ? 0 : Field.Gradient);
            w.Write7BitEncodedInt(names[v.Type]);
            w.Write7BitEncodedInt(names[v.Layer]);
            w.Write7BitEncodedInt((int)fields);
            if (v.Color is { } color)
            {
                w.Write7BitEncodedInt(color);
            }

            if (v.Radius is { } r)
            {
                w.Write(r);
            }

            if (v.StartAngle is { } a1)
            {
                w.Write(a1);
            }

            if (v.EndAngle is { } a2)
            {
                w.Write(a2);
            }

            if (v.Text is { } m)
            {
                w.Write(m);
            }

            if (v.Height is { } h)
            {
                w.Write(h);
            }

            if (v.Angle is { } angle)
            {
                w.Write(angle);
            }

            if (v.Rings is { } hl)
            {
                w.Write7BitEncodedInt(hl.Count);
                foreach (var i in hl)
                {
                    w.Write7BitEncodedInt(i);
                }
            }
            if (v.Pattern is { } pattern)
            {
                w.Write7BitEncodedInt(names[pattern]);
            }

            if (v.Attachment is { } attachment)
            {
                w.Write((byte)attachment);
            }

            if (v.Width is { } width)
            {
                w.Write(width);
            }

            if (v.WidthFactor is { } widthFactor)
            {
                w.Write(widthFactor);
            }

            if (v.Font is { } font)
            {
                w.Write7BitEncodedInt(names[font]);
            }

            if (v.Alignment is { } alignment)
            {
                w.Write7BitEncodedInt(names[alignment]);
            }

            if (v.Paragraphs is { } paragraphs)
            {
                WriteParagraphs(w, paragraphs);
            }

            if (v.Spans is { } spans)
            {
                WriteSpans(w, spans, names);
            }

            if (v.Linetype is { } linetype)
            {
                w.Write7BitEncodedInt(names[linetype]);
            }

            if (v.LinetypeScale is { } linetypeScale)
            {
                w.Write(linetypeScale);
            }

            if (v.Lineweight is { } lineweight)
            {
                w.Write((short)lineweight);
            }

            if (v.Alpha is { } alpha)
            {
                w.Write((short)alpha);
            }

            if (v.Widths is { } widths)
            {
                w.Write7BitEncodedInt(widths.Count);
                foreach (var x in widths)
                {
                    w.Write(x);
                }
            }
            if (v.PatternLines is { } lines)
            {
                w.Write7BitEncodedInt(lines.Count);
                foreach (var l in lines)
                {
                    w.Write(l.Angle);
                    w.Write(l.Base.X);
                    w.Write(l.Base.Y);
                    w.Write(l.Offset.X);
                    w.Write(l.Offset.Y);
                    w.Write7BitEncodedInt(l.Dashes.Count);
                    foreach (var x in l.Dashes)
                    {
                        w.Write(x);
                    }
                }
            }
            if (v.Gradient is { } g)
            {
                w.Write7BitEncodedInt(names[g.Name]);
                w.Write7BitEncodedInt(g.Color1);
                w.Write7BitEncodedInt(g.Color2 is { } c2 ? c2 + 1 : 0);
                w.Write(g.Angle);
                w.Write(g.Shift);
                w.Write(g.Tint);
                w.Write(g.Mirrored);
            }
            w.Write7BitEncodedInt(v.Points.Count);
            foreach (var n in v.Points)
            {
                w.Write(n.X);
                w.Write(n.Y);
            }
        }
    }

    private static void WriteObjects(BinaryWriter w, List<DxfObject> objects, Dictionary<string, int> names)
    {
        w.Write(objects.Count);
        foreach (var o in objects)
        {
            w.Write7BitEncodedInt64((long)o.Handle);
            w.Write7BitEncodedInt(names[o.Type]);
            w.Write7BitEncodedInt(o.Start);
            w.Write7BitEncodedInt(o.Count);
            w.Write(o.ContentHash);
            w.Write7BitEncodedInt(o.BlockName is { } block ? names[block] + 1 : 0);
        }
    }

    /// <summary>Kaydı okur; başka bir sürümle yazılmışsa null döner.</summary>
    public static DxfDrawing? Read(Stream source)
    {
        long length;
        using (var b = new BinaryReader(source, Encoding.UTF8, leaveOpen: true))
        {
            if (b.ReadUInt32() != Magic)
            {
                throw new InvalidDataException("Geçersiz çizim önbelleği.");
            }

            if (b.ReadInt32() != Version)
            {
                return null;
            }

            length = b.ReadInt64();
        }
        var payload = GC.AllocateUninitializedArray<byte>(checked((int)length));
        using (var z = new BrotliStream(source, CompressionMode.Decompress, leaveOpen: true))
        {
            z.ReadExactly(payload);
        }

        using var r = new BinaryReader(new MemoryStream(payload, writable: false), Encoding.UTF8);

        var c = new DxfDrawing
        {
            Version = NullableString(r),
            UnsupportedEntityCount = r.ReadInt32(),
            BlockReferenceCount = r.ReadInt32(),
        };
        for (int i = 0, n = r.ReadInt32(); i < n; i++)
        {
            var name = r.ReadString();
            var values = new List<(int Code, string Value)>();
            for (int j = 0, m = r.ReadInt32(); j < m; j++)
            {
                values.Add((r.ReadInt32(), r.ReadString()));
            }

            c.Header[name] = values;
        }
        for (int i = 0, n = r.ReadInt32(); i < n; i++)
        {
            c.Layers.Add(
                new DxfLayer
                {
                    Name = r.ReadString(),
                    Color = r.ReadInt32(),
                    IsOff = r.ReadBoolean(),
                    IsFrozen = r.ReadBoolean(),
                    Linetype = NullableString(r),
                    Lineweight = r.ReadInt16() is >= 0 and var lw ? lw : null,
                    Alpha = r.ReadInt16() is >= 0 and var la ? la : null,
                }
            );
        }

        for (int i = 0, n = r.ReadInt32(); i < n; i++)
        {
            var name = r.ReadString();
            var pattern = new double[r.Read7BitEncodedInt()];
            for (var j = 0; j < pattern.Length; j++)
            {
                pattern[j] = r.ReadDouble();
            }

            c.Linetypes[name] = pattern;
        }
        for (int i = 0, n = r.ReadInt32(); i < n; i++)
        {
            var name = r.ReadString();
            var shapes = new DxfLinetypeShape[r.Read7BitEncodedInt()];
            for (var j = 0; j < shapes.Length; j++)
            {
                shapes[j] = new DxfLinetypeShape(
                    r.Read7BitEncodedInt(),
                    r.ReadDouble(),
                    r.ReadDouble(),
                    r.ReadDouble(),
                    r.ReadBoolean(),
                    r.ReadDouble(),
                    r.ReadInt32() is >= 0 and var shape ? shape : null,
                    NullableString(r),
                    NullableString(r),
                    r.ReadDouble(),
                    r.ReadDouble(),
                    NullableString(r)
                );
            }

            c.LinetypeShapes[name] = shapes;
        }

        var names = new string[r.ReadInt32()];
        for (var i = 0; i < names.Length; i++)
        {
            names[i] = r.ReadString();
        }

        ReadEntities(r, c.Entities, names);
        ReadObjects(r, c.Objects, names);

        for (int i = 0, n = r.ReadInt32(); i < n; i++)
        {
            var (name, tabOrder, inches) = (r.ReadString(), r.ReadInt32(), r.ReadBoolean());
            (Point, Point)? paper = r.ReadBoolean()
                ? (new Point(r.ReadDouble(), r.ReadDouble()), new Point(r.ReadDouble(), r.ReadDouble()))
                : null;
            var layout = new DxfLayout
            {
                Name = name,
                TabOrder = tabOrder,
                Inches = inches,
                Paper = paper,
                Content = new DxfDrawing
                {
                    UnsupportedEntityCount = r.ReadInt32(),
                    BlockReferenceCount = r.ReadInt32(),
                },
            };
            ReadEntities(r, layout.Content.Entities, names);
            ReadObjects(r, layout.Content.Objects, names);
            for (int j = 0, m = r.Read7BitEncodedInt(); j < m; j++)
            {
                var (center, width, height) = (
                    new Point(r.ReadDouble(), r.ReadDouble()),
                    r.ReadDouble(),
                    r.ReadDouble()
                );
                var (viewCenter, scale, twist, order) = (
                    new Point(r.ReadDouble(), r.ReadDouble()),
                    r.ReadDouble(),
                    r.ReadDouble(),
                    r.Read7BitEncodedInt()
                );
                var frozen = new string[r.Read7BitEncodedInt()];
                for (var x = 0; x < frozen.Length; x++)
                {
                    frozen[x] = r.ReadString();
                }

                var clip = new Point[r.Read7BitEncodedInt()];
                for (var x = 0; x < clip.Length; x++)
                {
                    clip[x] = new Point(r.ReadDouble(), r.ReadDouble());
                }

                layout.Viewports.Add(
                    new DxfViewport(
                        center,
                        width,
                        height,
                        viewCenter,
                        scale,
                        twist,
                        frozen,
                        clip.Length > 0 ? clip : null,
                        order
                    )
                );
            }
            c.Layouts.Add(layout);
        }
        return c;
    }

    private static void ReadEntities(BinaryReader r, List<DxfEntity> entities, string[] names)
    {
        var count = r.ReadInt32();
        entities.Capacity = count;
        for (var i = 0; i < count; i++)
        {
            var type = names[r.Read7BitEncodedInt()];
            var layer = names[r.Read7BitEncodedInt()];
            var fields = (Field)r.Read7BitEncodedInt();
            int? color = fields.HasFlag(Field.Color) ? r.Read7BitEncodedInt() : null;
            double? radius = fields.HasFlag(Field.Radius) ? r.ReadDouble() : null;
            double? a1 = fields.HasFlag(Field.StartAngle) ? r.ReadDouble() : null;
            double? a2 = fields.HasFlag(Field.EndAngle) ? r.ReadDouble() : null;
            var text = fields.HasFlag(Field.Text) ? r.ReadString() : null;
            double? height = fields.HasFlag(Field.Height) ? r.ReadDouble() : null;
            double? angle = fields.HasFlag(Field.Angle) ? r.ReadDouble() : null;
            int[]? rings = null;
            if (fields.HasFlag(Field.Rings))
            {
                rings = new int[r.Read7BitEncodedInt()];
                for (var j = 0; j < rings.Length; j++)
                {
                    rings[j] = r.Read7BitEncodedInt();
                }
            }
            var pattern = fields.HasFlag(Field.Pattern) ? names[r.Read7BitEncodedInt()] : null;
            int? attachment = fields.HasFlag(Field.Attachment) ? r.ReadByte() : null;
            double? width = fields.HasFlag(Field.Width) ? r.ReadDouble() : null;
            double? widthFactor = fields.HasFlag(Field.WidthFactor) ? r.ReadDouble() : null;
            var font = fields.HasFlag(Field.Font) ? names[r.Read7BitEncodedInt()] : null;
            var alignment = fields.HasFlag(Field.Alignment) ? names[r.Read7BitEncodedInt()] : null;
            var paragraphs = fields.HasFlag(Field.Paragraphs) ? ReadParagraphs(r) : null;
            var spans = fields.HasFlag(Field.Spans) ? ReadSpans(r, names) : null;
            var linetype = fields.HasFlag(Field.Linetype) ? names[r.Read7BitEncodedInt()] : null;
            double? linetypeScale = fields.HasFlag(Field.LinetypeScale) ? r.ReadDouble() : null;
            int? lineweight = fields.HasFlag(Field.Lineweight) ? r.ReadInt16() : null;
            int? alpha = fields.HasFlag(Field.Alpha) ? r.ReadInt16() : null;
            double[]? widths = null;
            if (fields.HasFlag(Field.Widths))
            {
                widths = new double[r.Read7BitEncodedInt()];
                for (var j = 0; j < widths.Length; j++)
                {
                    widths[j] = r.ReadDouble();
                }
            }
            DxfHatchLine[]? patternLines = null;
            if (fields.HasFlag(Field.PatternLines))
            {
                patternLines = new DxfHatchLine[r.Read7BitEncodedInt()];
                for (var j = 0; j < patternLines.Length; j++)
                {
                    var (lineAngle, line, offset) = (
                        r.ReadDouble(),
                        new Point(r.ReadDouble(), r.ReadDouble()),
                        new Point(r.ReadDouble(), r.ReadDouble())
                    );
                    var dashes = new double[r.Read7BitEncodedInt()];
                    for (var x = 0; x < dashes.Length; x++)
                    {
                        dashes[x] = r.ReadDouble();
                    }

                    patternLines[j] = new DxfHatchLine(lineAngle, line, offset, dashes);
                }
            }
            DxfGradient? gradient = null;
            if (fields.HasFlag(Field.Gradient))
            {
                var (gradientName, color1, color2) = (
                    names[r.Read7BitEncodedInt()],
                    r.Read7BitEncodedInt(),
                    r.Read7BitEncodedInt()
                );
                gradient = new DxfGradient(
                    gradientName,
                    color1,
                    color2 == 0 ? null : color2 - 1,
                    r.ReadDouble(),
                    r.ReadDouble(),
                    r.ReadDouble(),
                    r.ReadBoolean()
                );
            }
            var points = new Point[r.Read7BitEncodedInt()];
            for (var j = 0; j < points.Length; j++)
            {
                points[j] = new Point(r.ReadDouble(), r.ReadDouble());
            }

            entities.Add(
                new DxfEntity
                {
                    Type = type,
                    Layer = layer,
                    Color = color,
                    Points = points,
                    IsClosed = fields.HasFlag(Field.IsClosed),
                    Radius = radius,
                    StartAngle = a1,
                    EndAngle = a2,
                    Text = text,
                    Height = height,
                    Angle = angle,
                    Rings = rings,
                    Pattern = pattern,
                    Attachment = attachment,
                    Width = width,
                    WidthFactor = widthFactor,
                    Font = font,
                    Bold = fields.HasFlag(Field.Bold),
                    Italic = fields.HasFlag(Field.Italic),
                    Backward = fields.HasFlag(Field.Backward),
                    Alignment = alignment,
                    Paragraphs = paragraphs,
                    Spans = spans,
                    Linetype = linetype,
                    LinetypeScale = linetypeScale,
                    Lineweight = lineweight,
                    Alpha = alpha,
                    Widths = widths,
                    PatternLines = patternLines,
                    Gradient = gradient,
                }
            );
        }
    }

    private static void ReadObjects(BinaryReader r, List<DxfObject> objects, string[] names)
    {
        var objectCount = r.ReadInt32();
        objects.Capacity = objectCount;
        for (var i = 0; i < objectCount; i++)
        {
            var (handle, objectType, firstEntity, entityCount, hash) = (
                (ulong)r.Read7BitEncodedInt64(),
                names[r.Read7BitEncodedInt()],
                r.Read7BitEncodedInt(),
                r.Read7BitEncodedInt(),
                r.ReadUInt64()
            );
            var block = r.Read7BitEncodedInt();
            objects.Add(
                new DxfObject(handle, objectType, firstEntity, entityCount, hash, block == 0 ? null : names[block - 1])
            );
        }
    }

    private static void NullableString(BinaryWriter w, string? s)
    {
        w.Write(s is not null);
        if (s is not null)
        {
            w.Write(s);
        }
    }

    private static string? NullableString(BinaryReader r) => r.ReadBoolean() ? r.ReadString() : null;

    /// <summary>Paragraf biçimleri; bir öncekiyle aynı örnek olan (sonraki paragraflara geçen) biçim tek baytla yazılır.</summary>
    private static void WriteParagraphs(BinaryWriter w, IReadOnlyList<DxfParagraph> paragraphs)
    {
        w.Write7BitEncodedInt(paragraphs.Count);
        for (var i = 0; i < paragraphs.Count; i++)
        {
            var p = paragraphs[i];
            var same = i > 0 && ReferenceEquals(p, paragraphs[i - 1]);
            w.Write(same);
            if (same)
            {
                continue;
            }

            w.Write(p.Indent);
            w.Write(p.Left);
            w.Write(p.Right);
            w.Write(p.TabSize);
            w.Write7BitEncodedInt(p.Tabs.Count);
            foreach (var t in p.Tabs)
            {
                w.Write(t);
            }
        }
    }

    private static DxfParagraph[] ReadParagraphs(BinaryReader r)
    {
        var paragraphs = new DxfParagraph[r.Read7BitEncodedInt()];
        for (var i = 0; i < paragraphs.Length; i++)
        {
            if (r.ReadBoolean())
            {
                paragraphs[i] = paragraphs[i - 1];
                continue;
            }
            double indent = r.ReadDouble(),
                left = r.ReadDouble(),
                right = r.ReadDouble(),
                tabSize = r.ReadDouble();
            var tabs = new double[r.Read7BitEncodedInt()];
            for (var j = 0; j < tabs.Length; j++)
            {
                tabs[j] = r.ReadDouble();
            }

            paragraphs[i] = new DxfParagraph(indent, left, right, tabs, tabSize);
        }
        return paragraphs;
    }

    [Flags]
    private enum SpanField : ushort
    {
        Bold = 1,
        Italic = 2,
        Underline = 4,
        Overline = 8,
        Strike = 16,
        Font = 32,
        Color = 64,
        WidthFactor = 128,
        Oblique = 256,
        Tracking = 512,
        Stack = 1024,
    }

    /// <summary>Bölüm biçimleri: başlangıç, yükseklik, bayraklar ve yalnızca varsayılandan farklı değerler.</summary>
    private static void WriteSpans(BinaryWriter w, IReadOnlyList<DxfTextSpan> spans, Dictionary<string, int> names)
    {
        w.Write7BitEncodedInt(spans.Count);
        foreach (var s in spans)
        {
            var fields =
                (s.Bold ? SpanField.Bold : 0)
                | (s.Italic ? SpanField.Italic : 0)
                | (s.Underline ? SpanField.Underline : 0)
                | (s.Overline ? SpanField.Overline : 0)
                | (s.Strike ? SpanField.Strike : 0)
                | (s.Font is null ? 0 : SpanField.Font)
                | (s.Color is null ? 0 : SpanField.Color)
                | (s.WidthFactor == 1 ? 0 : SpanField.WidthFactor)
                | (s.Oblique == 0 ? 0 : SpanField.Oblique)
                | (s.Tracking == 1 ? 0 : SpanField.Tracking)
                | (s.Stack is null ? 0 : SpanField.Stack);
            w.Write7BitEncodedInt(s.Start);
            w.Write((ushort)fields);
            w.Write(s.Height);
            w.Write((byte)s.VerticalAlign);
            if (s.Font is { } font)
            {
                w.Write7BitEncodedInt(names[font]);
            }

            if (s.Color is { } color)
            {
                w.Write7BitEncodedInt(color);
            }

            if (s.WidthFactor != 1)
            {
                w.Write(s.WidthFactor);
            }

            if (s.Oblique != 0)
            {
                w.Write(s.Oblique);
            }

            if (s.Tracking != 1)
            {
                w.Write(s.Tracking);
            }

            if (s.Stack is { } stack)
            {
                w.Write((byte)stack);
                w.Write7BitEncodedInt(s.Split);
            }
        }
    }

    private static DxfTextSpan[] ReadSpans(BinaryReader r, string[] names)
    {
        var spans = new DxfTextSpan[r.Read7BitEncodedInt()];
        for (var i = 0; i < spans.Length; i++)
        {
            var start = r.Read7BitEncodedInt();
            var fields = (SpanField)r.ReadUInt16();
            double height = r.ReadDouble();
            int verticalAlign = r.ReadByte();
            var font = fields.HasFlag(SpanField.Font) ? names[r.Read7BitEncodedInt()] : null;
            int? color = fields.HasFlag(SpanField.Color) ? r.Read7BitEncodedInt() : null;
            var widthFactor = fields.HasFlag(SpanField.WidthFactor) ? r.ReadDouble() : 1;
            var oblique = fields.HasFlag(SpanField.Oblique) ? r.ReadDouble() : 0;
            var tracking = fields.HasFlag(SpanField.Tracking) ? r.ReadDouble() : 1;
            char? stack = null;
            var split = 0;
            if (fields.HasFlag(SpanField.Stack))
            {
                (stack, split) = ((char)r.ReadByte(), r.Read7BitEncodedInt());
            }

            spans[i] = new DxfTextSpan
            {
                Start = start,
                Height = height,
                WidthFactor = widthFactor,
                Font = font,
                Bold = fields.HasFlag(SpanField.Bold),
                Italic = fields.HasFlag(SpanField.Italic),
                Color = color,
                Underline = fields.HasFlag(SpanField.Underline),
                Overline = fields.HasFlag(SpanField.Overline),
                Strike = fields.HasFlag(SpanField.Strike),
                Oblique = oblique,
                Tracking = tracking,
                VerticalAlign = verticalAlign,
                Stack = stack,
                Split = split,
            };
        }
        return spans;
    }
}
