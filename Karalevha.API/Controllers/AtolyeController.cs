using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Karalevha.API.Data;
using Karalevha.API.Models;
using Karalevha.API.Services;

namespace Karalevha.API.Controllers
{
    /// <summary>
    /// Atölye: ekipman ve ekipman rezervasyonları. Atölye E-Oba'daki "atolye" kanallarında yaşar: ekipmanı kanalı
    /// yönetenler (ve kulüp yöneticisi) ekler, kanala yazabilenler rezervasyon yapar, kanalı okuyabilen takvimi görür.
    /// Kanalı olmayan eski kulüp ekipmanı (ChannelId boş) eski kurallarla çalışmaya devam eder: yönetici yönetir,
    /// her üye rezervasyon yapar; kulüp yöneticisi onu bir atölye kanalına taşıyabilir.
    /// </summary>
    [Route("api/atolye")]
    [ApiController]
    public class AtolyeController : ControllerBase
    {
        private static readonly HashSet<string> Kinds = new() { "yazici", "lehim", "lazer", "diger" };
        private static readonly HashSet<string> Statuses = new() { "hazir", "bakimda" };
        private static readonly TimeSpan MaxDuration = TimeSpan.FromHours(12);
        private static readonly TimeSpan MaxAhead = TimeSpan.FromDays(30);

        private readonly AppDbContext _context;
        private readonly CurrentUser _current;
        private readonly NotificationService _notifications;
        private readonly ObaAccess _access;
        private readonly HubRelay _relay;
        private readonly ILogger<AtolyeController> _log;

        public AtolyeController(AppDbContext context, CurrentUser current, NotificationService notifications, ObaAccess access,
            HubRelay relay, ILogger<AtolyeController> log)
        {
            _context = context;
            _current = current;
            _notifications = notifications;
            _access = access;
            _relay = relay;
            _log = log;
        }

        // ------------------------------------------------------------ Kanal hakları

        private Task<ObaAccess.Rights> RightsAsync(int channelId) =>
            _access.RightsAsync(channelId, ObaChannelTypes.Workshop, CurrentUser.IdOf(User), _current.IsAdmin(User));

        private IActionResult Denied(ObaAccess.Rights r) =>
            r.Channel == null ? NotFound(new { message = "Atölye kanalı bulunamadı." })
            : !r.CanRead ? (CurrentUser.IdOf(User) == null ? Unauthorized() : StatusCode(403, new { message = "Bu kanalı göremezsin." }))
            : StatusCode(403, new { message = "Bu atölyede bunu yapma yetkin yok." });

        /// <summary>Ekipmanın kanalındaki haklar; eski (kanalsız) ekipmanda null</summary>
        private async Task<ObaAccess.Rights?> RightsOfAsync(Equipment e) =>
            e.ChannelId is int ch ? await RightsAsync(ch) : null;

        /// <summary>Ekipmanı yönetebilir mi: kanalı yöneten ya da (kanalsızsa) kulüp yöneticisi</summary>
        private bool CanManageEquipment(ObaAccess.Rights? rights) => rights?.CanManage ?? _current.IsAdmin(User);

        private void Changed(int? channelId)
        {
            if (channelId is not int id) return;
            _ = _relay.ToChannelAsync(id, ObaBoardsController.ChangedEvent, new { channelId = id, type = ObaChannelTypes.Workshop })
                .ContinueWith(t => _log.LogWarning(t.Exception, "Kanal değişikliği yayınlanamadı"), TaskContinuationOptions.OnlyOnFaulted);
        }

        // ------------------------------------------------------------ Ekipman

        public class EquipmentDto
        {
            public string Name { get; set; } = string.Empty;
            public string Kind { get; set; } = "yazici";
            public string? Description { get; set; }
            public string Status { get; set; } = "hazir";
            /// <summary>Atölye kanalı; boşsa kanalsız kulüp ekipmanı (yalnızca kulüp yöneticisi)</summary>
            public int? ChannelId { get; set; }
        }

        // GET: api/atolye/ekipman            — kanalsız kulüp ekipmanı
        // GET: api/atolye/ekipman?kanal=ID   — bir atölye kanalının ekipmanı ve kişinin hakları
        [HttpGet("ekipman")]
        public async Task<IActionResult> GetEquipment([FromQuery] int? kanal)
        {
            ObaAccess.Rights? rights = null;
            if (kanal != null)
            {
                rights = await RightsAsync(kanal.Value);
                if (rights.Channel == null || !rights.CanRead) return Denied(rights);
            }
            var now = DateTime.UtcNow;
            var list = await _context.Equipment.AsNoTracking()
                .Where(e => e.ChannelId == kanal)
                .OrderBy(e => e.Kind).ThenBy(e => e.Name)
                .Select(e => new
                {
                    e.Id,
                    e.Name,
                    e.Kind,
                    e.Description,
                    e.Status,
                    // Şu an kullanımda mı?
                    InUse = _context.Reservations.Any(r => r.EquipmentId == e.Id && r.StartsAt <= now && r.EndsAt > now)
                })
                .ToListAsync();
            if (rights == null) return Ok(list);
            return Ok(new { items = list, canWrite = rights.CanWrite, canManage = rights.CanManage });
        }

