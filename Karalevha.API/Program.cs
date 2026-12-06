using System.Text;
using System.Threading.RateLimiting;
using Karalevha.API.Data;
using Karalevha.API.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;

Directory.CreateDirectory(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads", "stl"));
Directory.CreateDirectory(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads", "models"));
Directory.CreateDirectory(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads", "makes"));

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    // Kaç vekil sunucudan geçildiği: Render tek başına 1; site Vercel üzerinden API'ye yönlendiriyorsa
    // (Vercel → Render) 2. Yanlışsa ziyaretçinin IP'si yerine vekilin IP'si görünür ve istek sınırları
    // (ör. dakikada 5 giriş denemesi) herkes için ortak işler.
    options.ForwardLimit = builder.Configuration.GetValue("Proxy:ForwardLimit", 1);
});

var allowedOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>()
                     ?? (builder.Environment.IsDevelopment()
                        ? new[] { "http://localhost:5173" }
                        : new[] { "https://karalevha.vercel.app" });

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowReact", policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

// Askıdaki hesaplar okuyabilir ama yazamaz (Filters/BanFilter.cs)
builder.Services.AddControllers(options => options.Filters.Add<Karalevha.API.Filters.BanFilter>());
builder.Services.AddSignalR();
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("veritabani", tags: new[] { "hazir" });
builder.Services.AddSingleton<ObaFileStorage>();
// Yüklenen dosyaların deposu: yerel disk ya da S3 uyumlu (Cloudflare R2). Bkz. Services/FileStore.cs
builder.Services.AddFileStore(builder.Configuration);
builder.Services.AddSingleton<CurrentUser>();
// Başka bir API örneği rol değiştirince bu örneğin rol önbelleği silinsin (PostgreSQL LISTEN/NOTIFY)
builder.Services.AddHostedService<RoleChangeListener>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<ObaAccess>();
builder.Services.AddScoped<AccountDeletion>();
// Canlı sohbet bağlantıları ve erişim değişince yeniden kontrol (gizli kanallar)
builder.Services.AddSingleton<ChatConnections>();
builder.Services.AddSingleton<Presence>();
// Canlı olaylar bütün API örneklerine (PostgreSQL NOTIFY; dinleyicisi RoleChangeListener)
builder.Services.AddSingleton<HubRelay>();
builder.Services.AddScoped<ChannelAccessGuard>();
builder.Services.AddHttpClient<IEmailService, EmailService>();
builder.Services.AddMemoryCache();
// Hesap başına yanlış şifre sınırı (IP'den bağımsız)
builder.Services.AddSingleton<LoginThrottle>();
builder.Services.AddHttpClient<RepoService>();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

// E-posta doğrulaması açık ama gönderecek anahtar yoksa kimse kayıt olamaz: sunucu açılmadan söylesin
if (builder.Configuration.GetValue("Auth:RequireEmailVerification", false) && !builder.Environment.IsDevelopment()
    && string.IsNullOrWhiteSpace(builder.Configuration["Resend:ApiKey"]))
{
    throw new InvalidOperationException("Auth:RequireEmailVerification açık ama Resend:ApiKey tanımlı değil. Anahtarı verin ya da doğrulamayı kapatın.");
}

var jwtKey = builder.Configuration["Jwt:Key"] ?? throw new InvalidOperationException("JWT Key is missing from configuration.");
if (Encoding.UTF8.GetByteCount(jwtKey) < 32)
{
    throw new InvalidOperationException("Jwt:Key en az 32 bayt olmalı. (HS256 için gerekli minimum uzunluk)");
}

var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? throw new InvalidOperationException("Jwt:Issuer missing");
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? throw new InvalidOperationException("Jwt:Audience missing");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };
        // WebSocket bağlantıları başlık gönderemez; SignalR jetonu sorgu dizesinde taşır
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                // Authorization başlığı yoksa jeton HttpOnly oturum çerezinden okunur (tarayıcı; hub'lar dahil)
                if (string.IsNullOrEmpty(context.Request.Headers.Authorization) &&
                    context.Request.Cookies.TryGetValue(AuthCookie.Name, out var cookie) && !string.IsNullOrEmpty(cookie))
                    context.Token = cookie;
                return Task.CompletedTask;
            }
        };
    });

