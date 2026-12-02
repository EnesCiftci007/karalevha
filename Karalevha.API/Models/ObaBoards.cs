using System.ComponentModel.DataAnnotations;

namespace Karalevha.API.Models
{
    /// <summary>
    /// Oba kanal türleri. Sohbet kanalı mesajlaşır; diğerleri kanalın içinde farklı bir çalışma alanıdır:
    /// duyuru (yalnızca yöneticiler yazar, sabitlenebilir), görev panosu (kartlar sütunlar arasında taşınır),
    /// tablo (ör. malzeme listesi; sütunları kanalı yöneten belirler).
    /// </summary>
    public static class ObaChannelTypes
    {
        public const string Text = "text";
        public const string Announcement = "duyuru";
        public const string Board = "pano";
        public const string Table = "tablo";

        public static readonly string[] All = { Text, Announcement, Board, Table };

        /// <summary>Görev panosunun sütunları (sırasıyla)</summary>
        public static readonly string[] BoardColumns = { "yapilacak", "yapiliyor", "bitti" };

        /// <summary>Yeni tablo kanalının ilk sütunları (malzeme listesi)</summary>
        public static readonly string[] DefaultTableColumns = { "Parça", "Adet", "Tedarikçi", "Fiyat", "Not" };
    }

    public class ObaAnnouncement
    {
        public int Id { get; set; }

        public int ChannelId { get; set; }
        public ObaChannel? Channel { get; set; }

        public int UserId { get; set; }
        public User? User { get; set; }

        [Required, MaxLength(150)]
        public string Title { get; set; } = string.Empty;

        [Required, MaxLength(5000)]
        public string Content { get; set; } = string.Empty;

        public bool IsPinned { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }
    }

    public class ObaBoardCard
    {
        public int Id { get; set; }

        public int ChannelId { get; set; }
        public ObaChannel? Channel { get; set; }

        /// <summary>ObaChannelTypes.BoardColumns'dan biri</summary>
        [Required, MaxLength(20)]
        public string Column { get; set; } = "yapilacak";

        [Required, MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        [MaxLength(2000)]
        public string? Description { get; set; }

        [MaxLength(30)]
        public string? Tag { get; set; }

        /// <summary>Kartın sorumlusu (obanın içinden biri)</summary>
        public int? AssigneeId { get; set; }
        public User? Assignee { get; set; }

        /// <summary>Sütun içindeki sıra (küçük olan üstte)</summary>
        public double Position { get; set; }

        public int? CreatedById { get; set; }
        public User? CreatedBy { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }

    public class ObaTableRow
    {
        public int Id { get; set; }

        public int ChannelId { get; set; }
        public ObaChannel? Channel { get; set; }

        /// <summary>Hücreler, kanalın sütun sırasıyla</summary>
        public List<string> Cells { get; set; } = new();

        public double Position { get; set; }

        public int? UpdatedById { get; set; }
        public User? UpdatedBy { get; set; }

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
