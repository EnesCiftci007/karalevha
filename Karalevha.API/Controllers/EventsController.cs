using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Karalevha.API.Data;
using Karalevha.API.Models;
using Karalevha.API.Services;

namespace Karalevha.API.Controllers
{
    /// <summary>
    /// Etkinlikler. Etkinlikler E-Oba'daki "etkinlik" kanallarında yaşar: kanala yazabilen etkinlik açar, kanalı
    /// okuyabilen katılır, açan kişi ve kanalı yönetenler düzenler/siler. Kanalı olmayan eski kulüp etkinlikleri
    /// (ChannelId boş) eski uç noktalardan okunmaya devam eder; kulüp yöneticisi onları bir kanala taşıyabilir.
    /// </summary>
    [Route("api/etkinlik")]
    [ApiController]
    public class EventsController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly CurrentUser _current;
        private readonly NotificationService _notifications;
        private readonly ObaAccess _access;
        private readonly HubRelay _relay;
        private readonly ILogger<EventsController> _log;

        public EventsController(AppDbContext context, CurrentUser current, NotificationService notifications, ObaAccess access,
            HubRelay relay, ILogger<EventsController> log)
        {
            _context = context;
            _current = current;
            _notifications = notifications;
            _access = access;
            _relay = relay;
            _log = log;
        }

        private IQueryable<object> Project(IQueryable<ClubEvent> query)
        {
            var me = CurrentUser.IdOf(User);
            return query.Select(e => new
            {
                e.Id,
                e.Title,
                e.Description,
                e.Location,
                e.StartsAt,
                e.EndsAt,
                e.CreatedById,
                e.ChannelId,
                ObaId = e.Channel != null ? e.Channel.ObaId : (int?)null,
                CreatedBy = e.CreatedBy!.Username,
                AttendeeCount = _context.EventAttendees.Count(a => a.EventId == e.Id),
                Attending = me != null && _context.EventAttendees.Any(a => a.EventId == e.Id && a.UserId == me),
                Attendees = _context.EventAttendees.Where(a => a.EventId == e.Id).OrderBy(a => a.CreatedAt).Select(a => a.User!.Username).Take(12).ToList()
            });
        }

        /// <summary>Bitmemiş (ya da bugün başlamış) etkinlikler "yaklaşan" sayılır</summary>
        private static IQueryable<ClubEvent> Window(IQueryable<ClubEvent> query, bool past)
        {
            var cutoff = DateTime.UtcNow.AddHours(-6);
            return past
                ? query.Where(e => (e.EndsAt ?? e.StartsAt) < cutoff).OrderByDescending(e => e.StartsAt)
                : query.Where(e => (e.EndsAt ?? e.StartsAt) >= cutoff).OrderBy(e => e.StartsAt);
        }

        private Task<ObaAccess.Rights> RightsAsync(int channelId) =>
            _access.RightsAsync(channelId, ObaChannelTypes.Event, CurrentUser.IdOf(User), _current.IsAdmin(User));

        private IActionResult Denied(ObaAccess.Rights r) =>
            r.Channel == null ? NotFound(new { message = "Etkinlik kanalı bulunamadı." })
            : !r.CanRead ? (CurrentUser.IdOf(User) == null ? Unauthorized() : StatusCode(403, new { message = "Bu kanalı göremezsin." }))
            : StatusCode(403, new { message = "Bu kanalda bunu yapma yetkin yok." });

        /// <summary>Etkinliğin kanalındaki haklar; eski (kanalsız) etkinlikte herkes okur, yönetici yönetir</summary>
        private async Task<ObaAccess.Rights?> RightsOfAsync(ClubEvent e) =>
            e.ChannelId is int ch ? await RightsAsync(ch) : null;

        private static string LinkOf(ClubEvent e, ObaChannel? channel) =>
            channel != null ? $"/e-oba/{channel.ObaId}?kanal={channel.Id}" : "/e-oba";

        private void Changed(int? channelId)
        {
            if (channelId is not int id) return;
            _ = _relay.ToChannelAsync(id, ObaBoardsController.ChangedEvent, new { channelId = id, type = ObaChannelTypes.Event })
                .ContinueWith(t => _log.LogWarning(t.Exception, "Kanal değişikliği yayınlanamadı"), TaskContinuationOptions.OnlyOnFaulted);
        }

        /// <summary>
        /// Herkesin görebileceği etkinlikler: eski kanalsız etkinlikler ve listelenen açık obaların gizli olmayan,
        /// rolle saklanmayan kanallarındakiler. Ana sayfa ve arama bunu kullanır.
        /// </summary>
        public static IQueryable<ClubEvent> Public(AppDbContext db) =>
            db.Events.Where(e => e.ChannelId == null || (!e.Channel!.IsPrivate && !e.Channel.Oba!.IsPrivate && !e.Channel.Oba.IsUnlisted
                && !db.ObaChannelRoleRules.Any(r => r.ChannelId == e.ChannelId && r.Mode == ObaChannelRoleRule.Hide)));

