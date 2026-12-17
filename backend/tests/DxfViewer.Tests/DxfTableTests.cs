using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

/// <summary>
/// AutoCAD tabloları (ACAD_TABLE) ile yay uzunluğu (ARC_DIMENSION) ve kırık yarıçap (LARGE_RADIAL_DIMENSION) ölçüleri:
/// çizilmiş hâlleri adsız bloklardadır (*T…, *D…). Kayıtlar DXF başvuru belgesindeki alan sırasıyla yazılır; tablonun
/// hücre verisinde de 1 ve 2 kodlu metinler vardır (blok adı ilk 2'dir).
/// </summary>
public class DxfTableTests
{
    /// <summary>İki satırlı, iki sütunlu tablo: üst sol köşe yerel (0, 0), satırlar aşağı.</summary>
    private const string FlatBlock =
        "0\nBLOCK\n8\n0\n2\n*T1\n70\n1\n10\n0\n20\n0\n"
        + "0\nLINE\n8\n0\n10\n0\n20\n0\n11\n70\n21\n0\n"
        + "0\nLINE\n8\n0\n10\n0\n20\n-9\n11\n70\n21\n-9\n"
        + "0\nLINE\n8\n0\n10\n0\n20\n-18\n11\n70\n21\n-18\n"
        + "0\nLINE\n8\n0\n10\n0\n20\n0\n11\n0\n21\n-18\n"
        + "0\nMTEXT\n8\n0\n10\n2\n20\n-2\n40\n2.5\n71\n1\n1\nAlan\n"
        + "0\nMTEXT\n8\n0\n10\n42\n20\n-2\n40\n2.5\n71\n1\n1\n125,40\n"
        + "0\nENDBLK\n";

    /// <summary>Aynı tablo, içeriği 90° döndürülmüş olarak (yazıların yönü 11/21 = (0, 1)).</summary>
    private const string TurnedBlock =
        "0\nBLOCK\n8\n0\n2\n*T2\n70\n1\n10\n0\n20\n0\n"
        + "0\nLINE\n8\n0\n10\n0\n20\n0\n11\n0\n21\n70\n"
        + "0\nLINE\n8\n0\n10\n9\n20\n0\n11\n9\n21\n70\n"
        + "0\nMTEXT\n8\n0\n10\n2\n20\n2\n40\n2.5\n71\n1\n11\n0\n21\n1\n1\nAlan\n"
        + "0\nENDBLK\n";

    private static string Table(string handle, string block, double dx, double dy) =>
        $"0\nACAD_TABLE\n5\n{handle}\n100\nAcDbEntity\n8\nTABLO\n100\nAcDbBlockReference\n2\n{block}\n10\n100\n20\n200\n30\n0\n"
        + $"100\nAcDbTable\n280\n0\n342\n51\n343\n{block.TrimStart('*')}\n11\n{dx}\n21\n{dy}\n31\n0\n90\n22\n91\n2\n92\n2\n93\n0\n94\n0\n95\n0\n96\n0\n"
        + "141\n9\n141\n9\n142\n40\n142\n30\n"
        + "171\n1\n172\n0\n173\n0\n174\n0\n175\n1\n176\n1\n91\n0\n178\n0\n145\n0\n92\n0\n301\nCELL_VALUE\n93\n6\n90\n4\n1\nAlan\n2\nek metin\n94\n0\n304\nACVALUE_END\n";

    private static DxfDrawing Read(string blocks, string entities) =>
        DxfParser.Parse(
            new MemoryStream(
                Encoding.UTF8.GetBytes(
                    "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1032\n0\nENDSEC\n0\nSECTION\n2\nBLOCKS\n"
                        + blocks
                        + "0\nENDSEC\n"
                        + "0\nSECTION\n2\nENTITIES\n"
                        + entities
                        + "0\nENDSEC\n0\nEOF\n"
                )
            )
        );

    private static void Near(Point expected, Point actual)
    {
        Assert.Equal(expected.X, actual.X, 6);
        Assert.Equal(expected.Y, actual.Y, 6);
    }

    [Fact]
    public void Table_block_is_moved_to_the_insertion_point()
    {
        var c = Read(FlatBlock, Table("2F", "*T1", 1, 0));
        Assert.Equal(0, c.UnsupportedEntityCount);
        var table = Assert.Single(c.Objects);
        Assert.Equal(
            ("ACAD_TABLE", 0x2FUL, 6, (string?)null),
            (table.Type, table.Handle, table.Count, table.BlockName)
        );

        // 0 katmanındaki içerik tablonun katmanını alır; hücre verisindeki metinler ayrıca çizilmez.
        Assert.All(c.Entities, v => Assert.Equal("TABLO", v.Layer));
        Assert.Equal([new Point(100, 200), new Point(170, 200)], c.Entities[0].Points);
        Assert.Equal([new Point(100, 182), new Point(170, 182)], c.Entities[2].Points);
        var texts = c.Entities.Where(v => v.Type == "MTEXT").ToList();
        Assert.Equal(["Alan", "125,40"], texts.Select(v => v.Text));
        Assert.Equal(new Point(102, 198), texts[0].Points[0]);
        Assert.Null(texts[0].Angle);
    }

