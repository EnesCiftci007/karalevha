using System;
using System.ComponentModel.DataAnnotations;

namespace Karalevha.API.Models
{
    public class User
    {
        [Key]
        public int Id { get; set; }
        
        [Required]
        [MaxLength(50)]
        public string Username { get; set; } = string.Empty;

        [MaxLength(50)]
        public string NormalizedUsername { get; set; } = string.Empty;
        
        [Required]
        [EmailAddress]
        [MaxLength(100)]
        public string Email { get; set; } = string.Empty;
        
        [Required]
        public string PasswordHash { get; set; } = string.Empty;
        
        public string? AvatarSeed { get; set; } // Dicebear bottts için
        
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>Profildeki kısa tanıtım</summary>
        [MaxLength(300)]
        public string? Bio { get; set; }

        /// <summary>Profil fotoğrafı: /uploads/avatars/... (yoksa baş harf gösterilir)</summary>
        [MaxLength(200)]
        public string? AvatarPath { get; set; }

        /// <summary>Kulüp yöneticisinin verdiği kısa rozet (ör. "Maker", "Mentor"); profilde ve gönderilerde görünür</summary>
        [MaxLength(24)]
        public string? Badge { get; set; }

        /// <summary>Profildeki kişisel bağlantı (portfolyo, GitHub vb.; http/https)</summary>
        [MaxLength(200)]
        public string? Website { get; set; }

        /// <summary>İlgi alanları: akışta bu etiketli yeni gönderiler öne çıkar</summary>
        public List<string> Interests { get; set; } = new();

        /// <summary>"User", "Admin" ya da "Owner". Owner rolleri dağıtır; Admin ve Owner kulüp yöneticisidir.</summary>
        [Required]
        [MaxLength(20)]
        public string Role { get; set; } = Roles.User;

        /// <summary>Bu ana kadar hesap askıda: giriş yapamaz, bir şey yazamaz</summary>
        public DateTime? BannedUntil { get; set; }

        // E-posta doğrulama (Auth:RequireEmailVerification açıksa kullanılır)
        public bool EmailConfirmed { get; set; } = true;
        [MaxLength(100)]
        public string? EmailVerificationToken { get; set; }
        public DateTime? EmailVerificationTokenExpiresAt { get; set; }

        /// <summary>
        /// Oturum sürümü: oturum jetonunda da yazar. Şifre değişince ya da "her yerden çık" denince artar ve
        /// eski jetonlar (başka cihazlarda açık kalmış oturumlar) geçersiz olur.
        /// </summary>
        public int SessionVersion { get; set; }

        // Şifre sıfırlama: e-postayla gelen tek kullanımlık kodun SHA-256 özeti ve son geçerlilik zamanı
        [MaxLength(100)]
        public string? PasswordResetToken { get; set; }
        public DateTime? PasswordResetTokenExpiresAt { get; set; }
    }

    public static class Roles
    {
        public const string User = "User";
        public const string Admin = "Admin";
        public const string Owner = "Owner";

        public static bool IsStaff(string? role) => role == Admin || role == Owner;
    }
}
