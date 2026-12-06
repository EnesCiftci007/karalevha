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
    /// Market: kulüp atölyesinden üretim siparişi (CNC, lazer, 3B baskı, PCB).
    /// Demo: ödeme yok. Kişi dosyasını gönderir; yöneticiler fiyat verir ve durumu ilerletir.
    /// Tasarım dosyaları wwwroot dışında durur, yalnızca sahibi ve yöneticiler indirir.
    /// </summary>
    [Route("api/market")]
    [ApiController]
    public class MarketController : ControllerBase
    {
        private const long MaxFileSize = 50_000_000; // 50 MB

        private readonly AppDbContext _context;
        private readonly CurrentUser _current;
        private readonly NotificationService _notifications;
        private readonly IFileStore _store;

        public MarketController(AppDbContext context, CurrentUser current, NotificationService notifications, IFileStore store)
        {
            _context = context;
            _current = current;
            _notifications = notifications;
            _store = store;
        }

        private static object Dto(MarketOrder o, string username) => new
        {
            o.Id,
            o.Service,
            ServiceName = MarketCatalog.Find(o.Service)?.Name ?? o.Service,
            o.Material,
            o.Quantity,
            o.Dimensions,
            o.Note,
            o.FileName,
            o.FileSize,
            o.ProjectId,
            o.SourceLabel,
            o.Status,
            StatusLabel = MarketStatus.Label(o.Status),
            o.Price,
            o.StaffNote,
            o.FilamentId,
            o.FilamentLabel,
            o.Infill,
            o.VolumeCm3,
            o.EstimatedGrams,
            o.EstimatedPrice,
            o.Delivery,
            o.Phone,
            o.Address,
            o.ContactPreference,
            o.CartId,
            o.ShippingFee,
            o.CreatedAt,
            o.UpdatedAt,
            o.UserId,
            Username = username,
        };

        /// <summary>Projedeki bir model ya da dosya: siparişe yeniden yüklemeden eklenir</summary>
        private sealed record OrderSource(string Key, string FileName, int ProjectId, string ProjectTitle, string Url);

        private async Task<OrderSource?> ResolveSource(string? type, int? id)
        {
            if (id == null) return null;
            if (type == "model")
            {
                var m = await _context.PrintModels.AsNoTracking().Where(x => x.Id == id && x.ProjectId != null)
                    .Select(x => new { x.FilePath, x.FileName, x.Title, ProjectId = x.ProjectId!.Value, ProjectTitle = x.Project!.Title })
                    .FirstOrDefaultAsync();
                // Modelin diskteki adı GUID; siparişte modelin adı ve uzantısı görünsün
                return m == null || FileKeys.FromPublicPath(m.FilePath) is not { } key ? null
                    : new OrderSource(key, $"{m.Title}{Path.GetExtension(m.FileName).ToLowerInvariant()}", m.ProjectId, m.ProjectTitle, m.FilePath);
            }
            if (type == "dosya")
            {
                var f = await _context.ProjectFiles.AsNoTracking().Where(x => x.Id == id)
                    .Select(x => new { x.FilePath, x.FileName, x.ProjectId, ProjectTitle = x.Project!.Title })
                    .FirstOrDefaultAsync();
                return f == null || FileKeys.FromPublicPath(f.FilePath) is not { } key ? null
                    : new OrderSource(key, f.FileName, f.ProjectId, f.ProjectTitle, f.FilePath);
            }
            return null;
        }

        private static string[] ServicesFor(string fileName)
        {
            var ext = Path.GetExtension(fileName).ToLowerInvariant();
            return MarketCatalog.Services.Where(s => s.Extensions.Contains(ext)).Select(s => s.Id).ToArray();
        }

        // GET: api/market/kaynak?tur=model|dosya&id=5   — "Ürettir" bağlantısının ön bilgisi
        [HttpGet("kaynak")]
        public async Task<IActionResult> GetSource([FromQuery] string? tur, [FromQuery] int? id)
        {
            var source = await ResolveSource(tur, id);
            if (source == null) return NotFound(new { message = "Projedeki dosya bulunamadı." });
            // Url: projedeki herkese açık dosya; 3B Baskı İstasyonu onu indirip sepete koyar
            return Ok(new { source.FileName, source.ProjectId, source.ProjectTitle, Services = ServicesFor(source.FileName), FileUrl = source.Url });
        }

        public sealed record Estimate(double VolumeCm3, double SizeX, double SizeY, double SizeZ, int Triangles,
            double? Grams, decimal? Price);

        /// <summary>STL'den hacim ve ölçü; filament ve doluluk verildiyse tahmini gram ve fiyat (adetle)</summary>
        private static Estimate? EstimateFrom(Stream stl, Filament? filament, int infill, int quantity)
        {
            var r = StlAnalyzer.Analyze(stl);
            if (r == null) return null;
            double? grams = filament == null ? null : StlAnalyzer.EstimateGrams(r.VolumeCm3, (double)filament.Density, infill);
            decimal? price = grams == null ? null : Math.Round((decimal)grams.Value * filament!.PricePerGram * quantity, 2);
            return new Estimate(r.VolumeCm3, r.SizeX, r.SizeY, r.SizeZ, r.Triangles, grams, price);
        }

        // POST: api/market/stl-analiz   (multipart: file, filamentId?, infill?, quantity?)
        // Sipariş vermeden önce: modelin hacmi, ölçüleri ve tahmini fiyatı
        [HttpPost("stl-analiz")]
        [Authorize]
        [EnableRateLimiting("PartUploadLimiter")]
        [RequestSizeLimit(MaxFileSize + 1_000_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxFileSize + 1_000_000)]
        public async Task<IActionResult> AnalyzeStl(IFormFile? file, [FromForm] int? filamentId, [FromForm] int infill = 20, [FromForm] int quantity = 1)
        {
            if (file == null || file.Length == 0 || file.Length > MaxFileSize) return BadRequest(new { message = "STL dosyası boş olamaz ve en fazla 50 MB olabilir." });
            if (!Path.GetExtension(file.FileName).Equals(".stl", StringComparison.OrdinalIgnoreCase)) return BadRequest(new { message = "Yalnızca STL dosyası ölçülebilir." });
            if (infill is < 0 or > 100 || quantity is < 1 or > 100) return BadRequest(new { message = "Doluluk %0-100, adet 1-100 olmalı." });
            var filament = filamentId == null ? null : await _context.Filaments.AsNoTracking().FirstOrDefaultAsync(f => f.Id == filamentId);
            await using var stream = file.OpenReadStream();
            var estimate = EstimateFrom(stream, filament, infill, quantity);
            return estimate == null ? BadRequest(new { message = "STL dosyası okunamadı." }) : Ok(estimate);
        }

        // GET: api/market/hizmetler
        [HttpGet("hizmetler")]
        public IActionResult GetServices() =>
            Ok(MarketCatalog.Services.Select(s => new { s.Id, s.Name, s.Description, s.Materials, s.Extensions, s.Hint }));

        /// <summary>Teslimat ve iletişim bilgisi (sepetteki bütün siparişlerde ortak)</summary>
        private sealed record Contact(string Delivery, string? Phone, string? Address, string Preference);

        private static readonly System.Text.RegularExpressions.Regex PhonePattern = new(@"^\+?[0-9 ()\-]{10,20}$");

        /// <summary>Teslimat: elden ya da kargo (adres ister). İletişim: site, whatsapp, telefon (telefon ister) ya da eposta.</summary>
        private static (Contact? Contact, string? Error) ReadContact(string? delivery, string? phone, string? address, string? contact)
        {
            delivery = string.IsNullOrWhiteSpace(delivery) ? MarketDelivery.Pickup : delivery.Trim();
            contact = string.IsNullOrWhiteSpace(contact) ? MarketContact.Site : contact.Trim();
            phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
            address = string.IsNullOrWhiteSpace(address) ? null : address.Trim();
            if (!MarketDelivery.All.Contains(delivery)) return (null, "Teslimat elden ya da kargo olmalı.");
            if (!MarketContact.All.Contains(contact)) return (null, "Geçersiz iletişim tercihi.");
            if (phone != null && !PhonePattern.IsMatch(phone)) return (null, "Telefon numarası geçerli değil.");
            if (phone == null && contact is MarketContact.WhatsApp or MarketContact.Phone) return (null, "WhatsApp ya da telefonla iletişim için numaranı yaz.");
            if (delivery == MarketDelivery.Cargo && (address == null || address.Length < 10)) return (null, "Kargo için açık adresini yaz.");
            if (address?.Length > 500) return (null, "Adres en fazla 500 karakter olabilir.");
            // Elden teslimde adres saklanmaz (gereksiz kişisel veri tutulmasın)
            return (new Contact(delivery, phone, delivery == MarketDelivery.Cargo ? address : null, contact), null);
        }

        /// <summary>Sepetteki ya da tek bir siparişin satırı</summary>
        private sealed record OrderLine(string? Service, string? Material, int Quantity, string? Dimensions, string? Note, IFormFile? File,
            string? SourceType, int? SourceId, int? FilamentId, int? Infill);

        /// <summary>
        /// Satırı doğrular, dosyayı depoya koyar (yüklenen ya da projeden kopyalanan) ve siparişi hazırlar; kaydetmez.
        /// Hata olursa depoya konan dosya silinir.
        /// </summary>
        private async Task<(MarketOrder? Order, IActionResult? Error)> PrepareOrder(OrderLine line, Contact contact, string? cartId, decimal? shippingFee)
        {
            var def = MarketCatalog.Find(line.Service ?? string.Empty);
            if (def == null) return (null, BadRequest(new { message = "Geçersiz hizmet." }));
            var material = line.Material ?? string.Empty;
            if (!def.Materials.Contains(material)) return (null, BadRequest(new { message = "Bu hizmet için geçersiz malzeme." }));
            var quantity = line.Quantity;
            if (quantity < 1 || quantity > 100) return (null, BadRequest(new { message = "Adet 1 ile 100 arasında olmalı." }));
            // 3B baskıda filament ve doluluk seçilebilir; filament seçilen malzemeden ve stokta olmalı
            Filament? filament = null;
            if (line.FilamentId != null)
            {
                if (def.Id != "baski") return (null, BadRequest(new { message = "Filament yalnızca 3B baskıda seçilir." }));
                filament = await _context.Filaments.AsNoTracking().FirstOrDefaultAsync(f => f.Id == line.FilamentId && f.InStock);
                if (filament == null) return (null, BadRequest(new { message = "Seçilen filament stokta yok." }));
                if (filament.Material != material) return (null, BadRequest(new { message = "Filament seçilen malzemeden olmalı." }));
            }
            var infill = line.Infill;
            if (infill is < 0 or > 100) return (null, BadRequest(new { message = "Doluluk %0-100 olmalı." }));
            var dimensions = string.IsNullOrWhiteSpace(line.Dimensions) ? null : line.Dimensions.Trim();
            if (dimensions?.Length > 100) return (null, BadRequest(new { message = "Ölçü en fazla 100 karakter olabilir." }));
            var note = string.IsNullOrWhiteSpace(line.Note) ? null : line.Note.Trim();
            if (note?.Length > 1000) return (null, BadRequest(new { message = "Not en fazla 1000 karakter olabilir." }));

            // Dosya ya yüklenir ya da projedeki bir model/dosyadan alınır (yeniden yüklemeden)
            var file = line.File;
            var source = file == null && line.SourceType != null ? await ResolveSource(line.SourceType, line.SourceId) : null;
            if (file == null && line.SourceType != null && source == null) return (null, NotFound(new { message = "Projedeki dosya bulunamadı." }));
            if (file == null && source == null) return (null, BadRequest(new { message = "Tasarım dosyanı ekle." }));
            if (file != null && (file.Length == 0 || file.Length > MaxFileSize)) return (null, BadRequest(new { message = "Dosya boş olamaz ve en fazla 50 MB olabilir." }));

            var originalName = file != null ? Path.GetFileName(file.FileName) : source!.FileName;
            var extension = Path.GetExtension(originalName).ToLowerInvariant();
            if (!def.Extensions.Contains(extension))
                return (null, BadRequest(new { message = $"{def.Name} için kabul edilen dosyalar: {string.Join(", ", def.Extensions).ToUpperInvariant()}" }));

            // Sipariş dosyaları herkese açık değil: "market/" yalnızca bu controller'dan okunur.
            // Projeden alınan dosya kopyalanır: proje sonradan değişse de sipariş kendi dosyasıyla kalır.
            var stored = $"{Guid.NewGuid()}{extension}";
            long size;
            if (file != null)
            {
                await using var upload = file.OpenReadStream();
                await _store.SaveAsync($"market/{stored}", upload, "application/octet-stream");
                size = file.Length;
            }
            else
            {
                var copied = await _store.CopyAsync(source!.Key, $"market/{stored}", "application/octet-stream", MaxFileSize, HttpContext.RequestAborted);
                if (copied == null) return (null, NotFound(new { message = "Projedeki dosya depoda bulunamadı." }));
                if (copied < 0) return (null, BadRequest(new { message = "Dosya boş olamaz ve en fazla 50 MB olabilir." }));
                size = copied.Value;
            }

            // STL ise hacim ve (filament seçildiyse) tahmini fiyat: kayıtlı kopyadan okunur
            Estimate? estimate = null;
            if (def.Id == "baski" && extension == ".stl")
            {
                var saved = await _store.OpenAsync($"market/{stored}", HttpContext.RequestAborted);
                if (saved != null)
                    await using (saved.Content)
                        estimate = EstimateFrom(saved.Content, filament, infill ?? 20, quantity);
            }
            // Ölçü yazılmadıysa STL'deki dış ölçüler
            if (dimensions == null && estimate != null)
                dimensions = string.Create(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"), $"{estimate.SizeX:0.#} x {estimate.SizeY:0.#} x {estimate.SizeZ:0.#} mm");

            var label = source == null ? null : $"{source.ProjectTitle} · {source.FileName}";
            return (new MarketOrder
            {
                FilamentId = filament?.Id,
                FilamentLabel = filament == null ? null : $"{filament.Material} · {filament.ColorName}",
                Infill = def.Id == "baski" ? infill ?? 20 : null,
                VolumeCm3 = estimate?.VolumeCm3,
                EstimatedGrams = estimate?.Grams is { } g ? (decimal)g : null,
                EstimatedPrice = estimate?.Price,
                UserId = CurrentUser.IdOf(User)!.Value,
                Service = def.Id,
                Material = material,
                Quantity = quantity,
                Dimensions = dimensions,
                Note = note,
                FileName = originalName.Length > 255 ? originalName[^255..] : originalName,
                StoredName = stored,
                FileSize = size,
                ProjectId = source?.ProjectId,
                SourceLabel = label?.Length > 300 ? label[..300] : label,
                Delivery = contact.Delivery,
                Phone = contact.Phone,
                Address = contact.Address,
                ContactPreference = contact.Preference,
                CartId = cartId,
                ShippingFee = shippingFee,
            }, null);
        }

        /// <summary>Kargo ücreti (TL): Market:ShippingFee, yoksa 200</summary>
        private decimal ShippingFee => HttpContext.RequestServices.GetRequiredService<IConfiguration>().GetValue("Market:ShippingFee", 200m);

        /// <summary>Siparişleri kaydeder ve yöneticilere bir kez haber verir; kayıt olmazsa dosyalar silinir</summary>
        private async Task SaveOrders(List<MarketOrder> orders, string what)
        {
            var userId = CurrentUser.IdOf(User)!.Value;
            var me = CurrentUser.NameOf(User);
            _context.MarketOrders.AddRange(orders);
            // Yöneticilere haber ver (bildirim zili) — siparişle aynı SaveChanges içinde atomik yazılır
            var staff = await _context.Users.Where(u => u.Role == Roles.Admin || u.Role == Roles.Owner).Select(u => u.Id).ToListAsync();
            foreach (var id in staff)
                _notifications.Add(id, userId, $"{me} {what}", "/market?sekme=gelen");
            try
            {
                await _context.SaveChangesAsync();
            }
            catch
            {
                foreach (var o in orders) await _store.DeleteAsync($"market/{o.StoredName}");
                throw;
            }
        }

        // POST: api/market/siparis   (multipart: service, material, quantity, dimensions?, note?, file | sourceType+sourceId,
        // filamentId?, infill?, delivery?, phone?, address?, contact?)
        [HttpPost("siparis")]
        [Authorize]
        [EnableRateLimiting("UploadLimiter")]
        [RequestSizeLimit(MaxFileSize + 1_000_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxFileSize + 1_000_000)]
        public async Task<IActionResult> CreateOrder([FromForm] string service, [FromForm] string material, [FromForm] int quantity,
            [FromForm] string? dimensions, [FromForm] string? note, IFormFile? file,
            [FromForm] string? sourceType, [FromForm] int? sourceId, [FromForm] int? filamentId, [FromForm] int? infill,
            [FromForm] string? delivery, [FromForm] string? phone, [FromForm] string? address, [FromForm] string? contact)
        {
            var (info, contactError) = ReadContact(delivery, phone, address, contact);
            if (info == null) return BadRequest(new { message = contactError });
            var fee = info.Delivery == MarketDelivery.Cargo ? ShippingFee : (decimal?)null;
            var (order, error) = await PrepareOrder(new OrderLine(service, material, quantity, dimensions, note, file, sourceType, sourceId, filamentId, infill), info, null, fee);
            if (order == null) return error!;
            var def = MarketCatalog.Find(order.Service)!;
            await SaveOrders(new() { order }, $"yeni bir {def.Name.ToLowerInvariant()} siparişi verdi.");
            return Ok(Dto(order, CurrentUser.NameOf(User)));
        }

        public class CartForm
        {
            public List<IFormFile> Files { get; set; } = new();
            public List<string> Materials { get; set; } = new();
            public List<int> Quantities { get; set; } = new();
            /// <summary>Her satır için filament (seçilmediyse 0)</summary>
            public List<int> FilamentIds { get; set; } = new();
            public List<int> Infills { get; set; } = new();
            public string? Note { get; set; }
            public string? Delivery { get; set; }
            public string? Phone { get; set; }
            public string? Address { get; set; }
            public string? Contact { get; set; }
        }

        private const int MaxCartItems = 10;

        // POST: api/market/sepet   (multipart, satırlar sırayla: files[], materials[], quantities[], filamentIds[], infills[];
        // ortak: note?, delivery, phone?, address?, contact) — 3B baskı sepeti: her dosya ayrı sipariş olur, aynı
        // sepet numarasını taşır; kargo ücreti sepete bir kez (ilk siparişe) yazılır.
        [HttpPost("sepet")]
        [Authorize]
        [EnableRateLimiting("UploadLimiter")]
        [RequestSizeLimit(MaxCartItems * MaxFileSize + 1_000_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxCartItems * MaxFileSize + 1_000_000)]
        public async Task<IActionResult> CreateCart([FromForm] CartForm form)
        {
            var count = form.Files.Count;
            if (count == 0) return BadRequest(new { message = "Sepet boş." });
            if (count > MaxCartItems) return BadRequest(new { message = $"Sepette en fazla {MaxCartItems} dosya olabilir." });
            if (form.Materials.Count != count || form.Quantities.Count != count || form.FilamentIds.Count != count || form.Infills.Count != count)
                return BadRequest(new { message = "Sepet satırları eksik." });
            var (info, contactError) = ReadContact(form.Delivery, form.Phone, form.Address, form.Contact);
            if (info == null) return BadRequest(new { message = contactError });

            var cartId = Guid.NewGuid().ToString("N")[..12];
            var orders = new List<MarketOrder>();
            for (var i = 0; i < count; i++)
            {
                var fee = i == 0 && info.Delivery == MarketDelivery.Cargo ? ShippingFee : (decimal?)null;
                var line = new OrderLine("baski", form.Materials[i], form.Quantities[i], null, form.Note, form.Files[i], null, null,
                    form.FilamentIds[i] > 0 ? form.FilamentIds[i] : null, form.Infills[i]);
                var (order, error) = await PrepareOrder(line, info, cartId, fee);
                if (order == null)
                {
                    foreach (var o in orders) await _store.DeleteAsync($"market/{o.StoredName}");
                    // Hangi satır olduğu da söylensin
                    if (error is ObjectResult { Value: var body } result && body?.GetType().GetProperty("message")?.GetValue(body) is string message)
                        return StatusCode(result.StatusCode ?? 400, new { message = $"{i + 1}. dosya ({form.Files[i].FileName}): {message}" });
                    return error!;
                }
                orders.Add(order);
            }
            await SaveOrders(orders, $"{count} dosyalık bir 3B baskı sepeti gönderdi.");
            var name = CurrentUser.NameOf(User);
            return Ok(new { cartId, orders = orders.Select(o => Dto(o, name)) });
        }

        // GET: api/market/siparislerim
        [HttpGet("siparislerim")]
        [Authorize]
        public async Task<IActionResult> MyOrders()
        {
            var me = CurrentUser.IdOf(User);
            var list = await _context.MarketOrders.AsNoTracking()
                .Where(o => o.UserId == me)
                .OrderByDescending(o => o.CreatedAt)
                .ToListAsync();
            var name = CurrentUser.NameOf(User);
            return Ok(list.Select(o => Dto(o, name)));
        }

        // GET: api/market/siparisler?durum=alindi   (yöneticiler)
        [HttpGet("siparisler")]
        [Authorize]
        public async Task<IActionResult> AllOrders([FromQuery] string? durum)
        {
            if (!_current.IsAdmin(User)) return StatusCode(403, new { message = "Gelen siparişleri yalnızca kulüp yöneticileri görür." });
            var query = _context.MarketOrders.AsNoTracking();
            if (!string.IsNullOrEmpty(durum) && MarketStatus.All.Contains(durum)) query = query.Where(o => o.Status == durum);
            var list = await query
                .OrderBy(o => o.Status == MarketStatus.Delivered || o.Status == MarketStatus.Cancelled) // bitenler sonda
                .ThenByDescending(o => o.CreatedAt)
                .Take(200)
                .Select(o => new { Order = o, Username = o.User!.Username })
                .ToListAsync();
            return Ok(list.Select(x => Dto(x.Order, x.Username)));
        }

        // GET: api/market/siparis/{id}/dosya   (sipariş sahibi ya da yönetici)
        [HttpGet("siparis/{id:int}/dosya")]
        [Authorize]
        public async Task<IActionResult> DownloadFile(int id)
        {
            var order = await _context.MarketOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id);
            if (order == null) return NotFound(new { message = "Sipariş bulunamadı." });
            if (!_current.CanManage(User, order.UserId)) return StatusCode(403, new { message = "Bu dosyayı göremezsin." });

            var key = $"market/{Path.GetFileName(order.StoredName)}";
            var stored = FileKeys.IsValid(key) ? await _store.OpenAsync(key, HttpContext.RequestAborted) : null;
            if (stored == null) return NotFound(new { message = "Dosya bulunamadı." });
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(stored.Content, "application/octet-stream", order.FileName, enableRangeProcessing: stored.Content.CanSeek);
        }

        /// <summary>Durum değişikliğini kaydeder ve karşı tarafa bildirir.</summary>
        private void Notify(MarketOrder order, int toUserId, string text) =>
            _notifications.Add(toUserId, CurrentUser.IdOf(User), text, toUserId == order.UserId ? "/market?sekme=siparislerim" : "/market?sekme=gelen");

        // POST: api/market/siparis/{id}/onay   — sahibi, fiyat verilmiş siparişi onaylar
        [HttpPost("siparis/{id:int}/onay")]
        [Authorize]
        public async Task<IActionResult> Approve(int id)
        {
            var order = await _context.MarketOrders.FindAsync(id);
            if (order == null) return NotFound(new { message = "Sipariş bulunamadı." });
            if (order.UserId != CurrentUser.IdOf(User)) return StatusCode(403, new { message = "Bu sipariş senin değil." });
            if (order.Status != MarketStatus.Quoted) return BadRequest(new { message = "Yalnızca fiyat verilmiş sipariş onaylanır." });

            order.Status = MarketStatus.Approved;
            order.UpdatedAt = DateTime.UtcNow;
            var staff = await _context.Users.Where(u => u.Role == Roles.Admin || u.Role == Roles.Owner).Select(u => u.Id).ToListAsync();
            foreach (var s in staff) Notify(order, s, $"{CurrentUser.NameOf(User)} #{order.Id} numaralı siparişin fiyatını onayladı.");
            await _context.SaveChangesAsync();
            return Ok(Dto(order, CurrentUser.NameOf(User)));
        }

        // POST: api/market/siparis/{id}/iptal   — sahibi, üretime girmemiş siparişi iptal eder
        [HttpPost("siparis/{id:int}/iptal")]
        [Authorize]
        public async Task<IActionResult> Cancel(int id)
        {
            var order = await _context.MarketOrders.FindAsync(id);
            if (order == null) return NotFound(new { message = "Sipariş bulunamadı." });
            if (order.UserId != CurrentUser.IdOf(User)) return StatusCode(403, new { message = "Bu sipariş senin değil." });
            if (order.Status is not (MarketStatus.Received or MarketStatus.Quoted or MarketStatus.Approved))
                return BadRequest(new { message = "Üretime girmiş sipariş iptal edilemez; atölyeyle konuş." });

            order.Status = MarketStatus.Cancelled;
            order.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return Ok(Dto(order, CurrentUser.NameOf(User)));
        }

        public class UpdateOrderDto
        {
            public string Status { get; set; } = string.Empty;
            public decimal? Price { get; set; }
            public string? StaffNote { get; set; }
        }

        // PUT: api/market/siparis/{id}   — yönetici: durum, fiyat, not
        [HttpPut("siparis/{id:int}")]
        [Authorize]
        public async Task<IActionResult> Update(int id, UpdateOrderDto dto)
        {
            if (!_current.IsAdmin(User)) return StatusCode(403, new { message = "Siparişleri yalnızca kulüp yöneticileri günceller." });
            var order = await _context.MarketOrders.Include(o => o.User).FirstOrDefaultAsync(o => o.Id == id);
            if (order == null) return NotFound(new { message = "Sipariş bulunamadı." });
            if (!MarketStatus.All.Contains(dto.Status)) return BadRequest(new { message = "Geçersiz durum." });
            if (dto.Price is < 0 or > 1_000_000) return BadRequest(new { message = "Fiyat 0 ile 1.000.000 TL arasında olmalı." });
            if (dto.Status == MarketStatus.Quoted && dto.Price == null) return BadRequest(new { message = "Fiyat vermek için tutarı yaz." });
            var note = string.IsNullOrWhiteSpace(dto.StaffNote) ? null : dto.StaffNote.Trim();
            if (note?.Length > 1000) return BadRequest(new { message = "Not en fazla 1000 karakter olabilir." });

            var changed = order.Status != dto.Status;
            order.Status = dto.Status;
            order.Price = dto.Price;
            order.StaffNote = note;
            order.UpdatedAt = DateTime.UtcNow;

            if (changed)
            {
                var service = MarketCatalog.Find(order.Service)?.Name ?? order.Service;
                var priceText = dto.Status == MarketStatus.Quoted && dto.Price != null ? $" Fiyat: {dto.Price:0.##} TL." : "";
                Notify(order, order.UserId, $"{service} siparişin (#{order.Id}) {MarketStatus.Label(dto.Status)}.{priceText}");
            }
            await _context.SaveChangesAsync();
            return Ok(Dto(order, order.User!.Username));
        }
    }
}