    [Fact]
    public void Turned_table_is_rotated_only_when_its_block_is_level()
    {
        // Yön (0, 1): bloktaki yazılar yatay → blok 90° döndürülür; yerel (70, 0) → (100, 270).
        var level = Read(FlatBlock, Table("30", "*T1", 0, 1));
        Near(new Point(100, 200), level.Entities[0].Points[0]);
        Near(new Point(100, 270), level.Entities[0].Points[1]);
        var text = level.Entities.First(v => v.Type == "MTEXT");
        Near(new Point(102, 202), text.Points[0]);
        Assert.Equal(90, text.Angle!.Value, 6);

        // Blok dönmüş çizilmişse (yazılar yön açısında) yalnızca taşınır.
        var turned = Read(TurnedBlock, Table("31", "*T2", 0, 1));
        Assert.Equal([new Point(100, 200), new Point(100, 270)], turned.Entities[0].Points);
        Assert.Equal(90, turned.Entities.Single(v => v.Type == "MTEXT").Angle!.Value, 6);
    }

    [Fact]
    public void Table_without_its_block_is_unsupported()
    {
        var c = Read("", Table("32", "*T9", 1, 0));
        Assert.Empty(c.Entities);
        Assert.Equal(1, c.UnsupportedEntityCount);
    }

    [Fact]
    public void Arc_length_and_jogged_radius_dimensions_draw_their_blocks()
    {
        // Ölçü blokları dünya koordinatındadır: yay, yay simgesi ve ölçü yazısı olduğu gibi çizilir.
        const string BlocksSection =
            "0\nBLOCK\n8\n0\n2\n*D1\n70\n1\n10\n0\n20\n0\n"
            + "0\nARC\n8\n0\n10\n50\n20\n50\n40\n12\n50\n0\n51\n90\n"
            + "0\nMTEXT\n8\n0\n10\n60\n20\n62\n40\n2.5\n71\n5\n1\n\\A1;18,85\n"
            + "0\nENDBLK\n"
            + "0\nBLOCK\n8\n0\n2\n*D2\n70\n1\n10\n0\n20\n0\n"
            + "0\nLWPOLYLINE\n8\n0\n90\n3\n70\n0\n10\n0\n20\n0\n10\n5\n20\n5\n10\n10\n20\n4\n"
            + "0\nENDBLK\n";
        const string EntitiesSection =
            "0\nARC_DIMENSION\n5\n40\n100\nAcDbEntity\n8\nOLCU\n100\nAcDbDimension\n2\n*D1\n10\n60\n20\n60\n30\n0\n11\n60\n21\n62\n31\n0\n"
            + "70\n5\n1\n\n3\nStandard\n100\nAcDbArcDimension\n13\n62\n23\n50\n33\n0\n14\n50\n24\n62\n34\n0\n15\n50\n25\n50\n35\n0\n"
            + "40\n0\n41\n1.5707963\n70\n0\n71\n0\n16\n0\n26\n0\n36\n0\n17\n0\n27\n0\n37\n0\n"
            + "0\nLARGE_RADIAL_DIMENSION\n5\n41\n100\nAcDbEntity\n8\nOLCU\n100\nAcDbDimension\n2\n*D2\n10\n0\n20\n0\n30\n0\n"
            + "70\n9\n3\nStandard\n100\nAcDbRadialDimensionLarge\n13\n5\n23\n5\n33\n0\n14\n10\n24\n4\n34\n0\n";
        var c = Read(BlocksSection, EntitiesSection);
        Assert.Equal(0, c.UnsupportedEntityCount);
        Assert.Equal(["ARC_DIMENSION", "LARGE_RADIAL_DIMENSION"], c.Objects.Select(o => o.Type));
        Assert.Equal([2, 1], c.Objects.Select(o => o.Count));

        var arc = c.Entities[0];
        Assert.Equal(("ARC", "OLCU"), (arc.Type, arc.Layer));
        Assert.Equal(new Point(50, 50), arc.Points[0]);
        Assert.Equal(12.0, arc.Radius!.Value);
        Assert.Equal("18,85", c.Entities[1].Text);
        Assert.Equal([new Point(0, 0), new Point(5, 5), new Point(10, 4)], c.Entities[2].Points);
    }
}
