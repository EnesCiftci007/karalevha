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
    /// Oba rolleri. Rolleri ve kimin hangi rolde olduğunu yalnızca oba kurucusu değiştirir; roller ve üyelerin
    /// rolleri obanın içindekilere (açık obada herkese) görünür.
    /// </summary>
    [Route("api/obaroller")]
    [ApiController]
    public class ObaRolesController(AppDbContext db, ObaAccess access, NotificationService notifications, ChannelAccessGuard guard) : ControllerBase
    {
        private const int MaxRoles = 20;
        private static readonly Regex Hex = new("^#[0-9a-fA-F]{6}$", RegexOptions.Compiled);

        private int? UserId => CurrentUser.IdOf(User);

        private static object ToDto(ObaRole r) => new { r.Id, r.Name, r.Color, r.Position, r.ManageChannels, r.ManageMessages };

        /// <summary>Okuyabilir mi: açık obada herkes, gizlide yalnızca içindekiler</summary>
        private async Task<IActionResult?> CannotSee(Oba? oba)
        {
            if (oba == null) return NotFound(new { message = "Oba bulunamadı." });
            if (oba.IsPrivate && !await access.IsInsideAsync(oba, UserId))
                return oba.IsUnlisted ? NotFound(new { message = "Oba bulunamadı." }) : UserId == null ? Unauthorized() : StatusCode(403);
            return null;
        }

        // GET: api/obaroller/{obaId}   — roller (üstten alta) ve her üyenin rolleri
        [HttpGet("{obaId:int}")]
        public async Task<IActionResult> Get(int obaId)
        {
            var oba = await db.Obalar.AsNoTracking().FirstOrDefaultAsync(o => o.Id == obaId);
            if (await CannotSee(oba) is { } denied) return denied;
            var roles = await db.ObaRoles.AsNoTracking().Where(r => r.ObaId == obaId).OrderByDescending(r => r.Position).ToListAsync();
            var assignments = await db.ObaMemberRoles.AsNoTracking().Where(a => a.ObaId == obaId)
                .Select(a => new { a.UserId, a.RoleId }).ToListAsync();
            var members = await db.ObaMembers.AsNoTracking().Where(m => m.ObaId == obaId)
                .Select(m => new { m.UserId, m.User!.Username, AvatarUrl = m.User.AvatarPath }).Take(500).ToListAsync();
            var owner = await db.Users.AsNoTracking().Where(u => u.Id == oba!.OwnerId).Select(u => new { UserId = u.Id, u.Username, AvatarUrl = u.AvatarPath }).FirstAsync();
            var people = members.Where(m => m.UserId != owner.UserId).Prepend(owner);

            return Ok(new
            {
                canManage = UserId == oba!.OwnerId,
                roles = roles.Select(ToDto),
                members = people.Select(p => new
                {
                    p.UserId, p.Username, p.AvatarUrl,
                    IsOwner = p.UserId == oba.OwnerId,
                    RoleIds = assignments.Where(a => a.UserId == p.UserId).Select(a => a.RoleId),
                }),
            });
        }

        public class RoleDto
        {
            public string Name { get; set; } = string.Empty;
            public string Color { get; set; } = "#94a3b8";
            public bool ManageChannels { get; set; }
            public bool ManageMessages { get; set; }
            /// <summary>Yalnızca düzenlerken: yeni sıra (büyük olan üstte)</summary>
            public int? Position { get; set; }
        }

        private static string? Validate(RoleDto dto)
        {
            var name = dto.Name?.Trim() ?? "";
            if (name.Length is 0 or > 30) return "Rol adı 1-30 karakter olmalı.";
            if (!Hex.IsMatch(dto.Color ?? "")) return "Renk #rrggbb biçiminde olmalı.";
            return null;
        }

        private async Task<(Oba? Oba, IActionResult? Error)> OwnedOba(int obaId)
        {
            var oba = await db.Obalar.FirstOrDefaultAsync(o => o.Id == obaId);
            if (oba == null) return (null, NotFound(new { message = "Oba bulunamadı." }));
            if (oba.OwnerId != UserId) return (null, StatusCode(403, new { message = "Rolleri yalnızca oba kurucusu düzenler." }));
            return (oba, null);
        }

        [HttpPost("{obaId:int}")]
        [Authorize]
        public async Task<IActionResult> Create(int obaId, RoleDto dto)
        {
            var (oba, error) = await OwnedOba(obaId);
            if (error != null) return error;
            if (Validate(dto) is { } invalid) return BadRequest(new { message = invalid });
            if (await db.ObaRoles.CountAsync(r => r.ObaId == obaId) >= MaxRoles) return BadRequest(new { message = $"Bir obada en fazla {MaxRoles} rol olabilir." });
            if (await db.ObaRoles.AnyAsync(r => r.ObaId == obaId && r.Name == dto.Name.Trim())) return BadRequest(new { message = "Bu adda bir rol zaten var." });

            var top = await db.ObaRoles.Where(r => r.ObaId == obaId).MaxAsync(r => (int?)r.Position) ?? 0;
            var role = new ObaRole
            {
                ObaId = oba!.Id, Name = dto.Name.Trim(), Color = dto.Color.ToLowerInvariant(), Position = top + 1,
                ManageChannels = dto.ManageChannels, ManageMessages = dto.ManageMessages,
            };
            db.ObaRoles.Add(role);
            await db.SaveChangesAsync();
            return Ok(ToDto(role));
        }

        [HttpPut("rol/{roleId:int}")]
        [Authorize]
        public async Task<IActionResult> Update(int roleId, RoleDto dto)
        {
            var role = await db.ObaRoles.FirstOrDefaultAsync(r => r.Id == roleId);
            if (role == null) return NotFound(new { message = "Rol bulunamadı." });
            var (_, error) = await OwnedOba(role.ObaId);
            if (error != null) return error;
            if (Validate(dto) is { } invalid) return BadRequest(new { message = invalid });
            if (await db.ObaRoles.AnyAsync(r => r.ObaId == role.ObaId && r.Id != roleId && r.Name == dto.Name.Trim())) return BadRequest(new { message = "Bu adda bir rol zaten var." });

            role.Name = dto.Name.Trim();
            role.Color = dto.Color.ToLowerInvariant();
            role.ManageChannels = dto.ManageChannels;
            role.ManageMessages = dto.ManageMessages;
            if (dto.Position is { } position && position != role.Position)
            {
                // Yer değiştirme: hedef sıradaki rolle takas
                var other = await db.ObaRoles.FirstOrDefaultAsync(r => r.ObaId == role.ObaId && r.Position == position);
                if (other != null) other.Position = role.Position;
                role.Position = position;
            }
            await db.SaveChangesAsync();
            return Ok(ToDto(role));
        }

        [HttpDelete("rol/{roleId:int}")]
        [Authorize]
        public async Task<IActionResult> Delete(int roleId)
        {
            var role = await db.ObaRoles.FirstOrDefaultAsync(r => r.Id == roleId);
            if (role == null) return NotFound(new { message = "Rol bulunamadı." });
            var (_, error) = await OwnedOba(role.ObaId);
            if (error != null) return error;
            db.ObaRoles.Remove(role); // atamalar ve kanal kuralları veritabanında kendiliğinden silinir
            await db.SaveChangesAsync();
            await guard.RecheckObaAsync(role.ObaId);
            return Ok(new { success = true });
        }

        public class MemberRolesDto
        {
            public List<int> RoleIds { get; set; } = new();
        }

        // PUT: api/obaroller/{obaId}/uye/{userId}   — üyenin rolleri (verilen liste olur)
        [HttpPut("{obaId:int}/uye/{userId:int}")]
        [Authorize]
        public async Task<IActionResult> SetMemberRoles(int obaId, int userId, MemberRolesDto dto)
        {
            var (oba, error) = await OwnedOba(obaId);
            if (error != null) return error;
            if (userId != oba!.OwnerId && !await db.ObaMembers.AnyAsync(m => m.ObaId == obaId && m.UserId == userId))
                return BadRequest(new { message = "Kişi bu obanın üyesi değil." });

            var wanted = (dto.RoleIds ?? new()).Distinct().ToList();
            var valid = await db.ObaRoles.Where(r => r.ObaId == obaId && wanted.Contains(r.Id)).Select(r => new { r.Id, r.Name }).ToListAsync();
            if (valid.Count != wanted.Count) return BadRequest(new { message = "Rollerden biri bu obaya ait değil." });

            var current = await db.ObaMemberRoles.Where(a => a.ObaId == obaId && a.UserId == userId).ToListAsync();
            db.ObaMemberRoles.RemoveRange(current.Where(a => !wanted.Contains(a.RoleId)));
            var added = valid.Where(r => current.All(a => a.RoleId != r.Id)).ToList();
            foreach (var r in added) db.ObaMemberRoles.Add(new ObaMemberRole { ObaId = obaId, UserId = userId, RoleId = r.Id });
            if (added.Count > 0)
                notifications.Add(userId, UserId, $"{oba.Name} obasında sana rol verildi: {string.Join(", ", added.Select(r => r.Name))}", $"/e-oba/{obaId}");
            await db.SaveChangesAsync();
            await guard.RecheckObaAsync(obaId); // rolle gizlenen kanalı dinliyorsa çıkar
            return Ok(new { roleIds = wanted });
        }
    }
}
