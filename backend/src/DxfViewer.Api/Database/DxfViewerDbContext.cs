using DxfViewer.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace DxfViewer.Api.Database;

public class DxfViewerDbContext(DbContextOptions<DxfViewerDbContext> options) : DbContext(options)
{
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectFile> Files => Set<ProjectFile>();
    public DbSet<Markup> Markups => Set<Markup>();

    /// <summary>
    /// Tüm tarihler UTC saklanır ve UTC olarak okunur. SQLite tarih türünü tutmadığından okunan değerler açıkça UTC
    /// işaretlenir; aksi hâlde JSON'a saat dilimi bilgisi olmadan yazılır.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcConverter>();
    }

    private sealed class UtcConverter()
        : ValueConverter<DateTime, DateTime>(
            v => v.Kind == DateTimeKind.Utc ? v : DateTime.SpecifyKind(v, DateTimeKind.Utc),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc)
        );

    private sealed class NullableUtcConverter()
        : ValueConverter<DateTime?, DateTime?>(
            v =>
                v == null ? v
                : v.Value.Kind == DateTimeKind.Utc ? v
                : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc),
            v => v == null ? v : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc)
        );

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Project>().HasMany(x => x.Files).WithOne().HasForeignKey(d => d.ProjectId);
        modelBuilder
            .Entity<ProjectFile>()
            .HasIndex(x => new
            {
                x.ProjectId,
                x.Discipline,
                x.Version,
            });
        modelBuilder.Entity<Markup>().HasIndex(x => x.FileId);
        modelBuilder.Entity<Markup>().HasIndex(x => x.ProjectId);
    }
}
