using Karalevha.API.Data;
using Karalevha.API.Models;
using Karalevha.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Karalevha.API.Controllers
{
    /// <summary>
    /// Özel mesajlar. Kimlik her zaman oturumdan gelir: kişi yalnızca kendi konuşmalarını görür ve yalnızca
    /// kendi adına yazar. Yeni mesaj alıcının (ve gönderenin diğer sekmelerinin) açık sayfalarına SignalR ile
    /// (NotificationHub, "OzelMesaj") anında gider; her mesaj için ayrıca bildirim kaydı açılmaz, okunmamış
    /// sayısı üst menüde görünür.
    /// </summary>
    [Route("api/mesajlar")]
    [ApiController]
    [Authorize]
    public class DirectMessagesController(AppDbContext db, HubRelay relay, ILogger<DirectMessagesController> log) : ControllerBase
    {
        public const string LiveEvent = "OzelMesaj";
        public const string ReadEvent = "OzelMesajOkundu";
        private const int MaxLength = 2000;
        private static readonly TimeSpan SlowMode = TimeSpan.FromSeconds(1);

        private int Me => CurrentUser.IdOf(User)!.Value;

        private static object ToDto(DirectMessage m) => new
        {
            m.Id, m.SenderId, m.RecipientId, m.Content, m.CreatedAt, m.ReadAt,
        };

        private Task<User?> FindUser(string username)
        {
            var normal = (username ?? string.Empty).Trim().ToLowerInvariant();
            return db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.NormalizedUsername == normal);
        }

        private void Push(int userId, string method, object payload) =>
            _ = relay.ToUserAsync(userId, method, payload)
                .ContinueWith(t => log.LogWarning(t.Exception, "Özel mesaj canlı gönderilemedi"), TaskContinuationOptions.OnlyOnFaulted);

        // GET: api/mesajlar   — konuşmalar: karşıdaki kişi, son mesaj, okunmamış sayısı; en yeni önce
        [HttpGet]
        public async Task<IActionResult> Conversations()
        {
            var me = Me;
            var mine = db.DirectMessages.Where(m => m.SenderId == me || m.RecipientId == me);
            var last = await mine
                .GroupBy(m => m.SenderId == me ? m.RecipientId : m.SenderId)
                .Select(g => new
                {
                    PartnerId = g.Key,
                    LastId = g.Max(m => m.Id),
                    Unread = g.Count(m => m.RecipientId == me && m.ReadAt == null),
                })
                .OrderByDescending(x => x.LastId)
                .Take(100)
                .ToListAsync();

            var lastIds = last.Select(x => x.LastId).ToList();
            var messages = await db.DirectMessages.AsNoTracking().Where(m => lastIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id);
            var partnerIds = last.Select(x => x.PartnerId).ToList();
            var partners = await db.Users.AsNoTracking().Where(u => partnerIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => new { u.Id, u.Username, u.AvatarSeed, AvatarUrl = u.AvatarPath });

            return Ok(last.Where(x => partners.ContainsKey(x.PartnerId)).Select(x => new
            {
                Partner = partners[x.PartnerId],
                LastMessage = ToDto(messages[x.LastId]),
                x.Unread,
            }));
        }

        // GET: api/mesajlar/okunmamis
        [HttpGet("okunmamis")]
        public async Task<IActionResult> UnreadCount()
        {
            var me = Me;
            return Ok(new { count = await db.DirectMessages.CountAsync(m => m.RecipientId == me && m.ReadAt == null) });
        }

        // GET: api/mesajlar/{username}?before={id}&limit=50   — konuşmanın son mesajları (eskiden yeniye);
        // açılınca gelen okunmamışlar okundu sayılır
        [HttpGet("{username}")]
        public async Task<IActionResult> Thread(string username, [FromQuery] int? before, [FromQuery] int limit = 50)
        {
            var me = Me;
            var partner = await FindUser(username);
            if (partner == null) return NotFound(new { message = "Kişi bulunamadı." });
            limit = Math.Clamp(limit, 1, 100);

            var query = db.DirectMessages.AsNoTracking()
                .Where(m => (m.SenderId == me && m.RecipientId == partner.Id) || (m.SenderId == partner.Id && m.RecipientId == me));
            if (before != null) query = query.Where(m => m.Id < before);
            var page = await query.OrderByDescending(m => m.Id).Take(limit + 1).ToListAsync();
            var hasOlder = page.Count > limit;
            page = page.Take(limit).OrderBy(m => m.Id).ToList();

            if (before == null)
            {
                var now = DateTime.UtcNow;
                var marked = await db.DirectMessages
                    .Where(m => m.SenderId == partner.Id && m.RecipientId == me && m.ReadAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(m => m.ReadAt, now));
                if (marked > 0)
                {
                    // Gönderen "görüldü"yü, benim diğer sekmelerim okunmamış sayısını güncellesin
                    Push(partner.Id, ReadEvent, new { by = me, at = now });
                    Push(me, ReadEvent, new { by = me, partner = partner.Id, at = now });
                }
            }

            return Ok(new
            {
                partner = new { partner.Id, partner.Username, partner.AvatarSeed, AvatarUrl = partner.AvatarPath },
                hasOlder,
                items = page.Select(ToDto),
            });
        }

        public class SendDto
        {
            public string Content { get; set; } = string.Empty;
        }

        // POST: api/mesajlar/{username}
        [HttpPost("{username}")]
        public async Task<IActionResult> Send(string username, SendDto dto)
        {
            var me = Me;
            var partner = await FindUser(username);
            if (partner == null) return NotFound(new { message = "Kişi bulunamadı." });
            if (partner.Id == me) return BadRequest(new { message = "Kendine mesaj gönderemezsin." });
            var content = dto.Content?.Trim() ?? string.Empty;
            if (content.Length == 0) return BadRequest(new { message = "Mesaj boş olamaz." });
            if (content.Length > MaxLength) return BadRequest(new { message = $"Mesaj en fazla {MaxLength} karakter olabilir." });

            var lastAt = await db.DirectMessages.Where(m => m.SenderId == me).OrderByDescending(m => m.Id).Select(m => (DateTime?)m.CreatedAt).FirstOrDefaultAsync();
            if (lastAt > DateTime.UtcNow - SlowMode)
                return StatusCode(429, new { message = "Biraz yavaş: art arda mesaj göndermeden önce bir saniye bekle." });

            var message = new DirectMessage { SenderId = me, RecipientId = partner.Id, Content = content };
            db.DirectMessages.Add(message);
            await db.SaveChangesAsync();

            var dtoOut = ToDto(message);
            var sender = new { Id = me, Username = CurrentUser.NameOf(User) };
            Push(partner.Id, LiveEvent, new { message = dtoOut, from = sender });
            Push(me, LiveEvent, new { message = dtoOut, from = sender }); // gönderenin diğer sekmeleri
            return Ok(dtoOut);
        }

        // DELETE: api/mesajlar/mesaj/{id}   — gönderen kendi mesajını, yöneticiler şikâyet edilmiş mesajı siler
        [HttpDelete("mesaj/{id:int}")]
        public async Task<IActionResult> Delete(int id, [FromServices] CurrentUser current)
        {
            var me = Me;
            var message = await db.DirectMessages.FirstOrDefaultAsync(m => m.Id == id);
            if (message == null) return NotFound(new { message = "Mesaj bulunamadı." });
            var reported = current.IsAdmin(User) && await db.Reports.AnyAsync(r => r.TargetType == "dm" && r.TargetId == id);
            if (message.SenderId != me && !reported) return NotFound(new { message = "Mesaj bulunamadı." });

            db.DirectMessages.Remove(message);
            await db.SaveChangesAsync();
            var removed = new { id, message.SenderId, message.RecipientId };
            Push(message.SenderId, "OzelMesajSilindi", removed);
            Push(message.RecipientId, "OzelMesajSilindi", removed);
            return Ok(new { success = true });
        }
    }
}
