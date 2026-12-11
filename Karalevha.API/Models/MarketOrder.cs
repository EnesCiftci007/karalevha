using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Karalevha.API.Models
{
    /// <summary>
    /// Atölye siparişi: kulübün atölyesinden üretim talebi (şimdilik yalnızca 3B baskı).
    /// Demo: ödeme alınmaz; fiyatı ve durumu kulüp yöneticileri girer.
    /// </summary>
    public class MarketOrder
    {
        [Key]
        public int Id { get; set; }

        public int UserId { get; set; }
        [ForeignKey("UserId")]
        public User? User { get; set; }

        /// <summary>MarketCatalog'daki hizmet kimliği ("baski"; eski siparişlerde "cnc", "lazer", "pcb" de olabilir)</summary>
        [Required]
        [MaxLength(20)]
        public string Service { get; set; } = string.Empty;

        [Required]
        [MaxLength(60)]
        public string Material { get; set; } = string.Empty;

        public int Quantity { get; set; } = 1;

        /// <summary>İsteğe bağlı ölçü bilgisi (ör. "120 x 80 x 3 mm")</summary>
        [MaxLength(100)]
        public string? Dimensions { get; set; }

        [MaxLength(1000)]
        public string? Note { get; set; }

        /// <summary>Tasarım dosyasının özgün adı ve wwwroot dışındaki saklama adı</summary>
        [Required]
        [MaxLength(255)]
        public string FileName { get; set; } = string.Empty;
        [Required]
        [MaxLength(100)]
        public string StoredName { get; set; } = string.Empty;
        public long FileSize { get; set; }

        /// <summary>Sipariş bir projenin modelinden ya da dosyasından verildiyse o proje (silinirse boşalır)</summary>
        public int? ProjectId { get; set; }
        [ForeignKey("ProjectId")]
        public Project? Project { get; set; }

        /// <summary>Kaynağın o anki adı, ör. "Robot kol · govde.step"; proje silinse de sipariş geçmişinde kalır</summary>
        [MaxLength(300)]
        public string? SourceLabel { get; set; }

        /// <summary>alindi → fiyatlandi → onaylandi → uretimde → hazir → teslim; ya da iptal</summary>
        [Required]
        [MaxLength(20)]
        public string Status { get; set; } = MarketStatus.Received;

        /// <summary>Yöneticinin verdiği fiyat (TL). Demo: bilgi amaçlı, ödeme alınmaz.</summary>
        [Column(TypeName = "numeric(10,2)")]
        public decimal? Price { get; set; }

        /// <summary>Yöneticinin sipariş sahibine notu (ör. teslim zamanı, malzeme önerisi)</summary>
        [MaxLength(1000)]
        public string? StaffNote { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }

    public static class MarketStatus
    {
        public const string Received = "alindi";
        public const string Quoted = "fiyatlandi";
        public const string Approved = "onaylandi";
        public const string InProduction = "uretimde";
        public const string Ready = "hazir";
        public const string Delivered = "teslim";
        public const string Cancelled = "iptal";

        public static readonly string[] All = { Received, Quoted, Approved, InProduction, Ready, Delivered, Cancelled };

        public static string Label(string status) => status switch
        {
            Received => "alındı",
            Quoted => "fiyat verildi",
            Approved => "onaylandı",
            InProduction => "üretimde",
            Ready => "teslime hazır",
            Delivered => "teslim edildi",
            Cancelled => "iptal edildi",
            _ => status,
        };
    }

    /// <summary>
    /// Atölyenin sipariş aldığı hizmetler. Kulüp şimdilik yalnızca 3B baskı alıyor; CNC, lazer ve PCB
    /// siparişleri kapandı ama eski siparişler adlarıyla görünmeye devam eder.
    /// </summary>
    public static class MarketCatalog
    {
        public record ServiceDef(string Id, string Name, string Description, string[] Materials, string[] Extensions, string Hint);

        public static readonly ServiceDef[] Services =
        {
            new("baski", "3B baskı",
                "FDM yazıcılarla prototip ve son kullanım parçası.",
                new[] { "PLA", "PETG", "ABS", "TPU (esnek)" },
                new[] { ".stl", ".3mf", ".obj", ".step", ".stp", ".zip" },
                "Doluluk ve renk tercihini nota yaz."),
        };

        /// <summary>Artık sipariş alınmayan hizmetler: yalnızca eski siparişlerin adı için</summary>
        private static readonly Dictionary<string, string> RetiredNames = new()
        {
            ["cnc"] = "CNC freze",
            ["lazer"] = "Lazer kesim ve kazıma",
            ["pcb"] = "Devre kartı (PCB)",
        };

        public static string NameOf(string id) => Find(id)?.Name ?? RetiredNames.GetValueOrDefault(id, id);
        public static ServiceDef? Find(string id) => Services.FirstOrDefault(s => s.Id == id);
    }
}