        // GET: api/etkinlik?gecmis=true   — herkese açık etkinlikler (Public)
        [HttpGet]
        public async Task<IActionResult> GetEvents([FromQuery] bool gecmis = false, [FromQuery] int take = 50)
        {
            take = Math.Clamp(take, 1, 100);
            var query = Window(Public(_context).AsNoTracking(), gecmis);
            return Ok(await Project(query.Take(take)).ToListAsync());
        }

        // GET: api/etkinlik/kanal/{channelId}?gecmis=true
        [HttpGet("kanal/{channelId:int}")]
        public async Task<IActionResult> GetChannelEvents(int channelId, [FromQuery] bool gecmis = false, [FromQuery] int take = 50)
        {
            var r = await RightsAsync(channelId);
            if (r.Channel == null || !r.CanRead) return Denied(r);
            take = Math.Clamp(take, 1, 100);
            var query = Window(_context.Events.AsNoTracking().Where(e => e.ChannelId == channelId), gecmis);
            return Ok(new { items = await Project(query.Take(take)).ToListAsync(), canWrite = r.CanWrite, canManage = r.CanManage });
        }

        // GET: api/etkinlik/{id}
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetEvent(int id)
        {
            var e = await _context.Events.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (e == null) return NotFound(new { message = "Etkinlik bulunamadı." });
            if (await RightsOfAsync(e) is { CanRead: false } r) return Denied(r);
            return Ok(await Project(_context.Events.AsNoTracking().Where(x => x.Id == id)).FirstAsync());
        }

        public class EventDto
        {
            public string Title { get; set; } = string.Empty;
            public string? Description { get; set; }
            public string? Location { get; set; }
            public DateTime StartsAt { get; set; }
            public DateTime? EndsAt { get; set; }
        }

        private IActionResult? Validate(EventDto dto)
        {
            var title = dto.Title?.Trim() ?? string.Empty;
            if (title.Length == 0 || title.Length > 150) return BadRequest(new { message = "Başlık 1-150 karakter olmalı." });
            if (dto.Description?.Length > 2000) return BadRequest(new { message = "Açıklama en fazla 2000 karakter olabilir." });
            if (dto.Location?.Length > 150) return BadRequest(new { message = "Yer en fazla 150 karakter olabilir." });
            if (dto.EndsAt != null && dto.EndsAt <= dto.StartsAt) return BadRequest(new { message = "Bitiş, başlangıçtan sonra olmalı." });
            if (dto.StartsAt.ToUniversalTime() > DateTime.UtcNow.AddYears(1)) return BadRequest(new { message = "Etkinlik en fazla bir yıl sonrası için açılabilir." });
            return null;
        }

        private static void Apply(ClubEvent e, EventDto dto)
        {
            e.Title = dto.Title.Trim();
            e.Description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim();
            e.Location = string.IsNullOrWhiteSpace(dto.Location) ? null : dto.Location.Trim();
            e.StartsAt = dto.StartsAt.ToUniversalTime();
            e.EndsAt = dto.EndsAt?.ToUniversalTime();
        }

        private async Task<IActionResult> Create(EventDto dto, int? channelId)
        {
            var userId = CurrentUser.IdOf(User);
            if (userId == null) return Unauthorized();
            if (Validate(dto) is { } invalid) return invalid;
            if (dto.StartsAt.ToUniversalTime() < DateTime.UtcNow.AddHours(-1)) return BadRequest(new { message = "Geçmiş bir tarihe etkinlik açılamaz." });

            var item = new ClubEvent { CreatedById = userId.Value, ChannelId = channelId };
            Apply(item, dto);
            _context.Events.Add(item);
            await _context.SaveChangesAsync();

            // Açan kişi otomatik katılımcı olur
            _context.EventAttendees.Add(new EventAttendee { EventId = item.Id, UserId = userId.Value });
            await _context.SaveChangesAsync();
            Changed(channelId);

            return Ok(await Project(_context.Events.Where(e => e.Id == item.Id)).FirstAsync());
        }

        // POST: api/etkinlik   — eski uç nokta: kanalsız kulüp etkinliği
        [HttpPost]
        [Authorize]
        public Task<IActionResult> CreateEvent(EventDto dto) => Create(dto, null);

        // POST: api/etkinlik/kanal/{channelId}   — kanala yazabilen herkes
        [HttpPost("kanal/{channelId:int}")]
        [Authorize]
        public async Task<IActionResult> CreateChannelEvent(int channelId, EventDto dto)
        {
            var r = await RightsAsync(channelId);
            if (r.Channel == null || !r.CanWrite) return Denied(r);
            return await Create(dto, channelId);
        }

        /// <summary>Açan kişi, kanalı yöneten ya da (kanalsız etkinlikte) kulüp yöneticisi</summary>
        private bool CanEdit(ClubEvent item, ObaAccess.Rights? rights) =>
            CurrentUser.IdOf(User) == item.CreatedById || (rights?.CanManage ?? _current.IsAdmin(User));

