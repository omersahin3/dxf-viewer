namespace DxfViewer.Api.Services;

public static class ClockExtensions
{
    public static DateTime Now(this TimeProvider clock) => clock.GetUtcNow().UtcDateTime;
}

/// <summary>Elle ilerletilebilen saat; testlerde sürümlerin yükleme zamanlarını ayırmak için kullanılır.</summary>
public sealed class AdjustableClock(DateTime startUtc) : TimeProvider
{
    public DateTime Time { get; set; } = startUtc;

    public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Time, DateTimeKind.Utc));

    public void Advance(TimeSpan lifetime) => Time = Time.Add(lifetime);
}

/// <summary>
/// Uygulamayı kullanan kişinin adı: yüklemelere ve notlara yazılır. Uygulama tek kullanıcılıdır ve giriş yoktur;
/// ad "Viewer:UserName" ayarından, yoksa bilgisayardaki kullanıcı adından gelir.
/// </summary>
public sealed record LocalUser(string Name);
