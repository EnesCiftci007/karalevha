using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Karalevha.API.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Karalevha.API.Controllers
{
    /// <summary>
    /// Tarayıcıda oluşan beklenmeyen hatalar (sayfa çöktü, yakalanmamış hata) buraya bildirilir ve API'nin
    /// günlüğüne yazılır; canlıda hata olunca haberimiz olsun diye. Dış bir servise veri gitmez.
    ///
    /// Günlüğe kişisel veri ve gizli değer yazılmasın diye: adresin yalnızca yolu tutulur (sorgu dizesi,
    /// ör. şifre sıfırlama kodu atılır), metinlerdeki e-posta adresleri ve uzun kodlar maskelenir,
    /// uzunluklar kısıtlanır. Kişi giriş yapmışsa yalnızca kullanıcı numarası yazılır.
    /// </summary>
    [Route("api/istemci-hatasi")]
    [ApiController]
    public class ClientErrorsController(ILogger<ClientErrorsController> log) : ControllerBase
    {
        public class ClientErrorDto
        {
            [Required]
            [StringLength(2000)]
            public string Message { get; set; } = string.Empty;

            [StringLength(8000)]
            public string? Stack { get; set; }

            [StringLength(2000)]
            public string? Url { get; set; }

            [StringLength(20)]
            public string? Kind { get; set; }
        }

        private static readonly Regex Email = new(@"[\w.+-]+@[\w-]+\.[\w.-]+", RegexOptions.Compiled);
        // Jeton/kod gibi uzun rastgele değerler (sorgu dizesi dışında da geçebilir)
        private static readonly Regex Secret = new(@"[A-Za-z0-9_\-]{32,}", RegexOptions.Compiled);
        private static readonly string[] Kinds = { "render", "window", "promise" };

        public static string Clean(string? text, int max)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var cleaned = Secret.Replace(Email.Replace(text, "[e-posta]"), "[gizli]");
            cleaned = cleaned.Replace('\r', ' ');
            return cleaned.Length > max ? cleaned[..max] + "…" : cleaned;
        }

        /// <summary>Adresin yalnızca yolu: sorgu dizesi ve # sonrası atılır</summary>
        public static string PathOnly(string? url)
        {
            if (string.IsNullOrEmpty(url)) return string.Empty;
            var path = Uri.TryCreate(url, UriKind.Absolute, out var abs) ? abs.AbsolutePath : url.Split('?', '#')[0];
            return Clean(path, 200);
        }

        [HttpPost]
        [EnableRateLimiting("ClientErrorLimiter")]
        public IActionResult Report(ClientErrorDto dto)
        {
            var kind = Kinds.Contains(dto.Kind) ? dto.Kind : "bilinmiyor";
            log.LogError("İstemci hatası ({Kind}) {Path} kullanıcı={UserId}: {Message}\n{Stack}",
                kind, PathOnly(dto.Url), CurrentUser.IdOf(User)?.ToString() ?? "-",
                Clean(dto.Message, 500), Clean(dto.Stack, 3000));
            return NoContent();
        }
    }
}