        private IActionResult? ValidateEquipment(EquipmentDto dto)
        {
            var name = dto.Name?.Trim() ?? string.Empty;
            if (name.Length == 0 || name.Length > 100) return BadRequest(new { message = "Ekipman adı 1-100 karakter olmalı." });
            if (!Kinds.Contains(dto.Kind)) return BadRequest(new { message = "Geçersiz ekipman türü." });
            if (!Statuses.Contains(dto.Status)) return BadRequest(new { message = "Geçersiz durum." });
            if (dto.Description?.Length > 500) return BadRequest(new { message = "Açıklama en fazla 500 karakter olabilir." });
            return null;
        }

        // POST: api/atolye/ekipman  (yönetici)
        [HttpPost("ekipman")]
        [Authorize]
        public async Task<IActionResult> CreateEquipment(EquipmentDto dto)
        {
            if (dto.ChannelId is int channelId)
            {
                var r = await RightsAsync(channelId);
                if (r.Channel == null || !r.CanManage) return r.Channel != null && r.CanRead
                    ? StatusCode(403, new { message = "Ekipmanı yalnızca atölyeyi yönetenler ekleyebilir." })
                    : Denied(r);
                if (await _context.Equipment.CountAsync(e => e.ChannelId == channelId) >= MaxEquipmentPerChannel)
                    return BadRequest(new { message = $"Bir atölyede en fazla {MaxEquipmentPerChannel} ekipman olabilir." });
            }
            else if (!_current.IsAdmin(User)) return StatusCode(403, new { message = "Ekipmanı yalnızca kulüp yöneticisi ekleyebilir." });
            if (ValidateEquipment(dto) is { } invalid) return invalid;

            var item = new Equipment
            {
                Name = dto.Name.Trim(),
                Kind = dto.Kind,
                Description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim(),
                Status = dto.Status,
                ChannelId = dto.ChannelId
            };
            _context.Equipment.Add(item);
            await _context.SaveChangesAsync();
            Changed(item.ChannelId);
            return Ok(new { item.Id, item.Name, item.Kind, item.Description, item.Status, InUse = false });
        }

        // PUT: api/atolye/ekipman/{id}  (yönetici)
        [HttpPut("ekipman/{id:int}")]
        [Authorize]
        public async Task<IActionResult> UpdateEquipment(int id, EquipmentDto dto)
        {
            var item = await _context.Equipment.FindAsync(id);
            if (item == null) return NotFound(new { message = "Ekipman bulunamadı." });
            if (!CanManageEquipment(await RightsOfAsync(item))) return StatusCode(403, new { message = "Bu ekipmanı düzenleyemezsin." });
            if (ValidateEquipment(dto) is { } invalid) return invalid;

            item.Name = dto.Name.Trim();
            item.Kind = dto.Kind;
            item.Description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim();
            item.Status = dto.Status;
            await _context.SaveChangesAsync();
            Changed(item.ChannelId);
            return Ok(new { success = true });
        }

        // DELETE: api/atolye/ekipman/{id}  (yönetici; rezervasyonları da silinir)
        [HttpDelete("ekipman/{id:int}")]
        [Authorize]
        public async Task<IActionResult> DeleteEquipment(int id)
        {
            var item = await _context.Equipment.FindAsync(id);
            if (item == null) return NotFound(new { message = "Ekipman bulunamadı." });
            if (!CanManageEquipment(await RightsOfAsync(item))) return StatusCode(403, new { message = "Bu ekipmanı silemezsin." });

            _context.Reservations.RemoveRange(_context.Reservations.Where(r => r.EquipmentId == id));
            _context.Equipment.Remove(item);
            await _context.SaveChangesAsync();
            Changed(item.ChannelId);
            return Ok(new { success = true });
        }

        public class MoveDto
        {
            public int ChannelId { get; set; }
        }