        // PUT: api/etkinlik/{id}
        [HttpPut("{id:int}")]
        [Authorize]
        public async Task<IActionResult> UpdateEvent(int id, EventDto dto)
        {
            var item = await _context.Events.FindAsync(id);
            if (item == null) return NotFound(new { message = "Etkinlik bulunamadı." });
            var rights = await RightsOfAsync(item);
            if (rights is { CanRead: false } || !CanEdit(item, rights)) return StatusCode(403, new { message = "Bu etkinliği düzenleyemezsin." });
            if (Validate(dto) is { } invalid) return invalid;

            var timeChanged = item.StartsAt != dto.StartsAt.ToUniversalTime();
            Apply(item, dto);

            // Saat değiştiyse katılımcılara haber ver
            if (timeChanged)
            {
                var attendees = await _context.EventAttendees.Where(a => a.EventId == id).Select(a => a.UserId).ToListAsync();
                foreach (var uid in attendees)
                    _notifications.Add(uid, CurrentUser.IdOf(User), $"\"{item.Title}\" etkinliğinin zamanı değişti.", LinkOf(item, rights?.Channel));
            }

            await _context.SaveChangesAsync();
            Changed(item.ChannelId);
            return Ok(await Project(_context.Events.Where(e => e.Id == id)).FirstAsync());
        }

        // DELETE: api/etkinlik/{id}
        [HttpDelete("{id:int}")]
        [Authorize]
        public async Task<IActionResult> DeleteEvent(int id)
        {
            var item = await _context.Events.FindAsync(id);
            if (item == null) return NotFound(new { message = "Etkinlik bulunamadı." });
            var rights = await RightsOfAsync(item);
            if (rights is { CanRead: false } || !CanEdit(item, rights)) return StatusCode(403, new { message = "Bu etkinliği silemezsin." });

            var attendees = await _context.EventAttendees.Where(a => a.EventId == id).Select(a => a.UserId).ToListAsync();
            if (item.StartsAt > DateTime.UtcNow)
                foreach (var uid in attendees.Where(u => u != CurrentUser.IdOf(User)))
                    _notifications.Add(uid, CurrentUser.IdOf(User), $"\"{item.Title}\" etkinliği iptal edildi.", LinkOf(item, rights?.Channel));

            _context.Events.Remove(item); // katılımcılar cascade ile silinir
            await _context.SaveChangesAsync();
            Changed(item.ChannelId);
            return Ok(new { success = true });
        }

        // POST: api/etkinlik/{id}/katil   — katılıyorum / katılmıyorum (aç-kapa)
        [HttpPost("{id:int}/katil")]
        [Authorize]
        public async Task<IActionResult> ToggleAttendance(int id)
        {
            var userId = CurrentUser.IdOf(User);
            if (userId == null) return Unauthorized();
            var item = await _context.Events.FindAsync(id);
            if (item == null) return NotFound(new { message = "Etkinlik bulunamadı." });
            var rights = await RightsOfAsync(item);
            if (rights is { CanRead: false }) return Denied(rights);

            var existing = await _context.EventAttendees.FirstOrDefaultAsync(a => a.EventId == id && a.UserId == userId);
            if (existing != null)
            {
                _context.EventAttendees.Remove(existing);
            }
            else
            {
                if ((item.EndsAt ?? item.StartsAt) < DateTime.UtcNow) return BadRequest(new { message = "Bu etkinlik bitti." });
                _context.EventAttendees.Add(new EventAttendee { EventId = id, UserId = userId.Value });
                _notifications.Add(item.CreatedById, userId, $"{CurrentUser.NameOf(User)} \"{item.Title}\" etkinliğine katılıyor.", LinkOf(item, rights?.Channel));
            }
            await _context.SaveChangesAsync();
            Changed(item.ChannelId);
            return Ok(await Project(_context.Events.Where(e => e.Id == id)).FirstAsync());
        }

        public class MoveDto
        {
            public int ChannelId { get; set; }
        }

        // POST: api/etkinlik/{id}/kanala-tasi   — kulüp yöneticisi eski (kanalsız) bir etkinliği bir etkinlik kanalına taşır
        [HttpPost("{id:int}/kanala-tasi")]
        [Authorize]
        public async Task<IActionResult> MoveToChannel(int id, MoveDto dto)
        {
            if (!_current.IsAdmin(User)) return StatusCode(403, new { message = "Etkinliği yalnızca kulüp yöneticisi taşıyabilir." });
            var item = await _context.Events.FindAsync(id);
            if (item == null) return NotFound(new { message = "Etkinlik bulunamadı." });
            if (item.ChannelId != null) return BadRequest(new { message = "Bu etkinlik zaten bir kanalda." });
            var r = await RightsAsync(dto.ChannelId);
            if (r.Channel == null || !r.CanRead) return Denied(r);

            item.ChannelId = dto.ChannelId;
            await _context.SaveChangesAsync();
            Changed(item.ChannelId);
            return Ok(await Project(_context.Events.Where(e => e.Id == id)).FirstAsync());
        }
    }
}
