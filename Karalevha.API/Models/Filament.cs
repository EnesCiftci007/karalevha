using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Karalevha.API.Models
{
    /// <summary>Atölyedeki filament: 3B baskı siparişinde renk seçimi ve tahmini fiyat için. Yöneticiler düzenler.</summary>
    public class Filament
    {
        public int Id { get; set; }

        /// <summary>MarketCatalog'daki 3B baskı malzemelerinden biri (PLA, PETG, ABS, TPU (esnek))</summary>
        [Required, MaxLength(30)]
        public string Material { get; set; } = string.Empty;

        [Required, MaxLength(40)]
        public string ColorName { get; set; } = string.Empty;

        /// <summary>#rrggbb</summary>
        [Required, MaxLength(7)]
        public string ColorHex { get; set; } = "#ffffff";

        /// <summary>Yoğunluk (g/cm³), ör. PLA 1,24</summary>
        [Column(TypeName = "numeric(4,2)")]
        public decimal Density { get; set; }

        /// <summary>Gram başına fiyat (TL)</summary>
        [Column(TypeName = "numeric(8,2)")]
        public decimal PricePerGram { get; set; }

        /// <summary>Stokta mı (yoksa siparişte seçilemez)</summary>
        public bool InStock { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public static class FilamentDefaults
    {
        /// <summary>Malzemenin tipik yoğunluğu (g/cm³); yeni filamentte boş bırakılırsa</summary>
        public static decimal DensityOf(string material) => material switch
        {
            "PLA" => 1.24m,
            "PETG" => 1.27m,
            "ABS" => 1.04m,
            "TPU (esnek)" => 1.21m,
            _ => 1.20m,
        };
    }
}
