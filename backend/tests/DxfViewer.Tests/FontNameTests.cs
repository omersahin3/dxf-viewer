using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

/// <summary>Yanlış yazılmış ya da standart dışı yazı tipi adlarının görüntüleyicinin tanıdığı adlara eşlenmesi.</summary>
public class FontNameTests
{
    [Theory]
    [InlineData("Times NewRoman", "Times New Roman")]        // örnek çizimde MTEXT \f kodunda
    [InlineData("times new roman", "Times New Roman")]
    [InlineData("TIMES-NEW-ROMAN", "Times New Roman")]
    [InlineData("@Microsoft JhengHei UI", "Microsoft JhengHei UI")]   // dikey yazı varyantı
    [InlineData("Arail", "Arial")]                            // yer değiştirmiş harf
    [InlineData("Ariel", "Arial")]
    [InlineData("Calibry", "Calibri")]
    [InlineData("Arial Narow", "Arial Narrow")]
    [InlineData("Verdena", "Verdana")]
    [InlineData("Swis 721 Cn BT", "Swis721 Cn BT")]
    [InlineData("Century Gotic", "Century Gothic")]
    [InlineData("Times New Romman", "Times New Roman")]
    [InlineData("RomanSTA", "romansta.shx")]                  // aile adı olarak yazılmış SHX
    [InlineData("Simplex", "simplex.shx")]
    [InlineData("isocp", "isocp.shx")]
    [InlineData("ISOCPEUR", "ISOCPEUR")]                      // TrueType sürümü
    [InlineData("SIM.SHX", "sim.shx")]
    [InlineData("Arial Black", "Arial Black")]                // ayrı aile, Arial'e çekilmez
    [InlineData("Arial Unicode MS", "Arial Unicode MS")]
    [InlineData("Wingdings", "Wingdings")]                    // bilinmeyen: olduğu gibi
    [InlineData("Gothic", "Gothic")]
    [InlineData("Ari", "Ari")]                                // çok kısa: tahmin edilmez
    [InlineData("Century Gothic", "Century Gothic")]
    public void Font_names_are_mapped_to_known_families(string name, string expected) =>
        Assert.Equal(expected, FontNames.Canonical(name));

    [Fact]
    public void Parser_applies_the_mapping_to_styles_and_inline_codes()
    {
        const string dxf =
            "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nSTYLE\n" +
            "0\nSTYLE\n2\nT1\n70\n0\n3\n\n1001\nACAD\n1000\nRomanSTA\n1071\n0\n" +
            "0\nSTYLE\n2\nT2\n70\n0\n3\narial.ttf\n1001\nACAD\n1000\nArail Tur\n1071\n0\n" +
            "0\nENDTAB\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n" +
            "0\nTEXT\n8\n0\n7\nT1\n10\n0\n20\n0\n40\n1\n1\nA\n" +
            "0\nTEXT\n8\n0\n7\nT2\n10\n0\n20\n5\n40\n1\n1\nB\n" +
            "0\nMTEXT\n8\n0\n10\n0\n20\n10\n40\n1\n1\n{\\fTimes NewRoman|b1|i0|c162|p18;KOT}\n" +
            "0\nENDSEC\n0\nEOF\n";
        var c = DxfParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(dxf)));
        Assert.Equal(["romansta.shx", "Arial", "Times New Roman"], c.Entities.Select(v => v.Font));
    }
}