// Testlerde (RateLimits:Disabled) sınırlar fiilen kapanır; canlıda her zaman açık
var rateLimitsOff = builder.Configuration.GetValue<bool>("RateLimits:Disabled");
int Limit(int permits) => rateLimitsOff ? 1_000_000 : permits;

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("AuthLimiter", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                Window = TimeSpan.FromMinutes(1),
                PermitLimit = Limit(5)
            }));

    options.AddPolicy("UploadLimiter", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                Window = TimeSpan.FromMinutes(1),
                PermitLimit = Limit(2)
            }));

    // Gizli oba şifresi denemeleri: kişi başına dakikada 5
    // Proje parçaları (model, çizim, devre, kod): proje kurulurken birkaç dosya art arda yüklenir
    options.AddPolicy("PartUploadLimiter", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "anon",
            _ => new FixedWindowRateLimiterOptions
            {
                Window = TimeSpan.FromMinutes(1),
                PermitLimit = Limit(20)
            }));
    // Şikâyet: kişi başına dakikada 10 (yanlışlıkla art arda basma ve kötüye kullanım)
    options.AddPolicy("ReportLimiter", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                Window = TimeSpan.FromMinutes(1),
                PermitLimit = Limit(10)
            }));
    options.AddPolicy("JoinLimiter", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                Window = TimeSpan.FromMinutes(1),
                PermitLimit = Limit(5)
            }));

    // Sohbete dosya gönderme: STL yüklemeden daha sık olur ama yine de sınırlı
    options.AddPolicy("ChatFileLimiter", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                Window = TimeSpan.FromMinutes(1),
                PermitLimit = Limit(10)
            }));

    // Kod görüntüleyici (GitHub/GitLab proxy) ve genel arama için IP/kullanıcı başına dakika sınırı
    options.AddPolicy("CodeLimiter", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                Window = TimeSpan.FromMinutes(1),
                PermitLimit = Limit(60)
            }));

    // Tarayıcı hata bildirimleri: günlüğü doldurmasın diye kişi/IP başına dakikada 10
    options.AddPolicy("ClientErrorLimiter", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                Window = TimeSpan.FromMinutes(1),
                PermitLimit = Limit(10)
            }));

    options.AddPolicy("SearchLimiter", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                Window = TimeSpan.FromMinutes(1),
                PermitLimit = Limit(60)
            }));
});

var app = builder.Build();

// Tek seferlik: eski yerel dosyaları yapılandırılmış depoya (ör. R2) kopyala ve çık
if (args.Contains("--depoya-aktar"))
    return await FileStoreSetup.CopyLocalToStoreAsync(app.Services);

// YAYINDA (PRODUCTION) VERİTABANI MIGRATION'LARINI OTOMATİK UYGULA
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();


    // Eski sürümlerde oba şifreleri düz metin saklanıyordu; kalanları bir kerelik BCrypt özetine çevir
    var plainPasswords = db.Obalar.Where(o => o.JoinPassword != null && !o.JoinPassword.StartsWith("$2")).ToList();
    foreach (var oba in plainPasswords)
        oba.JoinPassword = BCrypt.Net.BCrypt.HashPassword(oba.JoinPassword!.Trim());
    if (plainPasswords.Count > 0) db.SaveChanges();
}

app.UseForwardedHeaders();
app.UseExceptionHandler("/error");
if (!app.Environment.IsDevelopment())
    app.UseHsts();
app.UseHttpsRedirection();
app.Use(async (ctx, next) =>
{
    ctx.Response.OnStarting(() =>
    {
        ctx.Response.Headers.TryAdd("X-Content-Type-Options", "nosniff");
        ctx.Response.Headers.TryAdd("X-Frame-Options", "DENY");
        ctx.Response.Headers.TryAdd("Referrer-Policy", "no-referrer");
        return Task.CompletedTask;
    });
    await next();
});
app.UseCors("AllowReact");

// Yüklenen dosyalar diskte değil depoda (IFileStore): /uploads/... adresleri UploadsEndpoint'ten sunulur.
// wwwroot'ta başka statik dosya yok, statik dosya sunucusu gerekmiyor.

// Çerezle gelen değiştirici isteklerde X-KaraLevha başlığı zorunlu (sahte istek / CSRF koruması)
app.UseCsrfGuard();
app.UseAuthentication();
// Güncel rol (veritabanı ya da taze önbellek) isteğin kimliğine eklenir; yetki kontrolleri bunu okur
app.Use(async (ctx, next) =>
{
    await ctx.RequestServices.GetRequiredService<CurrentUser>().AttachAsync(ctx);
    await next();
});
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
app.MapUploads();
app.MapHub<Karalevha.API.Hubs.ChatHub>("/chathub");
app.MapHub<Karalevha.API.Hubs.NotificationHub>("/notificationhub");
// /health: süreç ayakta mı (platformun canlılık kontrolü). /health/hazir: veritabanına da ulaşıyor mu.
app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/hazir", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions { Predicate = c => c.Tags.Contains("hazir") });
// Hata kodu: kişi bildirince günlükte aynı hata bulunabilsin (hata günlüğe TraceId ile yazılır)
app.Map("/error", (HttpContext http, ILogger<Program> log) =>
{
    var code = System.Diagnostics.Activity.Current?.TraceId.ToString() ?? http.TraceIdentifier;
    var failure = http.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerPathFeature>();
    // Ayrıntılı yığın izini ara katman zaten yazar; bu satır kişinin gördüğü kodu o hataya bağlar
    log.LogError("Hata kodu {Code}: {Method} {Path} {Exception}", code, http.Request.Method,
        failure?.Path ?? http.Request.Path.Value, failure?.Error.GetType().Name);
    return Results.Json(new { message = $"Beklenmeyen bir hata oluştu. (Hata kodu: {code[..Math.Min(12, code.Length)]})", code }, statusCode: 500);
}).AllowAnonymous();

app.Run();
return 0;

/// <summary>Entegrasyon testleri (WebApplicationFactory) için görünür</summary>
public partial class Program { }
