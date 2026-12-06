using System.Net.Mail;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Karalevha.API.Data;
using Karalevha.API.Models;
using Karalevha.API.Services;

namespace Karalevha.API.Controllers
{
    /// <summary>
    /// 3B Baskı İstasyonu. Üye STL parçalarını yükler, her birine malzeme, renk (stoktaki filamentlerden) ve
    /// doluluk seçer; fiyat sunucuda hesaplanıp sipariş anında sabitlenir:
    ///   parça fiyatı = hacim (cm³) × malzeme katsayısı (PLA 1, diğerleri 1,5 TL/cm³) × doluluk / 20
    /// Kargoda kargo ücreti eklenir. Ödeme alınmaz: atölye ekibi iletişime geçer ve siparişin durumunu
    /// ilerletir (Sipariş Alındı → Hazırlanıyor → Kargoya Verildi → Teslim Edildi, ya da İptal Edildi).
    /// Dosyalar wwwroot dışında durur; yalnızca sipariş sahibi ve yöneticiler indirir.
    /// </summary>
    [Route("api/baski")]
    [ApiController]
    public class PrintStationController(AppDbContext db, CurrentUser current, NotificationService notifications, IFileStore store,
        IConfiguration config) : ControllerBase
    {
        private const long MaxFileSize = 50_000_000; // 50 MB
        private const int MaxItems = 10;
        private static readonly Regex PhonePattern = new(@"^\+?[0-9 ()\-]{10,20}$");

        private decimal PlaPerCm3 => config.GetValue("Baski:PlaTlPerCm3", 1m);
        private decimal OtherPerCm3 => config.GetValue("Baski:OtherTlPerCm3", 1.5m);
        private decimal ShippingFee => config.GetValue("Market:ShippingFee", 200m);

        /// <summary>Eski istasyonun formülü: hacim × malzeme katsayısı × doluluk/20</summary>
        public static decimal PriceOf(double volumeCm3, string material, int infill, decimal plaPerCm3, decimal otherPerCm3) =>
            Math.Round((decimal)volumeCm3 * (material == "PLA" ? plaPerCm3 : otherPerCm3) * infill / 20m, 2);

        private static object ItemDto(PrintOrderItem i) => new
        {
            i.Id, i.FileName, i.FileSize, i.Material, i.FilamentId, i.ColorName, i.ColorHex, i.Infill,
            VolumeCm3 = Math.Round(i.VolumeCm3, 2), i.SizeX, i.SizeY, i.SizeZ, i.Price,
        };

        private static object Dto(PrintOrder o, string username) => new
        {
            o.Id, o.Name, o.Phone, o.Email, o.ContactPreference, o.Delivery, o.Address, o.Note,
            o.Subtotal, o.ShippingFee, o.Total, o.Status, StatusLabel = PrintStatus.Label(o.Status),
            o.CreatedAt, o.UpdatedAt, o.UserId, Username = username,
            Items = o.Items.OrderBy(i => i.Id).Select(ItemDto),
        };

        // GET: api/baski/tarife   — istemcideki anlık fiyat bu katsayılarla hesaplanır (kesin fiyatı sunucu yazar)
        [HttpGet("tarife")]
        public IActionResult Tariff() => Ok(new { plaPerCm3 = PlaPerCm3, otherPerCm3 = OtherPerCm3, shippingFee = ShippingFee, maxItems = MaxItems });

        // POST: api/baski/analiz   (multipart: file) — hacim ve ölçüler
        [HttpPost("analiz")]
        [Authorize]
        [EnableRateLimiting("PartUploadLimiter")]
        [RequestSizeLimit(MaxFileSize + 1_000_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxFileSize + 1_000_000)]
        public async Task<IActionResult> Analyze(IFormFile? file)
        {
            if (CheckFile(file) is { } error) return BadRequest(new { message = error });
            await using var stream = file!.OpenReadStream();
            var r = StlAnalyzer.Analyze(stream);
            return r == null ? BadRequest(new { message = "STL dosyası okunamadı." })
                : Ok(new { volumeCm3 = Math.Round(r.VolumeCm3, 2), r.SizeX, r.SizeY, r.SizeZ, r.Triangles });
        }

        private static string? CheckFile(IFormFile? file)
        {
            if (file == null || file.Length == 0) return "Dosya boş.";
            if (file.Length > MaxFileSize) return "Dosya en fazla 50 MB olabilir.";
            if (!Path.GetExtension(file.FileName).Equals(".stl", StringComparison.OrdinalIgnoreCase)) return "Yalnızca .stl dosyası yüklenebilir.";
            return null;
        }

        public class OrderForm
        {
            public List<IFormFile> Files { get; set; } = new();
            /// <summary>Her parça için filament (malzeme ve renk ondan gelir)</summary>
            public List<int> FilamentIds { get; set; } = new();
            public List<int> Infills { get; set; } = new();
            public string? Name { get; set; }
            public string? Phone { get; set; }
            public string? Email { get; set; }
            public string? Contact { get; set; }
            public string? Delivery { get; set; }
            public string? Address { get; set; }
            public string? Note { get; set; }
        }

        private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        // POST: api/baski/siparis   (multipart, parçalar sırayla: files[], filamentIds[], infills[];
        // ortak: name, phone, email, contact, delivery, address?, note?)
        [HttpPost("siparis")]
        [Authorize]
        [EnableRateLimiting("UploadLimiter")]
        [RequestSizeLimit(MaxItems * MaxFileSize + 1_000_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxItems * MaxFileSize + 1_000_000)]
        public async Task<IActionResult> CreateOrder([FromForm] OrderForm form)
        {
            var userId = CurrentUser.IdOf(User)!.Value;
            var count = form.Files.Count;
            if (count == 0) return BadRequest(new { message = "Sepet boş: en az bir parça yükle." });
            if (count > MaxItems) return BadRequest(new { message = $"Bir siparişte en fazla {MaxItems} parça olabilir." });
            if (form.FilamentIds.Count != count || form.Infills.Count != count) return BadRequest(new { message = "Parça bilgileri eksik." });

            var name = Clean(form.Name);
            var phone = Clean(form.Phone);
            var email = Clean(form.Email);
            var contact = Clean(form.Contact) ?? PrintContact.WhatsApp;
            var delivery = Clean(form.Delivery) ?? MarketDelivery.Pickup;
            var address = Clean(form.Address);
            var note = Clean(form.Note);
            if (name == null || name.Length is < 2 or > 100) return BadRequest(new { message = "Adını soyadını yaz (2-100 karakter)." });
            if (phone == null || !PhonePattern.IsMatch(phone)) return BadRequest(new { message = "Geçerli bir telefon numarası yaz." });
            if (email == null || email.Length > 254 || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email)
                return BadRequest(new { message = "Geçerli bir e-posta adresi yaz." });
            if (!PrintContact.All.Contains(contact)) return BadRequest(new { message = "Geçersiz iletişim tercihi." });
            if (!MarketDelivery.All.Contains(delivery)) return BadRequest(new { message = "Teslimat elden ya da kargo olmalı." });
            if (delivery == MarketDelivery.Cargo && (address == null || address.Length < 10)) return BadRequest(new { message = "Kargo için açık adresini yaz." });
            if (address?.Length > 500) return BadRequest(new { message = "Adres en fazla 500 karakter olabilir." });
            if (note?.Length > 1000) return BadRequest(new { message = "Not en fazla 1000 karakter olabilir." });

            var filamentIds = form.FilamentIds.Distinct().ToList();
            var filaments = await db.Filaments.AsNoTracking().Where(f => filamentIds.Contains(f.Id)).ToDictionaryAsync(f => f.Id);

            // Önce her şey doğrulanır, sonra dosyalar depoya konur
            var lines = new List<(IFormFile File, Filament Filament, int Infill, StlAnalyzer.Result Shape)>();
            for (var i = 0; i < count; i++)
            {
                var file = form.Files[i];
                string label = $"{i + 1}. parça ({Path.GetFileName(file.FileName)})";
                if (CheckFile(file) is { } fileError) return BadRequest(new { message = $"{label}: {fileError}" });
                if (!filaments.TryGetValue(form.FilamentIds[i], out var filament)) return BadRequest(new { message = $"{label}: renk seç." });
                if (!filament.InStock) return BadRequest(new { message = $"{label}: {filament.Material} {filament.ColorName} stokta yok." });
                var infill = form.Infills[i];
                if (infill is < 10 or > 100) return BadRequest(new { message = $"{label}: doluluk %10-100 olmalı." });
                StlAnalyzer.Result? shape;
                await using (var s = file.OpenReadStream()) shape = StlAnalyzer.Analyze(s);
                if (shape == null || shape.VolumeCm3 <= 0) return BadRequest(new { message = $"{label}: STL dosyası okunamadı." });
                lines.Add((file, filament, infill, shape));
            }

            var order = new PrintOrder
            {
                UserId = userId,
                Name = name,
                Phone = phone,
                Email = email,
                ContactPreference = contact,
                Delivery = delivery,
                // Elden teslimde adres saklanmaz (gereksiz kişisel veri tutulmasın)
                Address = delivery == MarketDelivery.Cargo ? address : null,
                Note = note,
                ShippingFee = delivery == MarketDelivery.Cargo ? ShippingFee : 0,
            };
            var saved = new List<string>();
            try
            {
                foreach (var (file, filament, infill, shape) in lines)
                {
                    var stored = FileKeys.NewName(".stl");
                    await using (var s = file.OpenReadStream())
                        await store.SaveAsync($"market/{stored}", s, "application/octet-stream", HttpContext.RequestAborted);
                    saved.Add(stored);
                    var originalName = Path.GetFileName(file.FileName);
                    order.Items.Add(new PrintOrderItem
                    {
                        FileName = originalName.Length > 255 ? originalName[^255..] : originalName,
                        StoredName = stored,
                        FileSize = file.Length,
                        Material = filament.Material,
                        FilamentId = filament.Id,
                        ColorName = filament.ColorName,
                        ColorHex = filament.ColorHex,
                        Infill = infill,
                        VolumeCm3 = shape.VolumeCm3,
                        SizeX = Math.Round(shape.SizeX, 1),
                        SizeY = Math.Round(shape.SizeY, 1),
                        SizeZ = Math.Round(shape.SizeZ, 1),
                        Price = PriceOf(shape.VolumeCm3, filament.Material, infill, PlaPerCm3, OtherPerCm3),
                    });
                }
                order.Subtotal = order.Items.Sum(i => i.Price);
                order.Total = order.Subtotal + order.ShippingFee;
                db.PrintOrders.Add(order);

                // Yöneticilere haber ver — siparişle aynı SaveChanges içinde
                var me = CurrentUser.NameOf(User);
                var staff = await db.Users.Where(u => u.Role == Roles.Admin || u.Role == Roles.Owner).Select(u => u.Id).ToListAsync();
                foreach (var id in staff)
                    notifications.Add(id, userId, $"{me} {count} parçalık bir 3B baskı siparişi verdi.", "/market?sekme=yonetim");
                await db.SaveChangesAsync();
            }
            catch
            {
                foreach (var s in saved) await store.DeleteAsync($"market/{s}");
                throw;
            }
            return Ok(Dto(order, CurrentUser.NameOf(User)));
        }

        // GET: api/baski/siparislerim
        [HttpGet("siparislerim")]
        [Authorize]
        public async Task<IActionResult> MyOrders()
        {
            var me = CurrentUser.IdOf(User);
            var list = await db.PrintOrders.AsNoTracking().Include(o => o.Items)
                .Where(o => o.UserId == me).OrderByDescending(o => o.CreatedAt).Take(100).ToListAsync();
            var name = CurrentUser.NameOf(User);
            return Ok(list.Select(o => Dto(o, name)));
        }

        // GET: api/baski/siparisler   (yöneticiler) — açık siparişler önce, sonra arşiv
        [HttpGet("siparisler")]
        [Authorize]
        public async Task<IActionResult> AllOrders()
        {
            if (!current.IsAdmin(User)) return StatusCode(403, new { message = "Üretim kuyruğunu yalnızca kulüp yöneticileri görür." });
            var list = await db.PrintOrders.AsNoTracking().Include(o => o.Items)
                .OrderBy(o => o.Status == PrintStatus.Delivered || o.Status == PrintStatus.Cancelled)
                .ThenByDescending(o => o.CreatedAt)
                .Take(300)
                .Select(o => new { Order = o, Username = o.User!.Username })
                .ToListAsync();
            return Ok(list.Select(x => Dto(x.Order, x.Username)));
        }

        public class StatusDto
        {
            public string Status { get; set; } = string.Empty;
        }

        // PUT: api/baski/siparis/{id}/durum   (yöneticiler)
        [HttpPut("siparis/{id:int}/durum")]
        [Authorize]
        public async Task<IActionResult> SetStatus(int id, StatusDto dto)
        {
            if (!current.IsAdmin(User)) return StatusCode(403, new { message = "Sipariş durumunu yalnızca kulüp yöneticileri değiştirir." });
            if (!PrintStatus.All.Contains(dto.Status)) return BadRequest(new { message = "Geçersiz durum." });
            var order = await db.PrintOrders.Include(o => o.Items).Include(o => o.User).FirstOrDefaultAsync(o => o.Id == id);
            if (order == null) return NotFound(new { message = "Sipariş bulunamadı." });
            if (order.Status != dto.Status)
            {
                order.Status = dto.Status;
                order.UpdatedAt = DateTime.UtcNow;
                notifications.Add(order.UserId, CurrentUser.IdOf(User),
                    $"3B baskı siparişin #{order.Id}: {PrintStatus.Label(order.Status)}.", "/market?sekme=siparislerim");
                await db.SaveChangesAsync();
            }
            return Ok(Dto(order, order.User?.Username ?? ""));
        }

        // POST: api/baski/siparis/{id}/iptal   — sahibi, sipariş daha hazırlanmaya başlamadıysa
        [HttpPost("siparis/{id:int}/iptal")]
        [Authorize]
        public async Task<IActionResult> Cancel(int id)
        {
            var order = await db.PrintOrders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == id);
            if (order == null || order.UserId != CurrentUser.IdOf(User)) return NotFound(new { message = "Sipariş bulunamadı." });
            if (order.Status != PrintStatus.Received) return BadRequest(new { message = "Hazırlanmaya başlanan sipariş iptal edilemez; atölye ekibine yaz." });
            order.Status = PrintStatus.Cancelled;
            order.UpdatedAt = DateTime.UtcNow;
            var staff = await db.Users.Where(u => u.Role == Roles.Admin || u.Role == Roles.Owner).Select(u => u.Id).ToListAsync();
            foreach (var uid in staff)
                notifications.Add(uid, order.UserId, $"{CurrentUser.NameOf(User)} 3B baskı siparişini (#{order.Id}) iptal etti.", "/market?sekme=yonetim");
            await db.SaveChangesAsync();
            return Ok(Dto(order, CurrentUser.NameOf(User)));
        }

        // GET: api/baski/parca/{itemId}/dosya   (sipariş sahibi ya da yönetici)
        [HttpGet("parca/{itemId:int}/dosya")]
        [Authorize]
        public async Task<IActionResult> Download(int itemId)
        {
            var item = await db.PrintOrderItems.AsNoTracking().Include(i => i.Order).FirstOrDefaultAsync(i => i.Id == itemId);
            if (item?.Order == null) return NotFound(new { message = "Parça bulunamadı." });
            if (!current.CanManage(User, item.Order.UserId)) return StatusCode(403, new { message = "Bu dosyayı göremezsin." });
            var key = $"market/{Path.GetFileName(item.StoredName)}";
            var stored = FileKeys.IsValid(key) ? await store.OpenAsync(key, HttpContext.RequestAborted) : null;
            if (stored == null) return NotFound(new { message = "Dosya bulunamadı." });
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(stored.Content, "application/octet-stream", item.FileName, enableRangeProcessing: stored.Content.CanSeek);
        }
    }
}
