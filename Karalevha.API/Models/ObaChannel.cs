using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Karalevha.API.Models
{
    public class ObaChannel
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [MaxLength(50)]
        public string Name { get; set; } = string.Empty;

        [Required]
        [MaxLength(20)]
        public string Type { get; set; } = ObaChannelTypes.Text; // text, duyuru, pano, tablo, etkinlik, atolye (ObaChannelTypes)

        [Required]
        [MaxLength(50)]
        public string Category { get; set; } = "METİN KANALLARI";

        /// <summary>Bölümün (çadırın) içindeki masa: kanalları bir arada toplayan isteğe bağlı ara grup</summary>
        [MaxLength(40)]
        public string? Desk { get; set; }

        public int ObaId { get; set; }
        
        [ForeignKey("ObaId")]
        public Oba? Oba { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>Kanalı açan kişi. Obayla birlikte gelen varsayılan kanallarda boş.</summary>
        public int? CreatedById { get; set; }

        /// <summary>Gizli kanalı yalnızca eklenen kişiler, kanalı açan ve oba kurucusu görür.</summary>
        public bool IsPrivate { get; set; } = false;

        /// <summary>Tablo kanalının sütun başlıkları (diğer türlerde boş)</summary>
        public List<string> TableColumns { get; set; } = new();

        /// <summary>Görev panosunun sütunları, "anahtar:başlık" (boşsa Yapılacak / Yapılıyor / Bitti)</summary>
        public List<string> BoardColumns { get; set; } = new();
    }
}
