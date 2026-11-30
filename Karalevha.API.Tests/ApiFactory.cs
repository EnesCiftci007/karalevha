using Karalevha.API.Data;
using Karalevha.API.Services;
using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Karalevha.API.Tests;

/// <summary>
/// Testlerin API'si: gerçek PostgreSQL üzerinde (PostgreSQL'e özgü sorgular ve migration'lar da sınansın),
/// her çalıştırmada sıfırdan kurulan ayrı bir test veritabanıyla.
///
/// Veritabanı: KARALEVHA_TEST_DB ortam değişkeni (CI bunu verir). Yoksa API'nin user-secrets'taki
/// bağlantısı alınır ve veritabanı adı karalevha_test yapılır; geliştirme verisine dokunulmaz.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string AdminName = "test_yonetici";
    public const string OwnerName = "test_kurucu";
    /// <summary>Testlerdeki Owner kurulum anahtarı (gerçek değil)</summary>
    public const string BootstrapToken = "test-kurulum-anahtari-otuz-iki-karakterden-uzun";
    public const string Password = "Test-Sifre-2026!";
    public const string JwtKey = "test-anahtari-en-az-otuz-iki-bayt-uzunlugunda-0123456789";

    /// <summary>Test sırasında değiştirilebilen ayarlar (ör. Auth:RequireEmailVerification)</summary>
    public Toggles Settings { get; } = new();

    /// <summary>Gönderilen e-postalar: gerçek e-posta yerine burada toplanır</summary>
    public FakeEmail Email { get; } = new();

    /// <summary>API'nin yazdığı günlük satırları (gizli değer sızıyor mu diye bakmak için)</summary>
    public LogSink Logs { get; } = new();

    private readonly string _storageRoot;
    private readonly bool _ownsStorage;

    public ApiFactory() : this(secondOf: null) { }

    /// <summary>
    /// secondOf verilirse: aynı veritabanını ve depoyu kullanan ikinci bir API örneği (ayrı süreç gibi; kendi
    /// belleği, kendi önbelleği). Veritabanı sıfırlanmaz.
    /// </summary>
    private ApiFactory(ApiFactory? secondOf)
    {
        var connection = TestConnectionString();
        _ownsStorage = secondOf == null;
        _storageRoot = secondOf?._storageRoot ?? Path.Combine(Path.GetTempPath(), "karalevha-test-" + Guid.NewGuid().ToString("N")[..8]);
        if (secondOf == null) ResetDatabase(connection);
        else secondOf.CreateClient(); // ilk örnek veritabanını kurmuş olsun

        // Program, ayarları builder kurulurken okur: ortam değişkenleri en erken ve en güvenilir yol
        var settings = new Dictionary<string, string>
        {
            ["ConnectionStrings__DefaultConnection"] = connection,
            ["Jwt__Key"] = JwtKey,
            ["Jwt__Issuer"] = "Karalevha.API",
            ["Jwt__Audience"] = "Karalevha.Client",
            // Roller yapılandırmadan gelmez; testler rolü veritabanından atar (SetRoleAsync)
            ["Bootstrap__OwnerToken"] = BootstrapToken,
            // Eski, tehlikeli ayarlar bilerek duruyor: artık yok sayılmalılar. Biri yapılandırmadan rol vermeyi
            // geri getirirse RoleTests.Kayit_hicbir_adla_rol_vermez ("sero", "admin") kırılır.
            ["OwnerUsername"] = "sero",
            ["Admins__0"] = "admin",
            // Doğrulama bağlantısındaki site adresi
            ["Cors__Origins__0"] = "http://localhost:5173",
            ["RateLimits__Disabled"] = "true",
            ["Storage__Provider"] = "local",
            ["Storage__LocalRoot"] = _storageRoot,
        };
        foreach (var (key, value) in settings) Environment.SetEnvironmentVariable(key, value);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Testing": geliştiricinin user-secrets'ı (gerçek e-posta anahtarı vb.) yüklenmez
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration(config => config.Add(Settings));
        builder.ConfigureTestServices(services =>
        {
            foreach (var d in services.Where(d => d.ServiceType == typeof(IEmailService)).ToList()) services.Remove(d);
            services.AddSingleton<IEmailService>(Email);
            services.AddSingleton<Microsoft.Extensions.Logging.ILoggerProvider>(Logs);
        });
    }

    /// <summary>Depodaki dosyanın diskteki yeri (yerel depo, Storage:LocalRoot)</summary>
    public string StoragePath(string key) => Path.Combine(_storageRoot, key.Replace('/', Path.DirectorySeparatorChar));

    public T Service<T>() where T : notnull => Services.GetRequiredService<T>();

    public AppDbContext NewDb() => Services.CreateScope().ServiceProvider.GetRequiredService<AppDbContext>();

    /// <summary>Aynı veritabanına bağlı ikinci bir API örneği (çok örnekli yayın senaryoları için)</summary>
    public ApiFactory SecondInstance()
    {
        var second = new ApiFactory(this);
        second.CreateClient();
        return second;
    }

    /// <summary>Bu örneğin rol değişikliği dinleyicisi bağlandı mı (bağlanana kadar roller her istekte okunur)</summary>
    public async Task WaitForRoleListenerAsync()
    {
        var roles = Service<CurrentUser>();
        for (var i = 0; i < 100 && !roles.IsListening; i++) await Task.Delay(50);
        if (!roles.IsListening) throw new TimeoutException("Rol dinleyicisi bağlanmadı");
    }

    /// <summary>
    /// Test kurulumu: kişiye veritabanında rol verir ve API'nin bellekteki rolünü günceller (Owner'ın
    /// rol ekranından yaptığı gibi). Owner verilirse var olan Owner önce Admin'e düşer (tek-Owner kuralı).
    /// </summary>
    public async Task SetRoleAsync(string username, string role)
    {
        using var db = NewDb();
        var cache = Service<CurrentUser>();
        if (role == Karalevha.API.Models.Roles.Owner)
        {
            var owners = await db.Users.Where(u => u.Role == Karalevha.API.Models.Roles.Owner && u.Username != username).ToListAsync();
            foreach (var owner in owners) owner.Role = Karalevha.API.Models.Roles.Admin;
            await db.SaveChangesAsync();
            foreach (var owner in owners) await cache.RoleChangedAsync(db, owner.Id);
        }
        var user = await db.Users.SingleAsync(u => u.Username == username);
        user.Role = role;
        await db.SaveChangesAsync();
        await cache.RoleChangedAsync(db, user.Id);
    }

    /// <summary>Kulübün Owner'ını User'a düşürür (Owner kurulum testleri için)</summary>
    public async Task ClearOwnerAsync()
    {
        using var db = NewDb();
        var owners = await db.Users.Where(u => u.Role == Karalevha.API.Models.Roles.Owner).ToListAsync();
        foreach (var owner in owners) owner.Role = Karalevha.API.Models.Roles.User;
        await db.SaveChangesAsync();
        foreach (var owner in owners) await Service<CurrentUser>().RoleChangedAsync(db, owner.Id);
    }

    private static string TestConnectionString()
    {
        if (Environment.GetEnvironmentVariable("KARALEVHA_TEST_DB") is { Length: > 0 } fromEnv) return fromEnv;

        var secrets = new ConfigurationBuilder().AddUserSecrets("a5787341-5829-460d-8091-637a6db8469a").Build();
        var dev = secrets.GetConnectionString("DefaultConnection")
                  ?? throw new InvalidOperationException("Test veritabanı yok: KARALEVHA_TEST_DB ortam değişkenini verin.");
        return new NpgsqlConnectionStringBuilder(dev) { Database = "karalevha_test" }.ConnectionString;
    }

    /// <summary>Test veritabanını siler; API açılışta migration'larla yeniden kurar</summary>
    private static void ResetDatabase(string connection)
    {
        var target = new NpgsqlConnectionStringBuilder(connection);
        if (!target.Database!.Contains("test", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Güvenlik: test veritabanının adında 'test' geçmeli ({target.Database}).");

        var admin = new NpgsqlConnectionStringBuilder(connection) { Database = "postgres", Pooling = false };
        using var conn = new NpgsqlConnection(admin.ConnectionString);
        conn.Open();
        using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{target.Database}\" WITH (FORCE)", conn);
        cmd.ExecuteNonQuery();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!_ownsStorage) return;
        try { if (Directory.Exists(_storageRoot)) Directory.Delete(_storageRoot, recursive: true); } catch { /* geçici klasör */ }
    }
}

