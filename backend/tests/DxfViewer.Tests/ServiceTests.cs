using DxfViewer.Api.Database;
using DxfViewer.Api.Dxf;
using DxfViewer.Api.Models;
using DxfViewer.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace DxfViewer.Tests;

/// <summary>Bellek içi SQLite veritabanı ve geçici dosya deposu üzerinde proje, dosya ve not servisleri.</summary>
public sealed class ServiceTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly string _storeRoot = Path.Combine(
        Path.GetTempPath(),
        "dxf-viewer-test-" + Guid.NewGuid().ToString("N")
    );
    private readonly AdjustableClock _clock = new(new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc));
    private IFileStore _store = null!;
    private DxfViewerDbContext _db = null!;
    private FileService _files = null!;
    private ProjectService _projects = null!;
    private MarkupService _markups = null!;

    public async ValueTask InitializeAsync()
    {
        await _connection.OpenAsync();
        _store = new LocalFileStore(_storeRoot);
        _db = NewDb();
        await _db.Database.EnsureCreatedAsync();
        _files = new FileService(_db, _store, new LocalUser("Test Kullanıcısı"), _clock);
        _projects = new ProjectService(_db, _files, _clock);
        _markups = new MarkupService(_db, new LocalUser("Test Kullanıcısı"), _clock);
    }

    public async ValueTask DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
        try
        {
            Directory.Delete(_storeRoot, true);
        }
        catch (IOException) { }
    }

    private DxfViewerDbContext NewDb() =>
        new(new DbContextOptionsBuilder<DxfViewerDbContext>().UseSqlite(_connection).Options);

    private static readonly DxfSampleOptions Plan = new();

    private async Task<UploadResult> Upload(int projectId, string name, byte[] content)
    {
        using var stream = new MemoryStream(content);
        _clock.Advance(TimeSpan.FromMinutes(5));
        return await _files.UploadAsync(projectId, name, stream);
    }

    private List<string> StoredFiles() =>
        Directory.Exists(_storeRoot) ? Directory.GetFiles(_storeRoot, "*", SearchOption.AllDirectories).ToList() : [];

    [Fact]
    public async Task Upload_versions_same_sheet_and_delete_promotes_previous_version()
    {
        var p = await _projects.CreateAsync("  Deneme Projesi ");
        Assert.Equal("Deneme Projesi", p.Name);
        var v1 = await Upload(p.Id, "VAZ-01.dxf", SampleFiles.Dxf(Plan));
        var v2 = await Upload(p.Id, "VAZ-01-R1.dxf", SampleFiles.Dxf(Plan with { BuildingWidth = 15 }));
        var v3 = await Upload(p.Id, "vaz-01 (Revize).dxf", SampleFiles.Dxf(Plan with { BuildingWidth = 16 }));
        var other = await Upload(p.Id, "VAZ-02.dxf", SampleFiles.Dxf(Plan));
        var noPrefix = await Upload(p.Id, "kesit.dxf", SampleFiles.Dxf(Plan));
        Assert.Equal([1, 2, 3, 1, 1], new[] { v1, v2, v3, other, noPrefix }.Select(r => r.Version));
        Assert.Equal(("VAZ", "DIG"), (v1.Discipline, noPrefix.Discipline));
        Assert.All(new[] { v1, v2, v3 }, r => Assert.Null(r.Warning));

        var list = await _files.ListAsync(p.Id);
        Assert.Equal([v3.Id, other.Id, noPrefix.Id], list.Where(f => f.IsCurrent).Select(f => f.Id).Order());
        Assert.Equal("Test Kullanıcısı", list[0].UploadedBy);
        Assert.Equal(3, (await _projects.GetAsync(p.Id)).FileCount);

        // Güncel sürüm silinince bir öncekisi güncel olur; eski sürümün silinmesi güncel sürümü değiştirmez.
        var note = await _markups.AddAsync(v3.Id, new MarkupInput(1, 2, 1, "Kot eksik"));
        await _files.DeleteAsync(v3.Id);
        Assert.False(await _db.Markups.AnyAsync(m => m.Id == note.Id, TestContext.Current.CancellationToken));
        _db.ChangeTracker.Clear();
        Assert.True((await _db.Files.SingleAsync(f => f.Id == v2.Id, TestContext.Current.CancellationToken)).IsCurrent);
        await _files.DeleteAsync(v1.Id);
        _db.ChangeTracker.Clear();
        Assert.True((await _db.Files.SingleAsync(f => f.Id == v2.Id, TestContext.Current.CancellationToken)).IsCurrent);
        // Yeni yükleme silinmiş sürümlerden sonra numaralanır.
        Assert.Equal(3, (await Upload(p.Id, "VAZ-01-R3.dxf", SampleFiles.Dxf(Plan))).Version);
        await Assert.ThrowsAsync<NotFoundException>(() => _files.DeleteAsync(v3.Id));
    }

    [Fact]
    public async Task Pdf_upload_extracts_single_embedded_dxf_or_shows_pdf_with_warning()
    {
        var p = await _projects.CreateAsync("PDF");
        var embedded = await Upload(
            p.Id,
            "MIM-01.pdf",
            SampleFiles.ProjectPdf("a", "b", SampleFiles.Dxf(Plan), "MIM-01.dxf")
        );
        Assert.Null(embedded.Warning);
        var file = (await _files.ListAsync(p.Id)).Single(f => f.Id == embedded.Id);
        Assert.Equal(("MIM", true, "MIM-01.dxf"), (file.Discipline, file.HasDxf, file.EmbeddedDxfName));
        var (name, content) = await _files.OpenEmbeddedDxfAsync(embedded.Id);
        await using (content)
        {
            Assert.NotNull(DxfParser.ReadVersion(content));
        }

        Assert.Equal("MIM-01.dxf", name);

        // PDF/A olmayan PDF'teki gömülü DXF de alınır.
        var plain = await Upload(
            p.Id,
            "STA-01.pdf",
            SampleFiles.Pdf(
                "a",
                "b",
                null,
                new SampleAttachment("STA-01.dxf", "application/dxf", SampleFiles.StructuralDxf(Plan))
            )
        );
        Assert.Null(plain.Warning);

        // Gömülü DXF yoksa ya da birden çoksa PDF pafta olarak gösterilir.
        var none = await Upload(p.Id, "ELK-01.pdf", SampleFiles.Pdf("a", "b"));
        Assert.Equal("PDF'te gömülü DXF yok. Pafta PDF olarak gösterilir.", none.Warning);
        var two = await Upload(
            p.Id,
            "MEK-01.pdf",
            SampleFiles.Pdf(
                "a",
                "b",
                2,
                new SampleAttachment("a.dxf", "application/dxf", SampleFiles.Dxf(Plan)),
                new SampleAttachment("b.dxf", "application/dxf", SampleFiles.Dxf(Plan))
            )
        );
        Assert.StartsWith("PDF'te birden çok gömülü DXF var (a.dxf, b.dxf).", two.Warning);
        var broken = await Upload(
            p.Id,
            "APL-01.pdf",
            SampleFiles.Pdf("a", "b", 2, new SampleAttachment("x.dxf", "application/dxf", "0\nSECTION\n"u8.ToArray()))
        );
        Assert.StartsWith("Gömülü DXF dosyası (x.dxf) okunamıyor:", broken.Warning);
        Assert.EndsWith(" Pafta PDF olarak gösterilir.", broken.Warning);
        var list = await _files.ListAsync(p.Id);
        Assert.All(list.Where(f => f.Id == none.Id || f.Id == two.Id || f.Id == broken.Id), f =>
            Assert.False(f.HasDxf)
        );
        await Assert.ThrowsAsync<NotFoundException>(() => _files.OpenEmbeddedDxfAsync(none.Id));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _files.DxfAsync(none.Id, null!));
    }

    [Fact]
    public async Task Invalid_uploads_are_rejected_without_leaving_files()
    {
        var p = await _projects.CreateAsync("Hatalı");
        var full = SampleFiles.Dxf(Plan);
        var cases = new (string Name, byte[] Content, string Message)[]
        {
            ("VAZ-01.dxf", full[..(full.Length / 2)], ""),
            ("VAZ-02.dxf", "bu bir dxf degil"u8.ToArray(), ""),
            ("MIM-01.pdf", "%PDX değil"u8.ToArray(), "Dosya PDF değil."),
            ("MIM-02.pdf", [], "Boş dosya yüklenemez."),
            ("MIM-03.dwg", full, "Yalnızca DXF ve PDF dosyaları açılabilir."),
            ("notlar.txt", "x"u8.ToArray(), "Yalnızca DXF ve PDF dosyaları açılabilir."),
        };
        foreach (var (name, content, message) in cases)
        {
            var e = await Assert.ThrowsAsync<BusinessRuleException>(() => Upload(p.Id, name, content));
            if (message.Length > 0)
            {
                Assert.Equal(message, e.Message);
            }
        }
        Assert.Empty(await _files.ListAsync(p.Id));
        Assert.Empty(StoredFiles());
        await Assert.ThrowsAsync<NotFoundException>(() => Upload(p.Id + 100, "VAZ-01.dxf", full));
    }

    [Fact]
    public async Task Projects_are_listed_renamed_and_deleted_with_files_and_notes()
    {
        var a = await _projects.CreateAsync("A");
        var b = await _projects.CreateAsync("B");
        _clock.Advance(TimeSpan.FromHours(1));
        var f = await Upload(a.Id, "VAZ-01.dxf", SampleFiles.Dxf(Plan));
        await Upload(b.Id, "VAZ-01.dxf", SampleFiles.Dxf(Plan));
        // Son değişen proje önce; aynı adlı pafta farklı projede ilk sürümdür.
        Assert.Equal(["B", "A"], (await _projects.ListAsync()).Select(x => x.Name));
        Assert.Equal(1, (await _files.ListAsync(b.Id)).Single().Version);

        await _markups.AddAsync(f.Id, new MarkupInput(1, 2, 1, "Not"));
        Assert.Equal("A2", (await _projects.RenameAsync(a.Id, " A2 ")).Name);
        await Assert.ThrowsAsync<BusinessRuleException>(() => _projects.RenameAsync(a.Id, "   "));
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _projects.CreateAsync(new string('x', ProjectService.MaxNameLength + 1))
        );

        var before = StoredFiles().Count;
        await _projects.DeleteAsync(a.Id);
        Assert.Equal(["B"], (await _projects.ListAsync()).Select(x => x.Name));
        Assert.False(await _db.Markups.AnyAsync(TestContext.Current.CancellationToken));
        Assert.Equal(before - 1, StoredFiles().Count);
        await Assert.ThrowsAsync<NotFoundException>(() => _projects.GetAsync(a.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => _files.ListAsync(a.Id));
    }

    [Fact]
    public async Task Markups_are_responded_closed_and_deleted_only_while_untouched()
    {
        var p = await _projects.CreateAsync("Notlar");
        var vaz = await Upload(p.Id, "VAZ-01.dxf", SampleFiles.Dxf(Plan));
        var pdf = await Upload(p.Id, "ELK-01.pdf", SampleFiles.Pdf("a", "b"));
        var rect = new MarkupInput(
            10,
            40,
            1,
            "Çekme mesafesi eksik",
            Kind: "rect",
            Shape: "{\"points\":[[10,20],[30.5,40]]}",
            Color: "#E11D48"
        );

        var m = await _markups.AddAsync(vaz.Id, rect);
        Assert.Equal(("rect", "dxf", "#e11d48", "Test Kullanıcısı"), (m.Kind, m.Space, m.Color, m.Author));
        m = await _markups.RespondAsync(m.Id, " R1 sürümünde düzeltildi. ");
        Assert.Equal(("R1 sürümünde düzeltildi.", "Test Kullanıcısı"), (m.Response, m.ResponseBy));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _markups.DeleteAsync(m.Id)); // açıklanmış
        m = await _markups.SetResolvedAsync(m.Id, true);
        Assert.True(m.IsResolved);
        await Assert.ThrowsAsync<BusinessRuleException>(() => _markups.RespondAsync(m.Id, "y"));
        m = await _markups.SetResolvedAsync(m.Id, false);
        Assert.Equal((false, (string?)null), (m.IsResolved, m.ResolvedBy));
        m = await _markups.RespondAsync(m.Id, "  "); // boş açıklama siler
        Assert.Null(m.Response);

        var pin = await _markups.AddAsync(vaz.Id, new MarkupInput(1, 2, 1, "Kot bilgisi yok"));
        Assert.Null(pin.Kind);
        await _markups.SetResolvedAsync(pin.Id, true);
        await Assert.ThrowsAsync<BusinessRuleException>(() => _markups.DeleteAsync(pin.Id)); // kapatılmış
        await _markups.SetResolvedAsync(pin.Id, false);
        await _markups.DeleteAsync(pin.Id);
        await _markups.DeleteAsync(m.Id);
        Assert.Empty(await _markups.ListAsync(p.Id, vaz.Id));

        // PDF paftasında yalnızca not; DXF'i olmayan dosyada çizim görünümü yok; geçersiz şekil reddedilir.
        var note = await _markups.AddAsync(pdf.Id, new MarkupInput(0.5, 0.5, 2, "Ölçek yok"));
        Assert.Equal(("pdf", 2), (note.Space, note.Page));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _markups.AddAsync(pdf.Id, rect with { Space = "pdf" }));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _markups.AddAsync(pdf.Id, rect with { Space = "dxf" }));
        var e = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _markups.AddAsync(vaz.Id, rect with { Shape = "{\"points\":[[10,20]]}" })
        );
        Assert.Contains("2 nokta", e.Message);
        await Assert.ThrowsAsync<BusinessRuleException>(() => _markups.AddAsync(vaz.Id, rect with { X = double.NaN }));
        Assert.Equal([note.Id], (await _markups.ListAsync(p.Id, null)).Select(x => x.Id));
    }

    [Fact]
    public async Task Schema_upgrade_adds_missing_columns_without_losing_data()
    {
        var p = await _projects.CreateAsync("Eski şema");
        var f = await Upload(p.Id, "MIM-01.pdf", SampleFiles.Pdf("a", "b"));
        await _markups.AddAsync(f.Id, new MarkupInput(0.5, 0.5, 1, "Not"));
        // Önceki sürümün şeması: yeni sütunlar yok.
        foreach (
            var sql in new[]
            {
                "ALTER TABLE Files DROP COLUMN EmbeddedDxfKey",
                "ALTER TABLE Markups DROP COLUMN Space",
                "ALTER TABLE Markups DROP COLUMN Color",
            }
        )
        {
            await _db.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken);
        }

        var added = await DatabaseInitializer.AddMissingColumnsAsync(_db);
        Assert.Equal(["Files.EmbeddedDxfKey", "Markups.Color", "Markups.Space"], added.Order());
        _db.ChangeTracker.Clear();
        Assert.Equal("MIM-01.pdf", (await _db.Files.SingleAsync(TestContext.Current.CancellationToken)).FileName);
        var note = await _db.Markups.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(("Not", (string?)null), (note.Text, note.Space));
        Assert.Empty(await DatabaseInitializer.AddMissingColumnsAsync(_db));
    }
}
