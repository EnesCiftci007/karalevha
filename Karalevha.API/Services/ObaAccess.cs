using Karalevha.API.Data;
using Karalevha.API.Models;
using Microsoft.EntityFrameworkCore;

namespace Karalevha.API.Services
{
    /// <summary>
    /// Oba ve kanal erişim kuralları. Mesajlar, canlı sohbet (SignalR) ve kanal listesi aynı kuralı kullanır.
    ///
    /// Açık oba: herkes okur, üyeler (ve kurucu) yazar. Üyelik "Katıl" ile alınır.
    /// Gizli oba: okumak ve yazmak üyelik (ya da kuruculuk) ister.
    /// Gizli kanal: yukarıdakine ek olarak yalnızca oba kurucusu, kanalı açan kişi ve kanala eklenenler.
    /// Rol izinleri (ObaChannelRoleRule) bunun üstüne uygulanır: "goster" gizli kanalı açar, "gizle" kanalı
    /// saklar, "salt-okunur" yazmayı kapatır; rollerden biri "goster" diyorsa o kazanır. Kurucu ve kanalı açan
    /// kurallardan etkilenmez.
    /// </summary>
    public class ObaAccess
    {
        private readonly AppDbContext _context;

        public ObaAccess(AppDbContext context)
        {
            _context = context;
        }

        /// <summary>Kişi obanın kurucusu ya da üyesi mi?</summary>
        public async Task<bool> IsInsideAsync(Oba oba, int? userId) =>
            userId != null && (oba.OwnerId == userId ||
                await _context.ObaMembers.AnyAsync(m => m.ObaId == oba.Id && m.UserId == userId));

        /// <summary>Kişinin bu kanaldaki rol kurallarının modları</summary>
        private Task<List<string>> RuleModesAsync(int channelId, int userId) =>
            _context.ObaChannelRoleRules.AsNoTracking()
                .Where(r => r.ChannelId == channelId && _context.ObaMemberRoles.Any(a => a.RoleId == r.RoleId && a.UserId == userId))
                .Select(r => r.Mode).ToListAsync();

        /// <summary>Kanalı okuyabilir / yazabilir mi? Kanalın Oba'sı yüklenmiş olmalı.</summary>
        public async Task<(bool CanRead, bool CanWrite)> ChannelAsync(ObaChannel channel, int? userId)
        {
            var oba = channel.Oba ?? throw new InvalidOperationException("Kanalın obası yüklenmedi.");
            var inside = await IsInsideAsync(oba, userId);

            (bool, bool) basic;
            if (!channel.IsPrivate) basic = (inside || !oba.IsPrivate, inside);
            else if (!inside) return (false, false);
            else
            {
                var allowed = oba.OwnerId == userId || channel.CreatedById == userId ||
                    await _context.ObaChannelMembers.AnyAsync(m => m.ChannelId == channel.Id && m.UserId == userId);
                basic = (allowed, allowed);
            }

            // Rol kuralları yalnızca obanın içindekilere; kurucu ve kanalı açan etkilenmez
            if (!inside || userId == null || oba.OwnerId == userId || channel.CreatedById == userId) return basic;
            var modes = await RuleModesAsync(channel.Id, userId.Value);
            if (modes.Contains(ObaChannelRoleRule.Show)) return (true, true);
            if (modes.Contains(ObaChannelRoleRule.Hide)) return (false, false);
            if (modes.Contains(ObaChannelRoleRule.ReadOnly)) return (basic.Item1, false);
            return basic;
        }

        /// <summary>Obada kişinin görebileceği kanallar (gizli ve rolle saklanan kanallar süzülmüş).</summary>
        public IQueryable<ObaChannel> VisibleChannels(Oba oba, int? userId)
        {
            var isOwner = userId != null && oba.OwnerId == userId;
            var uid = userId ?? -1;
            var myRoles = _context.ObaMemberRoles.Where(a => a.ObaId == oba.Id && a.UserId == uid).Select(a => a.RoleId);
            return _context.ObaChannels.Where(c => c.ObaId == oba.Id && (
                isOwner || c.CreatedById == uid ||
                _context.ObaChannelRoleRules.Any(r => r.ChannelId == c.Id && r.Mode == ObaChannelRoleRule.Show && myRoles.Contains(r.RoleId)) ||
                (!_context.ObaChannelRoleRules.Any(r => r.ChannelId == c.Id && r.Mode == ObaChannelRoleRule.Hide && myRoles.Contains(r.RoleId)) &&
                    (!c.IsPrivate || _context.ObaChannelMembers.Any(m => m.ChannelId == c.Id && m.UserId == uid)))));
        }