/// <summary>Bütün testler tek API'yi ve tek veritabanını paylaşır, sırayla çalışır</summary>
[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}

/// <summary>Çalışırken değiştirilebilen yapılandırma; istek anında okunan ayarlar için</summary>
public sealed class Toggles : ConfigurationProvider, IConfigurationSource
{
    public IConfigurationProvider Build(IConfigurationBuilder builder) => this;

    public void Set(string key, string? value)
    {
        if (value == null) Data.Remove(key); else Data[key] = value;
        OnReload();
    }

    /// <summary>using bloğu bitince ayar eski haline döner</summary>
    public IDisposable Scoped(string key, string value)
    {
        Set(key, value);
        return new Reset(() => Set(key, null));
    }

    private sealed class Reset(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}

/// <summary>Doğrulama ve şifre sıfırlama bağlantılarını gönderilmiş gibi saklar</summary>
public sealed class FakeEmail : IEmailService
{
    private readonly ConcurrentDictionary<string, List<string>> _sent = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>false: e-posta altyapısı yokmuş gibi (canlıda anahtar tanımlanmamış)</summary>
    public bool CanSend { get; set; } = true;

    public Task SendVerificationEmailAsync(string toEmail, string verificationLink)
    {
        _sent.GetOrAdd(toEmail, _ => new List<string>()).Add(verificationLink);
        return Task.CompletedTask;
    }

    public Task SendPasswordResetEmailAsync(string toEmail, string resetLink)
    {
        _sent.GetOrAdd(toEmail, _ => new List<string>()).Add(resetLink);
        return Task.CompletedTask;
    }

    public IReadOnlyList<string> SentTo(string email) => _sent.TryGetValue(email, out var list) ? list : Array.Empty<string>();

    /// <summary>Son bağlantıdaki kod</summary>
    public string LastToken(string email)
    {
        var link = SentTo(email).Last();
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(link).Query);
        return query["token"]!;
    }
}

/// <summary>Günlüğe yazılanları bellekte toplar</summary>
public sealed class LogSink : Microsoft.Extensions.Logging.ILoggerProvider
{
    private readonly ConcurrentQueue<(string Category, string Text)> _entries = new();

    public IEnumerable<string> From(string category) => _entries.Where(e => e.Category == category).Select(e => e.Text);

    public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => new Logger(categoryName, _entries);
    public void Dispose() { }

    private sealed class Logger(string category, ConcurrentQueue<(string, string)> entries) : Microsoft.Extensions.Logging.ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => logLevel >= Microsoft.Extensions.Logging.LogLevel.Warning;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel)) entries.Enqueue((category, formatter(state, exception)));
        }
    }
}
