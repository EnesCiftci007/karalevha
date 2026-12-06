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
        /// <summary>Etkinlik takvimi: yazabilenler etkinlik açar, herkes katılır</summary>
        public const string Event = "etkinlik";
        /// <summary>Atölye odası: kanalı yönetenler ekipman ekler, yazabilenler rezervasyon yapar</summary>
        public const string Workshop = "atolye";

        public static readonly string[] All = { Text, Announcement, Board, Table, Event, Workshop };

        /// <summary>Görev panosunun varsayılan sütunları (anahtar, başlık); kanal kendi sütunlarını belirlemediyse</summary>
        public static readonly (string Key, string Title)[] DefaultBoardColumns =
            { ("yapilacak", "Yapılacak"), ("yapiliyor", "Yapılıyor"), ("bitti", "Bitti") };

        /// <summary>Kanalın pano sütunları: ObaChannel.BoardColumns "anahtar:başlık" biçiminde; boşsa varsayılanlar</summary>
        public static List<(string Key, string Title)> BoardColumnsOf(ObaChannel channel) =>
            channel.BoardColumns.Count == 0
                ? DefaultBoardColumns.ToList()
                : channel.BoardColumns.Select(c => c.Split(':', 2)).Select(p => (p[0], p.Length > 1 ? p[1] : p[0])).ToList();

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

        /// <summary>Kanalın pano sütunlarından birinin anahtarı (ObaChannelTypes.BoardColumnsOf)</summary>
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
