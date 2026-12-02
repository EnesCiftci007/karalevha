using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using Karalevha.API.Hubs;
using Karalevha.API.Data;
using Karalevha.API.Models;
using Karalevha.API.Services;
using System.Security.Claims;

namespace Karalevha.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ObaMessagesController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly HubRelay _relay;
        private readonly ObaFileStorage _storage;
        private readonly CurrentUser _current;
        private readonly NotificationService _notifications;
        private readonly ObaAccess _access;
        private readonly ILogger<ObaMessagesController> _logger;

        public ObaMessagesController(AppDbContext context, HubRelay relay, ObaFileStorage storage, CurrentUser current, NotificationService notifications, ObaAccess access, ILogger<ObaMessagesController> logger)
        {
            _context = context;
            _relay = relay;
            _storage = storage;
            _current = current;
            _notifications = notifications;
            _access = access;
            _logger = logger;
        }

        /// <summary>Mesajda @adı geçen ve kanalı okuyabilen kişilere bildirim ekler (SaveChanges çağıranda).</summary>
        private async Task NotifyMentions(ObaChannel channel, string content, int authorId)
        {
            if (string.IsNullOrEmpty(content) || !content.Contains('@')) return;
            var ids = await SocialController.MentionedUserIds(_context, content);
            if (ids.Count == 0) return;
            var oba = channel.Oba!;
            if (channel.IsPrivate)
            {
                var readers = await _access.PrivateChannelReadersAsync(channel);
                ids = ids.Where(readers.Contains).ToList();
            }
            else if (oba.IsPrivate)
            {
                var members = await _context.ObaMembers.Where(m => m.ObaId == oba.Id).Select(m => m.UserId).ToListAsync();
                ids = ids.Where(id => id == oba.OwnerId || members.Contains(id)).ToList();
            }
            var author = CurrentUser.NameOf(User);
            foreach (var id in ids)
                _notifications.Add(id, authorId, $"{author}, {oba.Name} obasında #{channel.Name} kanalında senden bahsetti.", $"/e-oba/{oba.Id}");
        }

        // DELETE: api/obamessages/message/{messageId}
        // Mesajı yazan, obanın kurucusu ya da kulüp yöneticisi silebilir.
        [HttpDelete("message/{messageId:int}")]
        [Authorize]
        public async Task<IActionResult> DeleteMessage(int messageId)
        {
            var message = await _context.ObaMessages
                .Include(m => m.Channel!).ThenInclude(c => c.Oba)
                .FirstOrDefaultAsync(m => m.Id == messageId);
            if (message == null) return NotFound(new { message = "Mesaj bulunamadı." });

            var userId = CurrentUser.IdOf(User);
            var allowed = userId == message.UserId || userId == message.Channel?.Oba?.OwnerId || _current.IsAdmin(User)
                || (message.Channel?.Oba != null && (await _access.PermsAsync(message.Channel.Oba, userId)).ManageMessages
                    && (await _access.ChannelAsync(message.Channel, userId)).CanRead);
            if (!allowed) return StatusCode(403, new { message = "Bu mesajı silemezsin." });

            var stored = message.FileStoredName;
            var channelId = message.ChannelId;
            _context.ObaMessages.Remove(message);
            await _context.SaveChangesAsync();
            await _storage.DeleteAsync(stored);

            _ = _relay.ToChannelAsync(channelId, "MessageDeleted", messageId)
                .ContinueWith(t => _logger.LogWarning(t.Exception, "Mesaj silme olayı yayınlanamadı"), TaskContinuationOptions.OnlyOnFaulted);
            return Ok(new { success = true });
        }

        private int? CurrentUserId =>
            int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

        private record ChannelAccess(ObaChannel? Channel, bool CanRead, bool CanWrite);

        /// <summary>Kurallar ObaAccess içinde: açık/gizli oba ve gizli kanal.</summary>
        private async Task<ChannelAccess> ResolveAccess(int channelId)
        {
            var channel = await _context.ObaChannels
                .Include(c => c.Oba)
                .FirstOrDefaultAsync(c => c.Id == channelId);
            if (channel?.Oba == null) return new ChannelAccess(null, false, false);

            var (canRead, canWrite) = await _access.ChannelAsync(channel, CurrentUserId);
            return new ChannelAccess(channel, canRead, canWrite);
        }

        private static object ToDto(ObaMessage m, int userId, string username, string? avatarUrl = null, object? role = null) => new
        {
            m.Id,
            // İstemci canlı mesajı yalnızca açık kanala ekler (başka kanalın mesajı karışmasın)
            m.ChannelId,
            m.Content,
            m.CreatedAt,
            User = new { Id = userId, Username = username, AvatarUrl = avatarUrl, Role = role },
            File = m.FileStoredName == null ? null : new
            {
                Name = m.FileName,
                Size = m.FileSize,
                ContentType = m.FileContentType
            }
        };

        // GET: api/obamessages/{channelId}?beforeId=&take=50   (son 50 mesaj; beforeId ile daha eskileri)
        [HttpGet("{channelId:int}")]
        public async Task<IActionResult> GetMessages(int channelId, [FromQuery] int? beforeId = null, [FromQuery] int take = 50)
        {
            var access = await ResolveAccess(channelId);
            if (access.Channel == null) return NotFound(new { message = "Kanal bulunamadı" });
            if (!access.CanRead) return CurrentUserId == null ? Unauthorized() : StatusCode(403);

            var limit = Math.Clamp(take, 1, 200);
            var obaId = access.Channel.ObaId;
            var query = _context.ObaMessages
                .AsNoTracking()
                .Where(m => m.ChannelId == channelId);
            if (beforeId.HasValue)
                query = query.Where(m => m.Id < beforeId.Value);

            var rows = await query
                .OrderByDescending(m => m.Id)
                .Take(limit)
                .Select(m => new
                {
                    m.Id,
                    m.ChannelId,
                    m.Content,
                    m.CreatedAt,
                    User = new
                    {
                        Id = m.UserId,
                        Username = m.User != null ? m.User.Username : "Bilinmeyen",
                        AvatarUrl = m.User != null ? m.User.AvatarPath : null,
                        // Obadaki en üst rolü (sohbette adın yanında renkli etiket)
                        Role = _context.ObaMemberRoles.Where(a => a.ObaId == obaId && a.UserId == m.UserId)
                            .OrderByDescending(a => a.Role!.Position).Select(a => new { a.Role!.Name, a.Role.Color }).FirstOrDefault(),
                    },
                    File = m.FileStoredName == null ? null : new
                    {
                        Name = m.FileName,
                        Size = m.FileSize,
                        ContentType = m.FileContentType
                    }
                })
                .ToListAsync();

            rows.Reverse();
            return Ok(rows);
        }

        public class CreateMessageDto {
            public string Content { get; set; } = string.Empty;
        }

        // POST: api/obamessages/{channelId}
        [HttpPost("{channelId:int}")]
        [Authorize]
        public async Task<IActionResult> SendMessage(int channelId, [FromBody] CreateMessageDto dto)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized();

            var access = await ResolveAccess(channelId);
            if (access.Channel == null) return NotFound(new { message = "Kanal bulunamadı" });
            if (access.Channel.Type != ObaChannelTypes.Text) return BadRequest(new { message = "Bu kanal sohbet kanalı değil." });
            if (!access.CanWrite) return StatusCode(403, new { message = "Bu obaya mesaj gönderme yetkiniz yok." });

            var content = dto.Content?.Trim() ?? string.Empty;
            if (content.Length == 0) return BadRequest(new { message = "Mesaj boş olamaz." });
            if (content.Length > 2000) return BadRequest(new { message = "Mesaj en fazla 2000 karakter olabilir." });

            // Slowmode Check (3 seconds)
            var lastMessage = await _context.ObaMessages
                .Where(m => m.UserId == userId && m.ChannelId == channelId)
                .OrderByDescending(m => m.CreatedAt)
                .FirstOrDefaultAsync();

            if (lastMessage != null && (DateTime.UtcNow - lastMessage.CreatedAt).TotalSeconds < 3)
            {
                return StatusCode(StatusCodes.Status429TooManyRequests, new { message = "Yavaş mod: ard arda mesaj göndermeden önce birkaç saniye bekle." });
            }

            var message = new ObaMessage
            {
                Content = content,
                ChannelId = channelId,
                UserId = userId.Value,
                CreatedAt = DateTime.UtcNow
            };

            _context.ObaMessages.Add(message);
            await NotifyMentions(access.Channel, content, userId.Value);
            await _context.SaveChangesAsync();

            return Ok(await Broadcast(message, userId.Value));
        }

        // POST: api/obamessages/{channelId}/file  (multipart: file + opsiyonel content)
        [HttpPost("{channelId:int}/file")]
        [Authorize]
        [EnableRateLimiting("ChatFileLimiter")]
        [RequestSizeLimit(ObaFileStorage.MaxFileSize + 1024 * 1024)]
        [RequestFormLimits(MultipartBodyLengthLimit = ObaFileStorage.MaxFileSize + 1024 * 1024)]
        public async Task<IActionResult> SendFile(int channelId, IFormFile? file, [FromForm] string? content)
        {
            var userId = CurrentUserId;
            if (userId == null) return Unauthorized();

            if (file == null || file.Length == 0)
                return BadRequest(new { message = "Lütfen bir dosya seçin." });
            if (file.Length > ObaFileStorage.MaxFileSize)
                return BadRequest(new { message = "Dosya en fazla 25 MB olabilir." });

            var originalName = Path.GetFileName(file.FileName);
            if (originalName.Length > 255) originalName = originalName[^255..];
            if (!ObaFileStorage.IsAllowed(originalName))
                return BadRequest(new { message = "Bu dosya türü desteklenmiyor." });

            var caption = content?.Trim() ?? string.Empty;
            if (caption.Length > 2000) return BadRequest(new { message = "Mesaj en fazla 2000 karakter olabilir." });

            var access = await ResolveAccess(channelId);
            if (access.Channel == null) return NotFound(new { message = "Kanal bulunamadı" });
            if (access.Channel.Type != ObaChannelTypes.Text) return BadRequest(new { message = "Bu kanal sohbet kanalı değil." });
            if (!access.CanWrite) return StatusCode(403, new { message = "Bu obaya dosya gönderme yetkiniz yok." });

            var storedName = ObaFileStorage.NewStoredName(originalName);
            await using (var upload = file.OpenReadStream())
                await _storage.SaveAsync(storedName, upload, _storage.ContentTypeFor(originalName));

            var message = new ObaMessage
            {
                Content = caption,
                ChannelId = channelId,
                UserId = userId.Value,
                CreatedAt = DateTime.UtcNow,
                FileName = originalName,
                FileStoredName = storedName,
                FileContentType = _storage.ContentTypeFor(originalName),
                FileSize = file.Length
            };

            try
            {
                _context.ObaMessages.Add(message);
                await NotifyMentions(access.Channel, caption, userId.Value);
                await _context.SaveChangesAsync();
            }
            catch
            {
                await _storage.DeleteAsync(storedName); // DB'ye yazılamadıysa depoda çöp bırakma
                throw;
            }

            return Ok(await Broadcast(message, userId.Value));
        }

        // GET: api/obamessages/file/{messageId}
        [HttpGet("file/{messageId:int}")]
        public async Task<IActionResult> GetFile(int messageId)
        {
            var message = await _context.ObaMessages
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.Id == messageId);
            if (message?.FileStoredName == null) return NotFound();

            var access = await ResolveAccess(message.ChannelId);
            if (access.Channel == null) return NotFound();
            if (!access.CanRead) return CurrentUserId == null ? Unauthorized() : StatusCode(403);

            var stored = await _storage.OpenAsync(message.FileStoredName, HttpContext.RequestAborted);
            if (stored == null) return NotFound();

            // Tarayıcı içerik türünü tahmin etmesin ve dosyayı API kökeninde sayfa olarak açmasın;
            // önizlemeyi istemci kendi tarafında (blob) yapıyor.
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(
                stored.Content,
                message.FileContentType ?? "application/octet-stream",
                message.FileName ?? "dosya",
                enableRangeProcessing: stored.Content.CanSeek);
        }

        private async Task<object> Broadcast(ObaMessage message, int userId)
        {
            var username = User.FindFirst(ClaimTypes.Name)?.Value ?? "Bilinmeyen";
            var obaId = await _context.ObaChannels.Where(c => c.Id == message.ChannelId).Select(c => c.ObaId).FirstAsync();
            var avatar = await _context.Users.Where(u => u.Id == userId).Select(u => u.AvatarPath).FirstOrDefaultAsync();
            var role = await _context.ObaMemberRoles.Where(a => a.ObaId == obaId && a.UserId == userId)
                .OrderByDescending(a => a.Role!.Position).Select(a => new { a.Role!.Name, a.Role.Color }).FirstOrDefaultAsync();
            var dto = ToDto(message, userId, username, avatar, role);

            // Bütün API örneklerinde kanalı dinleyenlere; yanıt beklemez
            _ = _relay.ToChannelAsync(message.ChannelId, "ReceiveMessage", dto)
                .ContinueWith(t => _logger.LogWarning(t.Exception, "Mesaj canlı yayınlanamadı"), TaskContinuationOptions.OnlyOnFaulted);
            return dto;
        }
    }
}
