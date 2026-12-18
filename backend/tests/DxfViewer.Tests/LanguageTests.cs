using DxfViewer.Api;
using DxfViewer.Api.Dxf;
using DxfViewer.Api.Models;
using DxfViewer.Api.Services;

namespace DxfViewer.Tests;

/// <summary>Kullanıcıya gösterilen iletilerin dili: isteğin Accept-Language başlığına göre Türkçe ya da İngilizce.</summary>
public class LanguageTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("*", false)]
    [InlineData("tr", false)]
    [InlineData("tr-TR,tr;q=0.9,en;q=0.8", false)]
    [InlineData("en", true)]
    [InlineData("en-GB,en;q=0.9", true)]
    [InlineData("de-DE,de;q=0.9", true)]
    public void Accept_language_selects_the_message_language(string? header, bool english) =>
        Assert.Equal(english, UiText.PrefersEnglish(header));

    [Fact]
    public async Task Messages_are_written_in_the_language_of_the_request()
    {
        // Arka planda (Türkçe) oluşan DXF hatası, iletisi okunduğu isteğin dilinde döner.
        var e = Assert.Throws<DxfException>(() =>
            DxfParser.Parse(new MemoryStream("0\nSECTION\n2\nENTITIES\n0\nLINE\n8\nA\n"u8.ToArray()))
        );
        await Task.Yield();
        try
        {
            UiText.English = true;
            Assert.Equal("The ENTITIES section is not closed (no ENDSEC).", e.Message);
            Assert.Equal("Record not found.", new NotFoundException().Message);
            Assert.Equal("Architectural", Disciplines.All[0].Name);
            Assert.Equal(
                "Rectangle needs 2 points.",
                MarkupShape.Validate("rect", "{\"points\":[[0,0]]}", null, "", out _)
            );

            UiText.English = false;
            Assert.Equal("ENTITIES bölümü kapatılmamış (ENDSEC yok).", e.Message);
            Assert.Equal("Mimari Proje", Disciplines.All[0].Name);
        }
        finally
        {
            UiText.English = false;
        }
    }
}
