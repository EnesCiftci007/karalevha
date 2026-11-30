using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Karalevha.API.Services
{
    public class EmailService : IEmailService
    {
        private readonly HttpClient _httpClient;
        private readonly IConfiguration _configuration;
        private readonly ILogger<EmailService> _logger;
        private readonly IWebHostEnvironment _env;

        public EmailService(HttpClient httpClient, IConfiguration configuration, ILogger<EmailService> logger, IWebHostEnvironment env)
        {
            _httpClient = httpClient;
            _configuration = configuration;
            _logger = logger;
            _env = env;
        }

        public bool CanSend => !string.IsNullOrEmpty(_configuration["Resend:ApiKey"]) || _env.IsDevelopment();

        public Task SendVerificationEmailAsync(string toEmail, string verificationLink) =>
            SendAsync(toEmail, verificationLink,
                subject: "KaraLevha: e-posta adresini doğrula",
                intro: "KaraLevha hesabını açmak için e-posta adresini doğrula:",
                button: "E-posta adresimi doğrula",
                outro: "Bağlantı 24 saat geçerli. Bu kaydı sen yapmadıysan bu e-postayı yok sayabilirsin.");

        public Task SendPasswordResetEmailAsync(string toEmail, string resetLink) =>
            SendAsync(toEmail, resetLink,
                subject: "KaraLevha: şifre sıfırlama",
                intro: "KaraLevha hesabın için şifre sıfırlama istendi. Yeni şifreni belirlemek için:",
                button: "Yeni şifre belirle",
                outro: "Bağlantı 1 saat geçerli ve bir kez kullanılabilir. Bunu sen istemediysen bu e-postayı yok say; şifren değişmez.");

        private async Task SendAsync(string toEmail, string link, string subject, string intro, string button, string outro)
        {
            var apiKey = _configuration["Resend:ApiKey"];
            var fromEmail = _configuration["Resend:FromEmail"] ?? "onboarding@resend.dev";

            if (string.IsNullOrEmpty(apiKey))
            {
                if (_env.IsDevelopment())
                {
                    // Yerelde gerçek e-posta yok: bağlantı günlüğe yazılır
                    _logger.LogWarning("Resend anahtarı yok, e-posta gönderilmedi (geliştirme). Kime: {To} Konu: {Subject} Bağlantı: {Link}", toEmail, subject, link);
                    return;
                }
                throw new InvalidOperationException("Resend API Key is missing in Production environment.");
            }

            var href = System.Net.WebUtility.HtmlEncode(link);
            var payload = new
            {
                from = $"KaraLevha <{fromEmail}>",
                to = new[] { toEmail },
                subject,
                html = $"<p>Merhaba,</p><p>{intro}</p><p><a href=\"{href}\">{button}</a></p><p>{outro}</p>",
                text = $"{intro}\n{link}\n\n{outro}",
            };

            var json = JsonSerializer.Serialize(payload);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            try
            {
                var request = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails")
                {
                    Content = content
                };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    var responseBody = await response.Content.ReadAsStringAsync();
                    _logger.LogError("Failed to send email via Resend. Status: {Status}, Body: {Body}", response.StatusCode, responseBody);
                    throw new Exception("Resend API returned an error.");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "E-posta gönderilemedi ({Subject}) {Email}", subject, toEmail);
                throw;
            }
        }
    }
}
