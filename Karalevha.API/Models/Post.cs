using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace Karalevha.API.Models
{
    public class Post
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [MaxLength(1000)]
        public string Content { get; set; } = string.Empty;

        public int Likes { get; set; } = 0;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime? EditedAt { get; set; }

        /// <summary>Metindeki #etiketler (küçük harf, en fazla 5)</summary>
        public List<string> Tags { get; set; } = new();

        /// <summary>Gönderideki resimler (en fazla 4): /uploads/posts/... adresleri</summary>
        public List<string> Images { get; set; } = new();

        /// <summary>Alıntılanan gönderi (alıntı silinirse boşalır)</summary>
        public int? QuotedPostId { get; set; }
        public Post? QuotedPost { get; set; }

        // Foreign Key
        [Required]
        public int UserId { get; set; }
        
        [ForeignKey("UserId")]
        public User? User { get; set; }
    }
}