        /// <summary>
        /// Verilen kişilerden kanalı okuyabilenler (bildirimler: bahsetme, duyuru). ChannelAsync ile aynı kural,
        /// kişi kişi değil toplu sorguyla.
        /// </summary>
        public async Task<HashSet<int>> ReadersAmongAsync(ObaChannel channel, IEnumerable<int> candidates)
        {
            var oba = channel.Oba!;
            var ids = candidates.Distinct().ToList();
            var members = (await _context.ObaMembers.Where(m => m.ObaId == oba.Id && ids.Contains(m.UserId)).Select(m => m.UserId).ToListAsync()).ToHashSet();
            if (ids.Contains(oba.OwnerId)) members.Add(oba.OwnerId);

            HashSet<int> readers;
            if (!channel.IsPrivate) readers = oba.IsPrivate ? new HashSet<int>(members) : new HashSet<int>(ids);
            else
            {
                readers = (await _context.ObaChannelMembers.Where(m => m.ChannelId == channel.Id && ids.Contains(m.UserId)).Select(m => m.UserId).ToListAsync())
                    .Where(members.Contains).ToHashSet();
                if (members.Contains(oba.OwnerId)) readers.Add(oba.OwnerId);
                if (channel.CreatedById is int creator && members.Contains(creator)) readers.Add(creator);
            }

            var rules = await _context.ObaChannelRoleRules.AsNoTracking().Where(r => r.ChannelId == channel.Id)
                .SelectMany(r => _context.ObaMemberRoles.Where(a => a.RoleId == r.RoleId && ids.Contains(a.UserId)).Select(a => new { a.UserId, r.Mode }))
                .ToListAsync();
            foreach (var group in rules.GroupBy(r => r.UserId))
            {
                var uid = group.Key;
                if (!members.Contains(uid) || uid == oba.OwnerId || uid == channel.CreatedById) continue;
                if (group.Any(r => r.Mode == ObaChannelRoleRule.Show)) readers.Add(uid);
                else if (group.Any(r => r.Mode == ObaChannelRoleRule.Hide)) readers.Remove(uid);
            }
            return readers;
        }

        /// <summary>Kanalın adını, kişilerini değiştirebilir ya da silebilir mi: oba kurucusu veya kanalı açan.</summary>
        public static bool CanManage(ObaChannel channel, int? userId) =>
            userId != null && (channel.Oba?.OwnerId == userId || channel.CreatedById == userId);

        /// <summary>Kişinin obadaki rol yetkileri (kurucu ikisine de sahip; obadan ayrılan rolünü kaybeder)</summary>
        public sealed record RolePerms(bool ManageChannels, bool ManageMessages);

        public async Task<RolePerms> PermsAsync(Oba oba, int? userId)
        {
            if (userId == null) return new RolePerms(false, false);
            if (oba.OwnerId == userId) return new RolePerms(true, true);
            var roles = await _context.ObaMemberRoles.AsNoTracking()
                .Where(a => a.ObaId == oba.Id && a.UserId == userId
                    && _context.ObaMembers.Any(m => m.ObaId == oba.Id && m.UserId == userId))
                .Select(a => new { a.Role!.ManageChannels, a.Role.ManageMessages }).ToListAsync();
            return new RolePerms(roles.Any(r => r.ManageChannels), roles.Any(r => r.ManageMessages));
        }

        /// <summary>Kanalı yönetebilir mi: kurucu, kanalı açan ya da "Kanalları yönet" rolü olan (kanalı görebiliyorsa)</summary>
        public async Task<bool> CanManageAsync(ObaChannel channel, int? userId)
        {
            if (CanManage(channel, userId)) return true;
            if (userId == null || !(await PermsAsync(channel.Oba!, userId)).ManageChannels) return false;
            return (await ChannelAsync(channel, userId)).CanRead;
        }

        /// <summary>Bir kanalda kişinin hakları: okur, yazar, yönetir (kulüp yöneticisi de yönetir). Kanal yoksa ya da
        /// türü verilen tür değilse Channel boş döner.</summary>
        public sealed record Rights(ObaChannel? Channel, bool CanRead, bool CanWrite, bool CanManage);

        public async Task<Rights> RightsAsync(int channelId, string? type, int? userId, bool isStaff)
        {
            var channel = await _context.ObaChannels.Include(c => c.Oba).FirstOrDefaultAsync(c => c.Id == channelId && (type == null || c.Type == type));
            if (channel?.Oba == null) return new Rights(null, false, false, false);
            var (read, write) = await ChannelAsync(channel, userId);
            var manage = read && (isStaff || await CanManageAsync(channel, userId));
            return new Rights(channel, read, write, manage);
        }

        /// <summary>Gizli kanalı okuyabilen kişiler: eklenenler, kurucu, açan ve "goster" rolü olanlar</summary>
        public async Task<HashSet<int>> PrivateChannelReadersAsync(ObaChannel channel)
        {
            var ids = await _context.ObaChannelMembers.Where(m => m.ChannelId == channel.Id).Select(m => m.UserId).ToListAsync();
            var set = new HashSet<int>(ids) { channel.Oba!.OwnerId };
            if (channel.CreatedById is int creator) set.Add(creator);
            var granted = await _context.ObaChannelRoleRules.Where(r => r.ChannelId == channel.Id && r.Mode == ObaChannelRoleRule.Show)
                .SelectMany(r => _context.ObaMemberRoles.Where(a => a.RoleId == r.RoleId).Select(a => a.UserId))
                .Where(u => _context.ObaMembers.Any(m => m.ObaId == channel.ObaId && m.UserId == u))
                .ToListAsync();
            set.UnionWith(granted);
            return set;
        }
    }
}
