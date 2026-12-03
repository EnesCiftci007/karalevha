using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Karalevha.API.Data;
using Karalevha.API.Models;
using Karalevha.API.DTOs;
using Karalevha.API.Services;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;

namespace Karalevha.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ObalarController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ObaFileStorage _storage;
        private readonly ChannelAccessGuard _guard;
        private readonly CurrentUser _current;

        public ObalarController(AppDbContext context, ObaFileStorage storage, ChannelAccessGuard guard, CurrentUser current)
        {
            _guard = guard;
            _context = context;
            _storage = storage;
            _current = current;
        }

        // GET: api/obalar
        [HttpGet]
        public async Task<IActionResult> GetObalar()
        {
            var me = CurrentUser.IdOf(User);
            // Son etkinliğe göre sıralı: en son yazışılan oba üstte. Gizli obalarda yalnızca zaman ve sayı
            // döner, mesaj içeriği değil.
            var obalar = await _context.Obalar
                .AsNoTracking()
                // Listede görünmeyen obalar yalnızca kurucusuna ve üyelerine listelenir
                .Where(o => !o.IsUnlisted || (me != null && (o.OwnerId == me || _context.ObaMembers.Any(m => m.ObaId == o.Id && m.UserId == me))))
                .Select(o => new
                {
                    o.Id,
                    o.Name,
                    o.Description,
                    o.AvatarSeed,
                    o.Color,
                    o.ImagePath,
                    o.BannerPath,
                    o.MemberCount,
                    o.IsPrivate,
                    o.IsUnlisted,
                    o.CreatedAt,
                    Owner = o.Owner!.Username,
                    IsMember = me != null && (o.OwnerId == me || _context.ObaMembers.Any(m => m.ObaId == o.Id && m.UserId == me)),
                    MessageCount = _context.ObaMessages.Count(m => m.Channel!.ObaId == o.Id),
                    LastMessageAt = _context.ObaMessages.Where(m => m.Channel!.ObaId == o.Id).Max(m => (DateTime?)m.CreatedAt)
                })
                .OrderByDescending(o => o.LastMessageAt ?? o.CreatedAt)
                .ToListAsync();

            return Ok(obalar);
        }


        // POST: api/obalar
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> CreateOba(CreateObaDto dto)
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier);
            if (userIdClaim == null) return Unauthorized();

            var userId = int.Parse(userIdClaim.Value);

            // İsme göre unique avatar seed oluştur
            string seed = dto.Name.Replace(" ", "").ToLower();

            var oba = new Oba
            {
                Name = dto.Name,
                Description = dto.Description,
                Color = dto.Color,
                AvatarSeed = seed,
                OwnerId = userId, IsPrivate = dto.IsPrivate || dto.IsUnlisted,
                IsUnlisted = dto.IsUnlisted,
                // Görünmeyen obanın davet bağlantısı baştan hazır; şifresi yoktur
                InviteCode = dto.IsUnlisted ? NewInviteCode() : null,
                // Katılım şifresi düz metin değil, BCrypt özeti olarak saklanır
                JoinPassword = dto.IsPrivate && !dto.IsUnlisted && !string.IsNullOrWhiteSpace(dto.JoinPassword)
                    ? BCrypt.Net.BCrypt.HashPassword(dto.JoinPassword.Trim())
                    : null,
                CreatedAt = DateTime.UtcNow
            };

            _context.Obalar.Add(oba);
            await _context.SaveChangesAsync(); // get Oba Id

            var defaultChannels = new List<ObaChannel> {
                new ObaChannel { Name = "genel", Type = "text", Category = "BİLGİ", ObaId = oba.Id },
                new ObaChannel { Name = "kurallar", Type = "text", Category = "BİLGİ", ObaId = oba.Id },
                new ObaChannel { Name = "sohbet", Type = "text", Category = "METİN KANALLARI", ObaId = oba.Id },
                new ObaChannel { Name = "projeler", Type = "text", Category = "METİN KANALLARI", ObaId = oba.Id }
            };
            _context.ObaChannels.AddRange(defaultChannels);
            await _context.SaveChangesAsync();

            var username = User.FindFirst(ClaimTypes.Name)?.Value ?? "Bilinmeyen";

            return CreatedAtAction(nameof(GetObalar), new { id = oba.Id }, new
            {
                oba.Id,
                oba.Name,
                oba.Description,
                oba.AvatarSeed,
                oba.Color,
                oba.MemberCount, oba.IsPrivate, oba.IsUnlisted,
                Owner = username
            });
        }

        private static string NewInviteCode() =>
            Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16))
                .Replace('+', '-').Replace('/', '_').TrimEnd('=');

        // GET: api/obalar/{id}/davet   — kurucu: davet bağlantısının kodu (yoksa oluşturulur)
        [HttpGet("{id:int}/davet")]
        [Authorize]
        public async Task<IActionResult> GetInvite(int id)
        {
            var oba = await _context.Obalar.FindAsync(id);
            if (oba == null) return NotFound(new { message = "Oba bulunamadı" });
            if (CurrentUser.IdOf(User) != oba.OwnerId) return StatusCode(403, new { message = "Davet bağlantısını yalnızca kurucu görür." });
            if (oba.InviteCode == null)
            {
                oba.InviteCode = NewInviteCode();
                await _context.SaveChangesAsync();
            }
            return Ok(new { code = oba.InviteCode });
        }

        // POST: api/obalar/{id}/davet/yenile   — kurucu: yeni kod, eski bağlantı geçersiz
        [HttpPost("{id:int}/davet/yenile")]
        [Authorize]
        public async Task<IActionResult> RenewInvite(int id)
        {
            var oba = await _context.Obalar.FindAsync(id);
            if (oba == null) return NotFound(new { message = "Oba bulunamadı" });
            if (CurrentUser.IdOf(User) != oba.OwnerId) return StatusCode(403, new { message = "Davet bağlantısını yalnızca kurucu yeniler." });
            oba.InviteCode = NewInviteCode();
            await _context.SaveChangesAsync();
            return Ok(new { code = oba.InviteCode });
        }

        // GET: api/obalar/davet/{code}   — davet önizlemesi (giriş yapmadan da)
        [HttpGet("davet/{code}")]
        [EnableRateLimiting("JoinLimiter")]
        public async Task<IActionResult> InvitePreview(string code)
        {
            var me = CurrentUser.IdOf(User);
            var oba = await _context.Obalar.AsNoTracking().Where(o => o.InviteCode == code)
                .Select(o => new
                {
                    o.Id, o.Name, o.Description, o.MemberCount, o.IsUnlisted,
                    Owner = o.Owner!.Username,
                    IsMember = me != null && (o.OwnerId == me || _context.ObaMembers.Any(m => m.ObaId == o.Id && m.UserId == me)),
                })
                .FirstOrDefaultAsync();
            return oba == null ? NotFound(new { message = "Bu davet bağlantısı geçersiz ya da yenilenmiş." }) : Ok(oba);
        }

        // POST: api/obalar/davet/{code}/katil   — davetle katıl (şifre gerekmez)
        [HttpPost("davet/{code}/katil")]
        [Authorize]
        [EnableRateLimiting("JoinLimiter")]
        public async Task<IActionResult> JoinByInvite(string code)
        {
            var userId = CurrentUser.IdOf(User)!.Value;
            var oba = await _context.Obalar.FirstOrDefaultAsync(o => o.InviteCode == code);
            if (oba == null) return NotFound(new { message = "Bu davet bağlantısı geçersiz ya da yenilenmiş." });

            if (oba.OwnerId != userId && !await _context.ObaMembers.AnyAsync(m => m.ObaId == oba.Id && m.UserId == userId))
            {
                _context.ObaMembers.Add(new ObaMember { ObaId = oba.Id, UserId = userId, Role = "member" });
                oba.MemberCount += 1;
                await _context.SaveChangesAsync();
            }
            return Ok(new { id = oba.Id });
        }

        public class JoinObaDto {
            public string? Password { get; set; }
        }

        // POST: api/obalar/{id}/join
        [HttpPost("{id}/join")]
        [Authorize]
        [EnableRateLimiting("JoinLimiter")] // şifre denemesini kişi başına dakikada 5 ile sınırla
        public async Task<IActionResult> JoinOba(int id, [FromBody] JoinObaDto dto)
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier);
            if (userIdClaim == null) return Unauthorized();
            var userId = int.Parse(userIdClaim.Value);

            var oba = await _context.Obalar.FindAsync(id);
            if (oba == null) return NotFound(new { message = "Oba bulunamadı." });
            if (oba.OwnerId == userId) return Ok(new { success = true });

            var existingMember = await _context.ObaMembers.FirstOrDefaultAsync(m => m.ObaId == id && m.UserId == userId);
            if (existingMember != null) return Ok(new { success = true });

            if (oba.IsUnlisted) {
                return StatusCode(403, new { message = "Bu obaya yalnızca davet bağlantısıyla katılınır." });
            }
            if (oba.IsPrivate) {
                if (string.IsNullOrEmpty(oba.JoinPassword) || !CheckJoinPassword(oba, dto.Password?.Trim() ?? string.Empty)) {
                    return BadRequest(new { message = "Şifre yanlış." });
                }
            }

            var member = new ObaMember {
                ObaId = id,
                UserId = userId,
                Role = "member"
            };
            _context.ObaMembers.Add(member);

            oba.MemberCount += 1;

            await _context.SaveChangesAsync();
            return Ok(new { success = true });
        }

        /// <summary>
        /// Şifreyi doğrular. Bu sürümden önce kurulan obaların şifresi düz metin duruyordu;
        /// doğru girildiği ilk seferde BCrypt özetine çevrilir.
        /// </summary>
        private static bool CheckJoinPassword(Oba oba, string password)
        {
            var stored = oba.JoinPassword!;
            if (stored.StartsWith("$2"))
                return BCrypt.Net.BCrypt.Verify(password, stored);

            var ok = System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(stored), System.Text.Encoding.UTF8.GetBytes(password));
            if (ok) oba.JoinPassword = BCrypt.Net.BCrypt.HashPassword(password);
            return ok;
        }

        // POST: api/obalar/{id}/leave
        // Üye obadan ayrılır; gizli kanallardaki yeri de silinir. Kurucu ayrılamaz (obayı silebilir).
        [HttpPost("{id:int}/leave")]
        [Authorize]
        public async Task<IActionResult> LeaveOba(int id)
        {
            var userId = CurrentUser.IdOf(User)!.Value;
            var oba = await _context.Obalar.FindAsync(id);
            if (oba == null) return NotFound(new { message = "Oba bulunamadı." });
            if (oba.OwnerId == userId) return BadRequest(new { message = "Kurucu obadan ayrılamaz; obayı kapatmak için silebilirsin." });

            var removed = await _context.ObaMembers.Where(m => m.ObaId == id && m.UserId == userId).ExecuteDeleteAsync();
            if (removed > 0)
            {
                await _context.ObaChannelMembers.Where(m => m.UserId == userId && m.Channel!.ObaId == id).ExecuteDeleteAsync();
                await _context.ObaMemberRoles.Where(a => a.UserId == userId && a.ObaId == id).ExecuteDeleteAsync();
                await _context.Obalar.Where(o => o.Id == id && o.MemberCount > 1)
                    .ExecuteUpdateAsync(s => s.SetProperty(o => o.MemberCount, o => o.MemberCount - 1));
                // Ayrılanın açık bağlantısı gizli oba/kanal mesajlarını almaya devam etmesin
                await _guard.RecheckObaAsync(id);
            }
            return Ok(new { success = true });
        }

        public class UpdateObaDto {
            public string Name { get; set; } = string.Empty;
            public string? Description { get; set; }
        }

        // PUT: api/obalar/{id}  (yalnızca kurucu)
        [HttpPut("{id:int}")]
        [Authorize]
        public async Task<IActionResult> UpdateOba(int id, UpdateObaDto dto)
        {
            var oba = await _context.Obalar.Include(o => o.Owner).FirstOrDefaultAsync(o => o.Id == id);
            if (oba == null) return NotFound(new { message = "Oba bulunamadı" });
            if (CurrentUser.IdOf(User) != oba.OwnerId) return StatusCode(403, new { message = "Obayı yalnızca kurucusu düzenleyebilir." });

            var name = dto.Name?.Trim() ?? string.Empty;
            if (name.Length == 0 || name.Length > 100) return BadRequest(new { message = "Oba adı 1-100 karakter olmalı." });
            var description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim();
            if (description?.Length > 500) return BadRequest(new { message = "Açıklama en fazla 500 karakter olabilir." });

            oba.Name = name;
            oba.Description = description;
            await _context.SaveChangesAsync();
            return Ok(new { oba.Id, oba.Name, oba.Description, oba.AvatarSeed, oba.Color, oba.ImagePath, oba.BannerPath, oba.MemberCount, oba.IsPrivate, oba.IsUnlisted, Owner = oba.Owner!.Username });
        }

        private const long MaxObaImageSize = 5 * 1024 * 1024;

        // POST: api/obalar/{id}/gorsel?tur=resim|kapak   (multipart: image) — kurucu; JPG, PNG ya da WebP, en fazla 5 MB
        [HttpPost("{id:int}/gorsel")]
        [Authorize]
        [EnableRateLimiting("UploadLimiter")]
        [RequestSizeLimit(MaxObaImageSize + 100_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxObaImageSize + 100_000)]
        public async Task<IActionResult> UploadImage(int id, [FromQuery] string tur, IFormFile? image, [FromServices] IFileStore store)
        {
            if (tur is not ("resim" or "kapak")) return BadRequest(new { message = "Tür resim ya da kapak olmalı." });
            var oba = await _context.Obalar.FindAsync(id);
            if (oba == null) return NotFound(new { message = "Oba bulunamadı" });
            if (CurrentUser.IdOf(User) != oba.OwnerId) return StatusCode(403, new { message = "Oba görsellerini yalnızca kurucu değiştirir." });
            if (image == null || image.Length == 0) return BadRequest(new { message = "Bir görsel seç." });
            if (image.Length > MaxObaImageSize) return BadRequest(new { message = "Görsel en fazla 5 MB olabilir." });
            if (await ImageFiles.DetectAsync(image) is not { } kind) return BadRequest(new { message = "Görsel JPG, PNG ya da WebP olmalı." });

            var name = $"{Guid.NewGuid():N}{kind.Ext}";
            await using (var stream = image.OpenReadStream())
                await store.SaveAsync($"uploads/obalar/{name}", stream, kind.ContentType);
            var path = $"/uploads/obalar/{name}";
            var old = tur == "resim" ? oba.ImagePath : oba.BannerPath;
            if (tur == "resim") oba.ImagePath = path; else oba.BannerPath = path;
            await _context.SaveChangesAsync();
            await UploadFiles.DeleteAsync(store, new[] { old });
            return Ok(new { oba.ImagePath, oba.BannerPath });
        }

        // DELETE: api/obalar/{id}/gorsel?tur=resim|kapak   — kurucu
        [HttpDelete("{id:int}/gorsel")]
        [Authorize]
        public async Task<IActionResult> DeleteImage(int id, [FromQuery] string tur, [FromServices] IFileStore store)
        {
            if (tur is not ("resim" or "kapak")) return BadRequest(new { message = "Tür resim ya da kapak olmalı." });
            var oba = await _context.Obalar.FindAsync(id);
            if (oba == null) return NotFound(new { message = "Oba bulunamadı" });
            if (CurrentUser.IdOf(User) != oba.OwnerId) return StatusCode(403, new { message = "Oba görsellerini yalnızca kurucu değiştirir." });
            var old = tur == "resim" ? oba.ImagePath : oba.BannerPath;
            if (tur == "resim") oba.ImagePath = null; else oba.BannerPath = null;
            await _context.SaveChangesAsync();
            await UploadFiles.DeleteAsync(store, new[] { old });
            return Ok(new { oba.ImagePath, oba.BannerPath });
        }

        public class InviteUserDto
        {
            public string Username { get; set; } = string.Empty;
        }

        // POST: api/obalar/{id}/davet-et   — kurucu: kullanıcı adıyla davet; kişiye davet bağlantısıyla bildirim gider
        [HttpPost("{id:int}/davet-et")]
        [Authorize]
        [EnableRateLimiting("JoinLimiter")]
        public async Task<IActionResult> InviteUser(int id, InviteUserDto dto, [FromServices] NotificationService notifications)
        {
            var me = CurrentUser.IdOf(User)!.Value;
            var oba = await _context.Obalar.FindAsync(id);
            if (oba == null) return NotFound(new { message = "Oba bulunamadı" });
            if (me != oba.OwnerId) return StatusCode(403, new { message = "Kullanıcı adıyla davet etmeyi yalnızca kurucu yapar." });

            var normal = (dto.Username ?? string.Empty).Trim().TrimStart('@').ToLowerInvariant();
            var target = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.NormalizedUsername == normal);
            if (target == null) return NotFound(new { message = "Bu kullanıcı adıyla kimse yok." });
            if (target.Id == me || await _context.ObaMembers.AnyAsync(m => m.ObaId == id && m.UserId == target.Id))
                return BadRequest(new { message = $"{target.Username} zaten bu obada." });

            if (oba.InviteCode == null) oba.InviteCode = NewInviteCode();
            var link = $"/e-oba/davet/{oba.InviteCode}";
            // Aynı kişiye günde bir davet: bildirimleri doldurmasın
            var since = DateTime.UtcNow.AddDays(-1);
            if (!await _context.Notifications.AnyAsync(n => n.UserId == target.Id && n.Link == link && n.CreatedAt > since))
                notifications.Add(target.Id, me, $"{CurrentUser.NameOf(User)} seni {oba.Name} obasına davet etti.", link);
            await _context.SaveChangesAsync();
            return Ok(new { message = $"{target.Username} davet edildi." });
        }

        // DELETE: api/obalar/{id}
        [HttpDelete("{id}")]
        [Authorize]
        public async Task<IActionResult> DeleteOba(int id)
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier);
            if (userIdClaim == null) return Unauthorized();
            var userId = int.Parse(userIdClaim.Value);

            var oba = await _context.Obalar
                .Include(o => o.Owner) // Include it if we need it
                .FirstOrDefaultAsync(o => o.Id == id);

            if (oba == null) return NotFound(new { message = "Oba bulunamadı." });

            // OwnerCheck based on OwnerId, fallback to ObaMembers for admins later
            if (oba.OwnerId != userId && !_current.IsAdmin(User)) {
                var member = await _context.ObaMembers.FirstOrDefaultAsync(m => m.ObaId == id && m.UserId == userId);
                if (member == null || member.Role != "admin") {
                    return StatusCode(403, new { message = "Bu obayı silme yetkiniz yok." });
                }
            }

            // Remove all related members and channels and messages manually if Cascade isn't working
            var members = await _context.ObaMembers.Where(m => m.ObaId == id).ToListAsync();
            _context.ObaMembers.RemoveRange(members);

            var storedFiles = new List<string>();
            var channels = await _context.ObaChannels.Where(c => c.ObaId == id).ToListAsync();
            var channelIds = channels.Select(c => c.Id).ToList();
            foreach(var channel in channels) {
                var messages = await _context.ObaMessages.Where(m => m.ChannelId == channel.Id).ToListAsync();
                storedFiles.AddRange(messages.Where(m => m.FileStoredName != null).Select(m => m.FileStoredName!));
                _context.ObaMessages.RemoveRange(messages);
            }
            _context.ObaChannels.RemoveRange(channels);

            _context.Obalar.Remove(oba);
            await _context.SaveChangesAsync();

            // Kayıtlar silindikten sonra paylaşılan dosyaları ve oba görsellerini de temizle
            foreach (var stored in storedFiles) await _storage.DeleteAsync(stored);
            await UploadFiles.DeleteAsync(HttpContext.RequestServices.GetRequiredService<IFileStore>(), new[] { oba.ImagePath, oba.BannerPath });
            await _guard.RecheckChannelsAsync(channelIds); // oba yok: kanallarını dinleyen herkes çıkar

            return Ok(new { success = true });
        }
    }
}
