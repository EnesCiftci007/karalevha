using Karalevha.API.Data;
using Karalevha.API.Models;
using Karalevha.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Karalevha.API.Controllers
{
    /// <summary>
    /// Sohbet dışındaki oba kanalları: duyuru, görev panosu ve tablo.
    ///
    /// Okumak kanalın okuma kuralıyla aynıdır (ObaAccess). Duyuruyu yalnızca kanalı yönetenler (oba kurucusu,
    /// kanalı açan) ve kulüp yöneticileri yazar; panoya ve tabloya kanala yazabilen herkes ekler. Tablonun
    /// sütunlarını kanalı yönetenler belirler. Her değişiklik kanalı dinleyenlere "KanalGuncellendi" ile
    /// bildirilir; istemci içeriği yeniden yükler.
    /// </summary>
    [Route("api/obapano")]
    [ApiController]
    public class ObaBoardsController(AppDbContext db, ObaAccess access, CurrentUser current, HubRelay relay,
        NotificationService notifications, ILogger<ObaBoardsController> log) : ControllerBase
    {
        public const string ChangedEvent = "KanalGuncellendi";
        private const int MaxAnnouncements = 500;
        private const int MaxCards = 500;
        private const int MaxRows = 500;
        private const int MaxColumns = 12;
        private const int MaxCell = 500;

        private int? UserId => CurrentUser.IdOf(User);

        private sealed record Access(ObaChannel? Channel, bool CanRead, bool CanWrite, bool CanManage);

        private async Task<Access> Load(int channelId, string type)
        {
            var channel = await db.ObaChannels.Include(c => c.Oba).FirstOrDefaultAsync(c => c.Id == channelId && c.Type == type);
            if (channel?.Oba == null) return new Access(null, false, false, false);
            var (read, write) = await access.ChannelAsync(channel, UserId);
            var manage = read && (current.IsAdmin(User) || await access.CanManageAsync(channel, UserId));
            return new Access(channel, read, write, manage);
        }

        private IActionResult Denied(Access a) =>
            a.Channel == null ? NotFound(new { message = "Kanal bulunamadı." })
            : !a.CanRead ? (UserId == null ? Unauthorized() : StatusCode(403, new { message = "Bu kanalı göremezsin." }))
            : StatusCode(403, new { message = "Bu kanalda bunu yapma yetkin yok." });

        /// <summary>Kanalı dinleyenler içeriği yeniden yüklesin (bütün API örneklerinde)</summary>
        private void Changed(ObaChannel channel) =>
            _ = relay.ToChannelAsync(channel.Id, ChangedEvent, new { channelId = channel.Id, type = channel.Type })
                .ContinueWith(t => log.LogWarning(t.Exception, "Kanal değişikliği yayınlanamadı"), TaskContinuationOptions.OnlyOnFaulted);

        private static string? Clean(string? text, int max, out string? error, string field, bool required = true)
        {
            error = null;
            var t = text?.Trim() ?? string.Empty;
            if (t.Length == 0)
            {
                if (required) error = $"{field} boş olamaz.";
                return null;
            }
            if (t.Length > max) { error = $"{field} en fazla {max} karakter olabilir."; return null; }
            return t;
        }

        // ---------------------------------------------------------------- Duyurular

        public class AnnouncementDto
        {
            public string Title { get; set; } = string.Empty;
            public string Content { get; set; } = string.Empty;
            public bool IsPinned { get; set; }
        }

        private static object ToDto(ObaAnnouncement a) => new
        {
            a.Id, a.Title, a.Content, a.IsPinned, a.CreatedAt, a.UpdatedAt,
            Author = a.User == null ? null : new { a.User.Id, a.User.Username, a.User.AvatarSeed, AvatarUrl = a.User.AvatarPath },
        };

        // GET: api/obapano/{channelId}/duyurular   — sabitlenenler önce, sonra en yeni
        [HttpGet("{channelId:int}/duyurular")]
        public async Task<IActionResult> GetAnnouncements(int channelId)
        {
            var a = await Load(channelId, ObaChannelTypes.Announcement);
            if (!a.CanRead) return Denied(a);
            var rows = await db.ObaAnnouncements.AsNoTracking().Include(x => x.User)
                .Where(x => x.ChannelId == channelId)
                .OrderByDescending(x => x.IsPinned).ThenByDescending(x => x.CreatedAt)
                .Take(MaxAnnouncements).ToListAsync();
            return Ok(new { canManage = a.CanManage, items = rows.Select(ToDto) });
        }

        [HttpPost("{channelId:int}/duyurular")]
        [Authorize]
        public async Task<IActionResult> CreateAnnouncement(int channelId, AnnouncementDto dto)
        {
            var a = await Load(channelId, ObaChannelTypes.Announcement);
            if (!a.CanManage) return Denied(a);
            var title = Clean(dto.Title, 150, out var e1, "Başlık");
            var content = Clean(dto.Content, 5000, out var e2, "Duyuru");
            if ((e1 ?? e2) is { } err) return BadRequest(new { message = err });
            if (await db.ObaAnnouncements.CountAsync(x => x.ChannelId == channelId) >= MaxAnnouncements)
                return BadRequest(new { message = $"Bir duyuru kanalında en fazla {MaxAnnouncements} duyuru olabilir; eskileri sil." });

            var item = new ObaAnnouncement { ChannelId = channelId, UserId = UserId!.Value, Title = title!, Content = content!, IsPinned = dto.IsPinned };
            db.ObaAnnouncements.Add(item);

            // Kanalı görebilen oba içindekilere bildirim
            var oba = a.Channel!.Oba!;
            var readers = a.Channel.IsPrivate
                ? (await access.PrivateChannelReadersAsync(a.Channel)).ToList()
                : await db.ObaMembers.Where(m => m.ObaId == oba.Id).Select(m => m.UserId).Take(1000).ToListAsync();
            if (!readers.Contains(oba.OwnerId)) readers.Add(oba.OwnerId);
            foreach (var reader in readers.Distinct())
                notifications.Add(reader, UserId, $"{oba.Name} obasında yeni duyuru: {title}", $"/e-oba/{oba.Id}?kanal={channelId}");

            await db.SaveChangesAsync();
            await db.Entry(item).Reference(x => x.User).LoadAsync();
            Changed(a.Channel);
            return Ok(ToDto(item));
        }

        [HttpPut("duyuru/{id:int}")]
        [Authorize]
        public async Task<IActionResult> UpdateAnnouncement(int id, AnnouncementDto dto)
        {
            var item = await db.ObaAnnouncements.Include(x => x.User).FirstOrDefaultAsync(x => x.Id == id);
            if (item == null) return NotFound(new { message = "Duyuru bulunamadı." });
            var a = await Load(item.ChannelId, ObaChannelTypes.Announcement);
            if (!a.CanManage) return Denied(a);
            var title = Clean(dto.Title, 150, out var e1, "Başlık");
            var content = Clean(dto.Content, 5000, out var e2, "Duyuru");
            if ((e1 ?? e2) is { } err) return BadRequest(new { message = err });
            item.Title = title!;
            item.Content = content!;
            item.IsPinned = dto.IsPinned;
            item.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            Changed(a.Channel!);
            return Ok(ToDto(item));
        }

        [HttpDelete("duyuru/{id:int}")]
        [Authorize]
        public async Task<IActionResult> DeleteAnnouncement(int id)
        {
            var item = await db.ObaAnnouncements.FirstOrDefaultAsync(x => x.Id == id);
            if (item == null) return NotFound(new { message = "Duyuru bulunamadı." });
            var a = await Load(item.ChannelId, ObaChannelTypes.Announcement);
            if (!a.CanManage) return Denied(a);
            db.ObaAnnouncements.Remove(item);
            await db.SaveChangesAsync();
            Changed(a.Channel!);
            return Ok(new { success = true });
        }

        // ---------------------------------------------------------------- Görev panosu

        public class CardDto
        {
            public string Title { get; set; } = string.Empty;
            public string? Description { get; set; }
            public string? Tag { get; set; }
            public int? AssigneeId { get; set; }
            public string? Column { get; set; }
            /// <summary>Taşırken: hedef sütundaki yeri (0 = en üst). Boşsa sütunun sonuna.</summary>
            public int? Index { get; set; }
        }

        private static object ToDto(ObaBoardCard c) => new
        {
            c.Id, c.Column, c.Title, c.Description, c.Tag, c.Position, c.CreatedAt, c.UpdatedAt,
            Assignee = c.Assignee == null ? null : new { c.Assignee.Id, c.Assignee.Username, c.Assignee.AvatarSeed, AvatarUrl = c.Assignee.AvatarPath },
            CreatedBy = c.CreatedBy?.Username,
        };

        /// <summary>Sorumlu kanalı görebilen biri olmalı</summary>
        private async Task<bool> CanAssign(ObaChannel channel, int? assigneeId) =>
            assigneeId == null || (await access.ChannelAsync(channel, assigneeId)).CanWrite;

        /// <summary>Kartı sütunda index'inci yere koyacak sıra değeri (komşuların ortası)</summary>
        private async Task<double> PositionAt(int channelId, string column, int? index, int? exceptId)
        {
            var positions = await db.ObaBoardCards.Where(c => c.ChannelId == channelId && c.Column == column && c.Id != exceptId)
                .OrderBy(c => c.Position).Select(c => c.Position).ToListAsync();
            var i = Math.Clamp(index ?? positions.Count, 0, positions.Count);
            if (positions.Count == 0) return 1024;
            if (i == 0) return positions[0] - 1024;
            if (i == positions.Count) return positions[^1] + 1024;
            return (positions[i - 1] + positions[i]) / 2;
        }

        [HttpGet("{channelId:int}/kartlar")]
        public async Task<IActionResult> GetCards(int channelId)
        {
            var a = await Load(channelId, ObaChannelTypes.Board);
            if (!a.CanRead) return Denied(a);
            var cards = await db.ObaBoardCards.AsNoTracking().Include(c => c.Assignee).Include(c => c.CreatedBy)
                .Where(c => c.ChannelId == channelId).OrderBy(c => c.Position).ToListAsync();
            var columns = ObaChannelTypes.BoardColumnsOf(a.Channel!).Select(c => new { key = c.Key, title = c.Title });
            return Ok(new { canWrite = a.CanWrite, canManage = a.CanManage, columns, items = cards.Select(ToDto) });
        }

        [HttpPost("{channelId:int}/kartlar")]
        [Authorize]
        public async Task<IActionResult> CreateCard(int channelId, CardDto dto)
        {
            var a = await Load(channelId, ObaChannelTypes.Board);
            if (!a.CanWrite) return Denied(a);
            var title = Clean(dto.Title, 200, out var e1, "Kart başlığı");
            var description = Clean(dto.Description, 2000, out var e2, "Açıklama", required: false);
            var tag = Clean(dto.Tag, 30, out var e3, "Etiket", required: false);
            if ((e1 ?? e2 ?? e3) is { } err) return BadRequest(new { message = err });
            var keys = ObaChannelTypes.BoardColumnsOf(a.Channel!).Select(c => c.Key).ToList();
            var column = dto.Column ?? keys[0];
            if (!keys.Contains(column)) return BadRequest(new { message = "Geçersiz sütun." });
            if (!await CanAssign(a.Channel!, dto.AssigneeId)) return BadRequest(new { message = "Sorumlu bu kanalda olmalı." });
            if (await db.ObaBoardCards.CountAsync(c => c.ChannelId == channelId) >= MaxCards)
                return BadRequest(new { message = $"Bir panoda en fazla {MaxCards} kart olabilir; bitenleri sil." });

            var card = new ObaBoardCard
            {
                ChannelId = channelId, Column = column, Title = title!, Description = description, Tag = tag,
                AssigneeId = dto.AssigneeId, CreatedById = UserId,
                Position = await PositionAt(channelId, column, dto.Index, null),
            };
            db.ObaBoardCards.Add(card);
            NotifyAssignee(a.Channel!, card, null);
            await db.SaveChangesAsync();
            await db.Entry(card).Reference(c => c.Assignee).LoadAsync();
            await db.Entry(card).Reference(c => c.CreatedBy).LoadAsync();
            Changed(a.Channel!);
            return Ok(ToDto(card));
        }

        // PUT: api/obapano/kart/{id}   — içerik ve/veya yer (sütun + sıra) değişikliği
        [HttpPut("kart/{id:int}")]
        [Authorize]
        public async Task<IActionResult> UpdateCard(int id, CardDto dto)
        {
            var card = await db.ObaBoardCards.Include(c => c.Assignee).Include(c => c.CreatedBy).FirstOrDefaultAsync(c => c.Id == id);
            if (card == null) return NotFound(new { message = "Kart bulunamadı." });
            var a = await Load(card.ChannelId, ObaChannelTypes.Board);
            if (!a.CanWrite) return Denied(a);
            var title = Clean(dto.Title, 200, out var e1, "Kart başlığı");
            var description = Clean(dto.Description, 2000, out var e2, "Açıklama", required: false);
            var tag = Clean(dto.Tag, 30, out var e3, "Etiket", required: false);
            if ((e1 ?? e2 ?? e3) is { } err) return BadRequest(new { message = err });
            var column = dto.Column ?? card.Column;
            if (!ObaChannelTypes.BoardColumnsOf(a.Channel!).Any(c => c.Key == column)) return BadRequest(new { message = "Geçersiz sütun." });
            if (dto.AssigneeId != card.AssigneeId && !await CanAssign(a.Channel!, dto.AssigneeId))
                return BadRequest(new { message = "Sorumlu bu kanalda olmalı." });

            var previousAssignee = card.AssigneeId;
            if (column != card.Column || dto.Index != null)
                card.Position = await PositionAt(card.ChannelId, column, dto.Index, card.Id);
            card.Column = column;
            card.Title = title!;
            card.Description = description;
            card.Tag = tag;
            card.AssigneeId = dto.AssigneeId;
            card.UpdatedAt = DateTime.UtcNow;
            NotifyAssignee(a.Channel!, card, previousAssignee);
            await db.SaveChangesAsync();
            await db.Entry(card).Reference(c => c.Assignee).LoadAsync();
            Changed(a.Channel!);
            return Ok(ToDto(card));
        }

        [HttpDelete("kart/{id:int}")]
        [Authorize]
        public async Task<IActionResult> DeleteCard(int id)
        {
            var card = await db.ObaBoardCards.FirstOrDefaultAsync(c => c.Id == id);
            if (card == null) return NotFound(new { message = "Kart bulunamadı." });
            var a = await Load(card.ChannelId, ObaChannelTypes.Board);
            if (!a.CanWrite) return Denied(a);
            db.ObaBoardCards.Remove(card);
            await db.SaveChangesAsync();
            Changed(a.Channel!);
            return Ok(new { success = true });
        }

        public class BoardColumnDto
        {
            /// <summary>Var olan sütunun anahtarı; yeni sütunda boş</summary>
            public string? Key { get; set; }
            public string Title { get; set; } = string.Empty;
        }

        public class BoardColumnsDto
        {
            public List<BoardColumnDto> Columns { get; set; } = new();
        }

        // PUT: api/obapano/{channelId}/pano/sutunlar   — kanalı yöneten; sırayla sütunlar. Kaldırılan sütundaki
        // kartlar ilk sütuna taşınır (kaybolmaz).
        [HttpPut("{channelId:int}/pano/sutunlar")]
        [Authorize]
        public async Task<IActionResult> SetBoardColumns(int channelId, BoardColumnsDto dto)
        {
            var a = await Load(channelId, ObaChannelTypes.Board);
            if (!a.CanManage) return Denied(a);
            var list = dto.Columns ?? new();
            if (list.Count is < 1 or > 8) return BadRequest(new { message = "Panoda 1 ile 8 arasında sütun olmalı." });
            if (list.Any(c => string.IsNullOrWhiteSpace(c.Title) || c.Title.Trim().Length > 30)) return BadRequest(new { message = "Sütun adları boş olamaz, en fazla 30 karakter olabilir." });

            var existing = ObaChannelTypes.BoardColumnsOf(a.Channel!).Select(c => c.Key).ToHashSet();
            if (list.Any(c => c.Key != null && !existing.Contains(c.Key))) return BadRequest(new { message = "Sütun bulunamadı; sayfayı yenile." });
            if (list.Where(c => c.Key != null).GroupBy(c => c.Key).Any(g => g.Count() > 1)) return BadRequest(new { message = "Bir sütun iki kez yazılmış." });

            var columns = list.Select(c => (Key: c.Key ?? "s" + Guid.NewGuid().ToString("N")[..8], Title: c.Title.Trim())).ToList();
            var channel = await db.ObaChannels.FirstAsync(c => c.Id == channelId);
            channel.BoardColumns = columns.Select(c => $"{c.Key}:{c.Title}").ToList();

            var removed = existing.Except(columns.Select(c => c.Key)).ToList();
            if (removed.Count > 0)
            {
                var first = columns[0].Key;
                var top = await db.ObaBoardCards.Where(c => c.ChannelId == channelId && c.Column == first).MaxAsync(c => (double?)c.Position) ?? 0;
                var moved = await db.ObaBoardCards.Where(c => c.ChannelId == channelId && removed.Contains(c.Column)).OrderBy(c => c.Position).ToListAsync();
                foreach (var card in moved)
                {
                    top += 1024;
                    card.Column = first;
                    card.Position = top;
                }
            }
            await db.SaveChangesAsync();
            Changed(a.Channel!);
            return Ok(new { columns = columns.Select(c => new { key = c.Key, title = c.Title }) });
        }

        private void NotifyAssignee(ObaChannel channel, ObaBoardCard card, int? previous)
        {
            if (card.AssigneeId is not { } assignee || assignee == previous) return;
            notifications.Add(assignee, UserId, $"{CurrentUser.NameOf(User)} sana bir görev verdi: {card.Title}",
                $"/e-oba/{channel.ObaId}?kanal={channel.Id}");
        }

        // ---------------------------------------------------------------- Tablo

        public class ColumnsDto
        {
            public List<string> Columns { get; set; } = new();
            /// <summary>Her yeni sütunun eski sırası (yeni sütunsa boş). Verilirse hücreler sütunlarıyla taşınır.</summary>
            public List<int?>? From { get; set; }
        }

        public class RowDto
        {
            public List<string> Cells { get; set; } = new();
        }

        private static object ToDto(ObaTableRow r) => new { r.Id, r.Cells, r.UpdatedAt, UpdatedBy = r.UpdatedBy?.Username };

        [HttpGet("{channelId:int}/tablo")]
        public async Task<IActionResult> GetTable(int channelId)
        {
            var a = await Load(channelId, ObaChannelTypes.Table);
            if (!a.CanRead) return Denied(a);
            var rows = await db.ObaTableRows.AsNoTracking().Include(r => r.UpdatedBy)
                .Where(r => r.ChannelId == channelId).OrderBy(r => r.Position).ToListAsync();
            return Ok(new { canWrite = a.CanWrite, canManage = a.CanManage, columns = a.Channel!.TableColumns, rows = rows.Select(ToDto) });
        }

        // PUT: api/obapano/{channelId}/tablo/sutunlar   — kanalı yöneten; hücreler sütunlarıyla birlikte taşınır
        [HttpPut("{channelId:int}/tablo/sutunlar")]
        [Authorize]
        public async Task<IActionResult> SetColumns(int channelId, ColumnsDto dto)
        {
            var a = await Load(channelId, ObaChannelTypes.Table);
            if (!a.CanManage) return Denied(a);
            var columns = (dto.Columns ?? new()).Select(c => c?.Trim() ?? "").ToList();
            if (columns.Count == 0 || columns.Count > MaxColumns) return BadRequest(new { message = $"Tabloda 1 ile {MaxColumns} arasında sütun olmalı." });
            if (columns.Any(c => c.Length == 0 || c.Length > 40)) return BadRequest(new { message = "Sütun adları boş olamaz, en fazla 40 karakter olabilir." });

            var from = dto.From;
            if (from != null && (from.Count != columns.Count || from.Any(f => f is < 0 || f >= a.Channel!.TableColumns.Count)))
                return BadRequest(new { message = "Sütun eşlemesi geçersiz." });

            var channel = await db.ObaChannels.FirstAsync(c => c.Id == channelId);
            channel.TableColumns = columns;
            // Silinen, eklenen ya da yer değiştiren sütunlarla hücreler de taşınır; yoksa sırayla kalır
            var rows = await db.ObaTableRows.Where(r => r.ChannelId == channelId).ToListAsync();
            foreach (var row in rows)
            {
                var old = row.Cells;
                row.Cells = Enumerable.Range(0, columns.Count)
                    .Select(i => (from == null ? (int?)i : from[i]) is int j && j < old.Count ? old[j] : "")
                    .ToList();
            }
            await db.SaveChangesAsync();
            Changed(a.Channel!);
            return Ok(new { columns });
        }

        private string? CleanCells(List<string>? cells, int columnCount, out List<string> clean)
        {
            clean = (cells ?? new()).Select(c => c?.Trim() ?? "").ToList();
            if (clean.Count > columnCount) return "Hücre sayısı sütun sayısını aşıyor.";
            if (clean.Any(c => c.Length > MaxCell)) return $"Bir hücre en fazla {MaxCell} karakter olabilir.";
            while (clean.Count < columnCount) clean.Add("");
            return null;
        }

        [HttpPost("{channelId:int}/tablo/satir")]
        [Authorize]
        public async Task<IActionResult> AddRow(int channelId, RowDto dto)
        {
            var a = await Load(channelId, ObaChannelTypes.Table);
            if (!a.CanWrite) return Denied(a);
            if (CleanCells(dto.Cells, a.Channel!.TableColumns.Count, out var cells) is { } err) return BadRequest(new { message = err });
            if (await db.ObaTableRows.CountAsync(r => r.ChannelId == channelId) >= MaxRows)
                return BadRequest(new { message = $"Bir tabloda en fazla {MaxRows} satır olabilir." });
            var last = await db.ObaTableRows.Where(r => r.ChannelId == channelId).MaxAsync(r => (double?)r.Position) ?? 0;
            var row = new ObaTableRow { ChannelId = channelId, Cells = cells, Position = last + 1024, UpdatedById = UserId };
            db.ObaTableRows.Add(row);
            await db.SaveChangesAsync();
            await db.Entry(row).Reference(r => r.UpdatedBy).LoadAsync();
            Changed(a.Channel);
            return Ok(ToDto(row));
        }

        [HttpPut("tablo/satir/{id:int}")]
        [Authorize]
        public async Task<IActionResult> UpdateRow(int id, RowDto dto)
        {
            var row = await db.ObaTableRows.FirstOrDefaultAsync(r => r.Id == id);
            if (row == null) return NotFound(new { message = "Satır bulunamadı." });
            var a = await Load(row.ChannelId, ObaChannelTypes.Table);
            if (!a.CanWrite) return Denied(a);
            if (CleanCells(dto.Cells, a.Channel!.TableColumns.Count, out var cells) is { } err) return BadRequest(new { message = err });
            row.Cells = cells;
            row.UpdatedById = UserId;
            row.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await db.Entry(row).Reference(r => r.UpdatedBy).LoadAsync();
            Changed(a.Channel);
            return Ok(ToDto(row));
        }

        [HttpDelete("tablo/satir/{id:int}")]
        [Authorize]
        public async Task<IActionResult> DeleteRow(int id)
        {
            var row = await db.ObaTableRows.FirstOrDefaultAsync(r => r.Id == id);
            if (row == null) return NotFound(new { message = "Satır bulunamadı." });
            var a = await Load(row.ChannelId, ObaChannelTypes.Table);
            if (!a.CanWrite) return Denied(a);
            db.ObaTableRows.Remove(row);
            await db.SaveChangesAsync();
            Changed(a.Channel!);
            return Ok(new { success = true });
        }
    }
}