        // POST: api/atolye/ekipman/{id}/kanala-tasi   — kulüp yöneticisi kanalsız ekipmanı (rezervasyonlarıyla) bir atölye kanalına taşır
        [HttpPost("ekipman/{id:int}/kanala-tasi")]
        [Authorize]
        public async Task<IActionResult> MoveToChannel(int id, MoveDto dto)
        {
            if (!_current.IsAdmin(User)) return StatusCode(403, new { message = "Ekipmanı yalnızca kulüp yöneticisi taşıyabilir." });
            var item = await _context.Equipment.FindAsync(id);
            if (item == null) return NotFound(new { message = "Ekipman bulunamadı." });
            if (item.ChannelId != null) return BadRequest(new { message = "Bu ekipman zaten bir atölyede." });
            var r = await RightsAsync(dto.ChannelId);
            if (r.Channel == null || !r.CanRead) return Denied(r);
            item.ChannelId = dto.ChannelId;
            await _context.SaveChangesAsync();
            Changed(item.ChannelId);
            return Ok(new { success = true });
        }

        private const int MaxEquipmentPerChannel = 100;

        // ------------------------------------------------------------ Rezervasyon

        private static IQueryable<object> ProjectReservations(IQueryable<Reservation> query) =>
            query.Select(r => new
            {
                r.Id,
                r.EquipmentId,
                EquipmentName = r.Equipment!.Name,
                r.StartsAt,
                r.EndsAt,
                r.Note,
                r.UserId,
                Username = r.User!.Username,
                r.PrintModelId,
                PrintModelTitle = r.PrintModel != null ? r.PrintModel.Title : null
            });

        // GET: api/atolye/rezervasyon?from=...&to=...&equipmentId=...&kanal=...
        // kanal verilmezse kanalsız ekipmanın rezervasyonları; verilirse o atölyenin (okuma hakkı gerekir)
        [HttpGet("rezervasyon")]
        public async Task<IActionResult> GetReservations([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? equipmentId, [FromQuery] int? kanal)
        {
            if (kanal != null)
            {
                var rights = await RightsAsync(kanal.Value);
                if (rights.Channel == null || !rights.CanRead) return Denied(rights);
            }
            var start = (from ?? DateTime.UtcNow.Date).ToUniversalTime();
            var end = (to ?? start.AddDays(7)).ToUniversalTime();
            if (end <= start || end - start > TimeSpan.FromDays(62)) return BadRequest(new { message = "Geçersiz tarih aralığı." });

            var query = _context.Reservations.AsNoTracking().Where(r => r.EndsAt > start && r.StartsAt < end && r.Equipment!.ChannelId == kanal);
            if (equipmentId != null) query = query.Where(r => r.EquipmentId == equipmentId);

            return Ok(await ProjectReservations(query.OrderBy(r => r.StartsAt)).ToListAsync());
        }

        // GET: api/atolye/rezervasyon/benim  (gelecek ve süren rezervasyonlarım)
        [HttpGet("rezervasyon/benim")]
        [Authorize]
        public async Task<IActionResult> GetMyReservations()
        {
            var userId = CurrentUser.IdOf(User);
            var now = DateTime.UtcNow;
            return Ok(await ProjectReservations(_context.Reservations.AsNoTracking()
                .Where(r => r.UserId == userId && r.EndsAt > now)
                .OrderBy(r => r.StartsAt)).ToListAsync());
        }

        public class ReservationDto
        {
            public int EquipmentId { get; set; }
            public DateTime StartsAt { get; set; }
            public DateTime EndsAt { get; set; }
            public string? Note { get; set; }
            public int? PrintModelId { get; set; }
        }

        // POST: api/atolye/rezervasyon
        [HttpPost("rezervasyon")]
        [Authorize]
        public async Task<IActionResult> CreateReservation(ReservationDto dto)
        {
            var userId = CurrentUser.IdOf(User);
            if (userId == null) return Unauthorized();

            var equipment = await _context.Equipment.FindAsync(dto.EquipmentId);
            if (equipment == null) return NotFound(new { message = "Ekipman bulunamadı." });
            var rights = await RightsOfAsync(equipment);
            if (rights is { CanWrite: false }) return rights.CanRead
                ? StatusCode(403, new { message = "Bu atölyede rezervasyon yapma yetkin yok." })
                : Denied(rights);
            if (equipment.Status != "hazir") return BadRequest(new { message = $"{equipment.Name} şu an bakımda, rezervasyon yapılamaz." });

            var start = dto.StartsAt.ToUniversalTime();
            var end = dto.EndsAt.ToUniversalTime();
            var now = DateTime.UtcNow;
            if (end <= start) return BadRequest(new { message = "Bitiş saati başlangıçtan sonra olmalı." });
            if (end - start > MaxDuration) return BadRequest(new { message = "Bir rezervasyon en fazla 12 saat olabilir." });
            if (start < now.AddMinutes(-5)) return BadRequest(new { message = "Geçmiş bir saate rezervasyon yapılamaz." });
            if (start > now + MaxAhead) return BadRequest(new { message = "En fazla 30 gün sonrasına rezervasyon yapılabilir." });

            var note = string.IsNullOrWhiteSpace(dto.Note) ? null : dto.Note.Trim();
            if (note?.Length > 300) return BadRequest(new { message = "Not en fazla 300 karakter olabilir." });

            if (dto.PrintModelId != null && !await _context.PrintModels.AnyAsync(m => m.Id == dto.PrintModelId))
                return BadRequest(new { message = "Seçilen model bulunamadı." });

            // Aynı ekipmana gelen rezervasyonlar sırayla işlenir: işlem boyunca o ekipmanın kilidi tutulur (işlem bitince
            // kendiliğinden kalkar). Böylece aynı anda gelen çakışan istekler birbirini beklemez/kilitlemez (deadlock
            // olmaz) ve ikincisi, kimin hangi saatleri tuttuğunu söyleyen 409'u alır. Asıl garanti yine veritabanında:
            // EX_Reservations_NoOverlap kuralı kilidi atlayan bir kaydı da reddeder.
            await using var tx = await _context.Database.BeginTransactionAsync();
            await _context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({ReservationLockSpace}, {dto.EquipmentId})");

            var clash = await FindClashAsync(dto.EquipmentId, start, end);
            if (clash != null) return clash;

            var reservation = new Reservation
            {
                EquipmentId = dto.EquipmentId,
                UserId = userId.Value,
                StartsAt = start,
                EndsAt = end,
                Note = note,
                PrintModelId = dto.PrintModelId
            };
            _context.Reservations.Add(reservation);
            try
            {
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException
            {
                SqlState: Npgsql.PostgresErrorCodes.ExclusionViolation or Npgsql.PostgresErrorCodes.DeadlockDetected
            })
            {
                // Kilidi atlayan bir kayıt (ör. elle) aynı saatleri tutuyor: kural reddetti
                await tx.RollbackAsync();
                _context.Entry(reservation).State = EntityState.Detached;
                return await FindClashAsync(dto.EquipmentId, start, end)
                       ?? Conflict(new { message = "Bu saatler az önce başka biri tarafından ayrıldı, lütfen tekrar dene." });
            }
            Changed(equipment.ChannelId);
            return Ok(await ProjectReservations(_context.Reservations.Where(r => r.Id == reservation.Id)).FirstAsync());
        }

        /// <summary>Rezervasyon kilitlerinin ad alanı (pg_advisory_xact_lock'un ilk anahtarı); başka kilitlerle karışmasın</summary>
        private const int ReservationLockSpace = 7301;

        /// <summary>Aynı ekipmanda bu aralıkla kesişen rezervasyon varsa 409 (kimde, hangi saatler); yoksa null.
        /// Bitişi diğerinin başlangıcına eşit olan ardışık rezervasyonlar çakışmaz.</summary>
        private async Task<IActionResult?> FindClashAsync(int equipmentId, DateTime start, DateTime end)
        {
            var clash = await _context.Reservations.AsNoTracking()
                .Include(r => r.User)
                .Where(r => r.EquipmentId == equipmentId && r.StartsAt < end && r.EndsAt > start)
                .OrderBy(r => r.StartsAt)
                .FirstOrDefaultAsync();
            if (clash == null) return null;
            var tr = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
            string fmt(DateTime t) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(t, DateTimeKind.Utc), tr).ToString("HH:mm");
            return Conflict(new { message = $"Bu saatler dolu: {clash.User?.Username} {fmt(clash.StartsAt)}–{fmt(clash.EndsAt)} arasında kullanıyor." });
        }

