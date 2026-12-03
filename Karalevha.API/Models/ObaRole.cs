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

    /// <summary>
    /// Kanalda bir rolün izni: "goster" (gizli kanalı da görür ve yazar), "salt-okunur" (okur, yazamaz),
    /// "gizle" (kanalı görmez). Kişinin rollerinden biri "goster" diyorsa o kazanır. Kurucu ve kanalı açan etkilenmez.
    /// </summary>
    public class ObaChannelRoleRule
    {
        public const string Show = "goster";
        public const string ReadOnly = "salt-okunur";
        public const string Hide = "gizle";
        public static readonly string[] Modes = { Show, ReadOnly, Hide };

        public int Id { get; set; }
        public int ChannelId { get; set; }
        public ObaChannel? Channel { get; set; }
        public int RoleId { get; set; }
        public ObaRole? Role { get; set; }

        [Required, MaxLength(12)]
        public string Mode { get; set; } = Show;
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
