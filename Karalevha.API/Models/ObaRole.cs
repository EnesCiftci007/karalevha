using System.ComponentModel.DataAnnotations;

namespace Karalevha.API.Models
{
    /// <summary>
    /// Obanın renkli rolü (ör. "Baş mühendis", "Maker"). Kurucu oluşturur ve üyelere verir. Rol adı ve rengi
    /// sohbette kişinin yanında görünür; iki yetki verilebilir.
    /// </summary>
    public class ObaRole
    {
        public int Id { get; set; }

        public int ObaId { get; set; }
        public Oba? Oba { get; set; }

        [Required, MaxLength(30)]
        public string Name { get; set; } = string.Empty;

        /// <summary>#rrggbb</summary>
        [Required, MaxLength(7)]
        public string Color { get; set; } = "#94a3b8";

        /// <summary>Büyük olan üstte: kişinin birden fazla rolü varsa en üstteki gösterilir</summary>
        public int Position { get; set; }

        /// <summary>Her kanalı düzenler/siler, duyuru yazar, tablo sütunlarını belirler</summary>
        public bool ManageChannels { get; set; }

        /// <summary>Başkalarının mesajlarını siler</summary>
        public bool ManageMessages { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class ObaMemberRole
    {
        public int Id { get; set; }
        public int ObaId { get; set; }
        public int UserId { get; set; }
        public User? User { get; set; }
        public int RoleId { get; set; }
        public ObaRole? Role { get; set; }
    }
}
