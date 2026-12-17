using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace DxfViewer.Api.Database;

/// <summary>
/// Prototipte şema modelden oluşturulur (EnsureCreated); üretimde EF Core migration'ları ile sürümlenir.
/// EnsureCreated var olan veritabanına dokunmadığından, modele eklenen sütunlar SQLite veritabanına önce veri
/// korunarak eklenir (ALTER TABLE … ADD COLUMN; bkz. <see cref="AddMissingColumnsAsync"/>). Eklenemeyen bir değişiklik
/// (ör. tablo/sütun adı değişikliği) kalırsa eski veritabanı yeni kodla açılmaz: "Database:RecreateOnSchemaChange"
/// açıkken veritabanı bu durumda silinip boş olarak yeniden oluşturulur.
/// </summary>
public static class DatabaseInitializer
{
    public static async Task InitializeAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DxfViewerDbContext>();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var log = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DatabaseInitializer));

        if (await db.Database.CanConnectAsync() && await AddMissingColumnsAsync(db) is { Count: > 0 } added)
        {
            log.LogInformation("Veritabanı şeması güncellendi; eklenen sütunlar: {Columns}.", string.Join(", ", added));
        }

        if (
            config.GetValue("Database:RecreateOnSchemaChange", false)
            && await db.Database.CanConnectAsync()
            && await MissingSchemaObjectAsync(db) is { } missing
        )
        {
            log.LogWarning(
                "Veritabanı şeması modelle uyuşmuyor ({Missing} yok); SQLite veritabanı yeniden oluşturuluyor.",
                missing
            );
            await db.Database.EnsureDeletedAsync();
        }

        // Yeni veritabanı boş başlar; örnek mimari projeler masaüstü paketinin örnek veri arşivindedir (bkz. Desktop).
        await db.Database.EnsureCreatedAsync();
    }

    /// <summary>
    /// Var olan tablolara modelde olup veritabanında bulunmayan sütunları ekler; kayıtlar korunur. Boş bırakılabilen
    /// sütunlar NULL, sayı/mantıksal/metin sütunları 0 ya da '' varsayılanıyla eklenir; varsayılanı belirsiz olan
    /// (ör. tarih) sütun eklenmez ve yeniden oluşturma denetimine kalır. Eklenen sütunların listesi döner.
    /// </summary>
    public static async Task<List<string>> AddMissingColumnsAsync(DxfViewerDbContext db)
    {
        var added = new List<string>();
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync();
        try
        {
            foreach (var entity in db.Model.GetEntityTypes())
            {
                if (entity.GetTableName() is not { } table)
                {
                    continue;
                }

                var columns = await ColumnsAsync(connection, table);
                if (columns.Count == 0)
                {
                    continue;
                }

                var store = StoreObjectIdentifier.Table(table, entity.GetSchema());
                foreach (var property in entity.GetProperties())
                {
                    if (property.GetColumnName(store) is not { } column || columns.Contains(column))
                    {
                        continue;
                    }

                    var nullable = property.IsColumnNullable(store);
                    var fallback = nullable ? null : DefaultValue(property.ClrType);
                    if (!nullable && fallback is null)
                    {
                        continue;
                    }

                    await using var command = connection.CreateCommand();
                    command.CommandText =
                        $"ALTER TABLE {Quote(table)} ADD COLUMN {Quote(column)} {property.GetColumnType()}"
                        + (nullable ? "" : $" NOT NULL DEFAULT {fallback}");
                    await command.ExecuteNonQueryAsync();
                    columns.Add(column);
                    added.Add($"{table}.{column}");
                }
            }
            return added;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static string? DefaultValue(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string))
        {
            return "''";
        }

        return
            type.IsEnum
            || type == typeof(bool)
            || type == typeof(int)
            || type == typeof(long)
            || type == typeof(short)
            || type == typeof(byte)
            || type == typeof(double)
            || type == typeof(float)
            ? "0"
            : null;
    }

    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";

    private static async Task<HashSet<string>> ColumnsAsync(System.Data.Common.DbConnection connection, string table)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT name FROM pragma_table_info('{table.Replace("'", "''")}')";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            columns.Add(reader.GetString(0));
        }

        return columns;
    }

    /// <summary>Modeldeki tablo veya sütunlardan veritabanında bulunmayan ilki; şema güncelse null.</summary>
    private static async Task<string?> MissingSchemaObjectAsync(DxfViewerDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync();
        try
        {
            string? firstMissing = null;
            var existingTables = 0;
            foreach (var entity in db.Model.GetEntityTypes())
            {
                if (entity.GetTableName() is not { } table)
                {
                    continue;
                }

                var columns = await ColumnsAsync(connection, table);
                if (columns.Count == 0)
                {
                    firstMissing ??= table;
                    continue;
                }
                existingTables++;
                var store = StoreObjectIdentifier.Table(table, entity.GetSchema());
                var missingColumn = entity
                    .GetProperties()
                    .Select(p => p.GetColumnName(store))
                    .FirstOrDefault(c => c is not null && !columns.Contains(c));
                firstMissing ??= missingColumn is null ? null : $"{table}.{missingColumn}";
            }
            // Modelin hiçbir tablosu yoksa: boş veritabanı (ilk çalıştırma) ya da tamamen eski bir şema.
            if (existingTables == 0)
            {
                return await AnyTableAsync(connection) ? firstMissing : null;
            }

            return firstMissing;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    /// <summary>Veritabanında başka (eski adlı) tablolar var mı.</summary>
    private static async Task<bool> AnyTableAsync(System.Data.Common.DbConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'";
        return Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture) > 0;
    }
}
