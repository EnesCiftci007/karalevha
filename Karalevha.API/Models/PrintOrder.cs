using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Karalevha.API.Models
{
    /// <summary>
    /// 3B Baskı İstasyonu siparişi: bir ya da birkaç STL parçası, iletişim ve teslimat bilgisi. Fiyat sipariş
    /// anında sunucuda hesaplanır ve sabitlenir. Ödeme alınmaz; atölye ekibi iletişime geçer, durumu ilerletir.
    /// </summary>
    public class PrintOrder
    {
        public int Id { get; set; }

        public int UserId { get; set; }
        [ForeignKey("UserId")]
        public User? User { get; set; }

        [Required, MaxLength(100)]
        public string Name { get; set; } = string.Empty;

        [Required, MaxLength(20)]
        public string Phone { get; set; } = string.Empty;

        [Required, MaxLength(254)]
        public string Email { get; set; } = string.Empty;

        /// <summary>whatsapp, sms, eposta (PrintContact)</summary>
        [Required, MaxLength(20)]
        public string ContactPreference { get; set; } = PrintContact.WhatsApp;

        /// <summary>elden ya da kargo (MarketDelivery)</summary>
        [Required, MaxLength(10)]
        public string Delivery { get; set; } = MarketDelivery.Pickup;

        /// <summary>Yalnızca kargoda</summary>
        [MaxLength(500)]
        public string? Address { get; set; }

        [MaxLength(1000)]
        public string? Note { get; set; }

        [Column(TypeName = "numeric(10,2)")]
        public decimal Subtotal { get; set; }

        [Column(TypeName = "numeric(10,2)")]
        public decimal ShippingFee { get; set; }

        [Column(TypeName = "numeric(10,2)")]
        public decimal Total { get; set; }

        /// <summary>PrintStatus</summary>
        [Required, MaxLength(20)]
        public string Status { get; set; } = PrintStatus.Received;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }

        public List<PrintOrderItem> Items { get; set; } = new();
    }

    /// <summary>Siparişteki bir parça: dosya, malzeme, renk, doluluk ve o anki fiyatı</summary>
    public class PrintOrderItem
    {
        public int Id { get; set; }

        public int OrderId { get; set; }
        [ForeignKey("OrderId")]
        public PrintOrder? Order { get; set; }

        [Required, MaxLength(255)]
        public string FileName { get; set; } = string.Empty;

        /// <summary>market/ altındaki GUID adı (wwwroot dışında; yalnızca sahibi ve yöneticiler indirir)</summary>
        [Required, MaxLength(100)]
        public string StoredName { get; set; } = string.Empty;

        public long FileSize { get; set; }

        [Required, MaxLength(30)]
        public string Material { get; set; } = string.Empty;

        /// <summary>Seçilen filament; sonradan silinirse renk adı ve kodu kalır</summary>
        public int? FilamentId { get; set; }
        [ForeignKey("FilamentId")]
        public Filament? Filament { get; set; }

        [Required, MaxLength(40)]
        public string ColorName { get; set; } = string.Empty;

        [Required, MaxLength(7)]
        public string ColorHex { get; set; } = "#ffffff";

        /// <summary>Doluluk yüzdesi (10-100)</summary>
        public int Infill { get; set; }

        public double VolumeCm3 { get; set; }

        /// <summary>Dış ölçüler (mm)</summary>
        public double SizeX { get; set; }
        public double SizeY { get; set; }
        public double SizeZ { get; set; }

        [Column(TypeName = "numeric(10,2)")]
        public decimal Price { get; set; }
    }

    public static class PrintStatus
    {
        public const string Received = "alindi";
        public const string Preparing = "hazirlaniyor";
        public const string Shipped = "kargoda";
        public const string Delivered = "teslim";
        public const string Cancelled = "iptal";

        public static readonly string[] All = { Received, Preparing, Shipped, Delivered, Cancelled };

        public static bool IsClosed(string status) => status is Delivered or Cancelled;

        public static string Label(string status) => status switch
        {
            Received => "Sipariş Alındı",
            Preparing => "Hazırlanıyor",
            Shipped => "Kargoya Verildi",
            Delivered => "Teslim Edildi",
            Cancelled => "İptal Edildi",
            _ => status,
        };
    }

    public static class PrintContact
    {
        public const string WhatsApp = "whatsapp";
        public const string Sms = "sms";
        public const string Email = "eposta";

        public static readonly string[] All = { WhatsApp, Sms, Email };
    }
}
