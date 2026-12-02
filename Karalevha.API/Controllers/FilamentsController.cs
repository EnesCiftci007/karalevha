using System.Text.RegularExpressions;
using Karalevha.API.Data;
using Karalevha.API.Models;
using Karalevha.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Karalevha.API.Controllers
{
    /// <summary>
    /// Atölyenin filament stoğu. Herkes stoktakileri görür (3B baskı siparişinde renk seçimi); eklemek,
    /// düzenlemek ve silmek kulüp yöneticilerinin işi.
    /// </summary>
    [Route("api/filamentler")]
    [ApiController]
    public class FilamentsController(AppDbContext db, CurrentUser current) : ControllerBase
    {
        private static readonly Regex Hex = new("^#[0-9a-fA-F]{6}$", RegexOptions.Compiled);
        private static readonly string[] Materials = MarketCatalog.Find("baski")!.Materials;

        public static object ToDto(Filament f) => new { f.Id, f.Material, f.ColorName, f.ColorHex, f.Density, f.PricePerGram, f.InStock };

        // GET: api/filamentler   (yöneticiler ?hepsi=true ile stokta olmayanları da görür)
        [HttpGet]
        public async Task<IActionResult> List([FromQuery] bool hepsi = false)
        {
            var all = hepsi && current.IsAdmin(User);
            var list = await db.Filaments.AsNoTracking().Where(f => all || f.InStock)
                .OrderBy(f => f.Material).ThenBy(f => f.ColorName).ToListAsync();
            return Ok(list.Select(ToDto));
        }

        public class FilamentDto
        {
            public string Material { get; set; } = string.Empty;
            public string ColorName { get; set; } = string.Empty;
            public string ColorHex { get; set; } = "#ffffff";
            public decimal? Density { get; set; }
            public decimal PricePerGram { get; set; }
            public bool InStock { get; set; } = true;
        }

        private string? Validate(FilamentDto dto)
        {
            if (!Materials.Contains(dto.Material)) return "Malzeme 3B baskı malzemelerinden biri olmalı: " + string.Join(", ", Materials) + ".";
            var name = dto.ColorName?.Trim() ?? "";
            if (name.Length is 0 or > 40) return "Renk adı 1-40 karakter olmalı.";
            if (!Hex.IsMatch(dto.ColorHex ?? "")) return "Renk kodu #rrggbb biçiminde olmalı.";
            if (dto.Density is { } d && (d < 0.5m || d > 3m)) return "Yoğunluk 0,5 ile 3 g/cm³ arasında olmalı.";
            if (dto.PricePerGram < 0 || dto.PricePerGram > 100) return "Gram fiyatı 0 ile 100 TL arasında olmalı.";
            return null;
        }

        private void Apply(Filament f, FilamentDto dto)
        {
            f.Material = dto.Material;
            f.ColorName = dto.ColorName.Trim();
            f.ColorHex = dto.ColorHex.ToLowerInvariant();
            f.Density = dto.Density ?? FilamentDefaults.DensityOf(dto.Material);
            f.PricePerGram = dto.PricePerGram;
            f.InStock = dto.InStock;
        }

        [HttpPost]
        [Authorize]
        public async Task<IActionResult> Create(FilamentDto dto)
        {
            if (!current.IsAdmin(User)) return StatusCode(403, new { message = "Filament stoğunu yalnızca kulüp yöneticileri düzenler." });
            if (Validate(dto) is { } error) return BadRequest(new { message = error });
            var f = new Filament();
            Apply(f, dto);
            db.Filaments.Add(f);
            await db.SaveChangesAsync();
            return Ok(ToDto(f));
        }

        [HttpPut("{id:int}")]
        [Authorize]
        public async Task<IActionResult> Update(int id, FilamentDto dto)
        {
            if (!current.IsAdmin(User)) return StatusCode(403, new { message = "Filament stoğunu yalnızca kulüp yöneticileri düzenler." });
            var f = await db.Filaments.FindAsync(id);
            if (f == null) return NotFound(new { message = "Filament bulunamadı." });
            if (Validate(dto) is { } error) return BadRequest(new { message = error });
            Apply(f, dto);
            await db.SaveChangesAsync();
            return Ok(ToDto(f));
        }

        // Silinen filamentle verilmiş siparişler kalır; filament bilgisi siparişte yazılı durur
        [HttpDelete("{id:int}")]
        [Authorize]
        public async Task<IActionResult> Delete(int id)
        {
            if (!current.IsAdmin(User)) return StatusCode(403, new { message = "Filament stoğunu yalnızca kulüp yöneticileri düzenler." });
            var deleted = await db.Filaments.Where(f => f.Id == id).ExecuteDeleteAsync();
            return deleted == 0 ? NotFound(new { message = "Filament bulunamadı." }) : Ok(new { success = true });
        }
    }
}
