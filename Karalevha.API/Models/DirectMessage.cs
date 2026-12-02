using System.ComponentModel.DataAnnotations;

namespace Karalevha.API.Models
{
    /// <summary>Birebir özel mesaj. Yalnızca gönderen ve alıcı görür (şikâyet edilirse yöneticiler özetini).</summary>
    public class DirectMessage
    {
        public int Id { get; set; }

        public int SenderId { get; set; }
        public User? Sender { get; set; }

        public int RecipientId { get; set; }
        public User? Recipient { get; set; }

        [Required, MaxLength(2000)]
        public string Content { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>Alıcı okuduysa ne zaman</summary>
        public DateTime? ReadAt { get; set; }
    }
}