        // DELETE: api/atolye/rezervasyon/{id}  (sahibi ya da yönetici)
        [HttpDelete("rezervasyon/{id:int}")]
        [Authorize]
        public async Task<IActionResult> CancelReservation(int id)
        {
            var reservation = await _context.Reservations.Include(r => r.Equipment).FirstOrDefaultAsync(r => r.Id == id);
            if (reservation == null) return NotFound(new { message = "Rezervasyon bulunamadı." });
            var rights = await RightsOfAsync(reservation.Equipment!);
            var own = CurrentUser.IdOf(User) == reservation.UserId;
            if (!own && !CanManageEquipment(rights)) return StatusCode(403, new { message = "Bu rezervasyonu iptal edemezsin." });

            _context.Reservations.Remove(reservation);

            // Yönetici başkasının rezervasyonunu iptal ettiyse sahibine haber ver
            if (!own)
                _notifications.Add(reservation.UserId, CurrentUser.IdOf(User),
                    $"{reservation.Equipment?.Name} rezervasyonun yönetici tarafından iptal edildi.",
                    rights?.Channel is { } ch ? $"/e-oba/{ch.ObaId}?kanal={ch.Id}" : "/e-oba");

            await _context.SaveChangesAsync();
            Changed(reservation.Equipment?.ChannelId);
            return Ok(new { success = true });
        }
    }
}
