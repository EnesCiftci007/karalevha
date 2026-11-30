namespace Karalevha.API.Services
{
    public interface IEmailService
    {
        /// <summary>E-posta gönderilebilir mi (anahtar tanımlı ya da geliştirmede günlüğe yazılıyor)</summary>
        bool CanSend { get; }

        Task SendVerificationEmailAsync(string toEmail, string verificationLink);

        Task SendPasswordResetEmailAsync(string toEmail, string resetLink);
    }
}
