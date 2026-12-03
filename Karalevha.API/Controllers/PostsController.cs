using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Karalevha.API.Data;
using Karalevha.API.Models;
using Karalevha.API.DTOs;
using Karalevha.API.Services;

namespace Karalevha.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class PostsController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly CurrentUser _current;
        private readonly NotificationService _notifications;
        private readonly IFileStore _store;

        public PostsController(AppDbContext context, CurrentUser current, NotificationService notifications, IFileStore store)
        {
            _context = context;
            _current = current;
            _notifications = notifications;
            _store = store;
        }

        private const int MaxImages = 4;
        private const long MaxImageSize = 5 * 1024 * 1024;
        private const int MaxPollOptionLength = 80;

        /// <summary>
        /// Gönderinin akıştaki hâli: resimler, alıntılanan gönderi (bir kat), anket sonuçları ve kişinin oyu,
        /// kişi kaydetmiş mi, kaç kez alıntılanmış.
        /// </summary>
        private IQueryable<object> Project(IQueryable<Post> query)
        {
            var me = CurrentUser.IdOf(User);
            return query.Select(p => new
            {
                p.Id,
                p.Content,
                p.Likes,
                p.CreatedAt,
                p.EditedAt,
                p.Tags,
                p.Images,
                User = new { p.User!.Id, p.User.Username, p.User.AvatarSeed, AvatarUrl = p.User.AvatarPath, p.User.Badge },
                Quoted = p.QuotedPost == null ? null : new
                {
                    p.QuotedPost.Id,
                    p.QuotedPost.Content,
                    p.QuotedPost.Images,
                    p.QuotedPost.CreatedAt,
                    User = new { p.QuotedPost.User!.Id, p.QuotedPost.User.Username, p.QuotedPost.User.AvatarSeed, AvatarUrl = p.QuotedPost.User.AvatarPath },
                },
                QuoteCount = _context.Posts.Count(q => q.QuotedPostId == p.Id),
                Poll = _context.PostPolls.Where(pp => pp.PostId == p.Id).Select(pp => new
                {
                    pp.Options,
                    Votes = _context.PollVotes.Where(v => v.PostId == p.Id).GroupBy(v => v.Option)
                        .Select(g => new { Option = g.Key, Count = g.Count() }).ToList(),
                    Mine = me == null ? null : _context.PollVotes.Where(v => v.PostId == p.Id && v.UserId == me).Select(v => (int?)v.Option).FirstOrDefault(),
                }).FirstOrDefault(),
                IsBookmarked = me != null && _context.PostBookmarks.Any(b => b.PostId == p.Id && b.UserId == me),
            });
        }

        private const int MaxTags = 5;

        // GET: api/posts?etiket=Robotik&kapsam=takip|benim|kaydedilen&medya=true&sirala=yeni|begeni|yorum&since=ISO&limit=20&cursor=...
        // Giriş yapan kişinin ilgi alanlarıyla eşleşen son 7 günün gönderileri öne çıkar; geri kalanı yeniden eskiye.
        // kapsam=takip yalnızca takip edilen kişilerin (ve kişinin kendi) gönderilerini, kapsam=benim yalnızca kendi
        // gönderilerini getirir. limit ya da cursor verilirse sayfalı yanıt döner: { items, nextCursor }.
        // İkisi de yoksa eski biçim (bütün liste) — yayın sırasında eski istemci sürümü bozulmasın diye.
        [HttpGet]
        public async Task<IActionResult> GetPosts([FromQuery] string? etiket, [FromQuery] string? kapsam,
            [FromQuery] string? sirala, [FromQuery] DateTime? since, [FromQuery] int? limit, [FromQuery] string? cursor,
            [FromQuery] bool medya = false)
        {
            var me = CurrentUser.IdOf(User);
            var query = _context.Posts.AsNoTracking();
            var paged = limit != null || cursor != null;

            if (!string.IsNullOrWhiteSpace(etiket))
            {
                var tag = PostTags.Normalize(etiket);
                if (tag.Length < 2) return paged ? Ok(new { items = Array.Empty<object>(), nextCursor = (string?)null }) : Ok(Array.Empty<object>());
                query = query.Where(p => p.Tags.Contains(tag));
            }

            if (medya) query = query.Where(p => p.Images.Count > 0);

            if (kapsam is "takip" or "benim" or "kaydedilen")
            {
                if (me == null) return Unauthorized();
                if (kapsam == "benim") query = query.Where(p => p.UserId == me);
                else if (kapsam == "kaydedilen") query = query.Where(p => _context.PostBookmarks.Any(b => b.PostId == p.Id && b.UserId == me));
                else
                {
                    var followed = _context.UserFollows.Where(f => f.FollowerId == me).Select(f => f.FollowingId);
                    query = query.Where(p => p.UserId == me || followed.Contains(p.UserId));
                }
            }

            if (since != null)
            {
                var from = since.Value.ToUniversalTime();
                query = query.Where(p => p.CreatedAt >= from);
            }

            var sort = sirala is "begeni" or "yorum" ? sirala : "yeni";
            var after = Paging.Decode(cursor, sort);
            if (cursor != null && after == null) return BadRequest(new { message = "Geçersiz sayfa imleci." });

            var interests = (me == null ? new List<string>()
                : await _context.Users.Where(u => u.Id == me).Select(u => u.Interests).FirstOrDefaultAsync() ?? new List<string>())
                .Select(PostTags.Normalize).ToList(); // "3B Baskı" ilgi alanı "#3bbaskı" etiketine denk
            // Öne çıkarma penceresi ilk sayfada sabitlenir: sayfalar arasında bir gönderi pencereden çıkıp sırası kaymasın
            var boostSince = after?.Since is { } ticks ? new DateTime(ticks, DateTimeKind.Utc) : DateTime.UtcNow.AddDays(-7);
            var boost = interests.Count > 0;

            if (!paged)
            {
                var ordered = query
                    .OrderByDescending(p => boost && p.CreatedAt >= boostSince && p.Tags.Any(t => interests.Contains(t)))
                    .ThenByDescending(p => p.CreatedAt)
                    .ThenByDescending(p => p.Id);
                return Ok(await Project(ordered).ToListAsync());
            }

            IQueryable<Keyed<Post>> keyed = sort switch
            {
                "begeni" => query.Select(p => new Keyed<Post> { Item = p, N = _context.Likes.Count(l => l.TargetType == "post" && l.TargetId == p.Id), T = p.CreatedAt, Id = p.Id }),
                "yorum" => query.Select(p => new Keyed<Post> { Item = p, N = _context.Comments.Count(c => c.TargetType == "post" && c.TargetId == p.Id), T = p.CreatedAt, Id = p.Id }),
                _ => query.Select(p => new Keyed<Post>
                {
                    Item = p,
                    N = boost && p.CreatedAt >= boostSince && p.Tags.Any(t => interests.Contains(t)) ? 1 : 0,
                    T = p.CreatedAt,
                    Id = p.Id
                }),
            };

            var take = Paging.Clamp(limit);
            var rows = await keyed.AfterDesc(after).OrderDesc().Take(take + 1).Select(Paging.KeyOf<Post>()).ToListAsync();
            var (ids, next) = Paging.Cut(rows, take, sort, sort == "yeni" ? boostSince.Ticks : null);
            var items = await Project(_context.Posts.AsNoTracking().Where(p => ids.Contains(p.Id))).ToListAsync();
            return Ok(new { items = Paging.InOrder(items, ids), nextCursor = next });
        }

        // GET: api/posts/etiketler
        // Gündem: son 7 günde en çok kullanılan 12 etiket. O hafta hiç yoksa tüm zamanların en çokları.
        [HttpGet("etiketler")]
        public async Task<IActionResult> GetTags()
        {
            async Task<List<TagCount>> top(DateTime? since) =>
                await _context.Posts.AsNoTracking()
                    .Where(p => since == null || p.CreatedAt >= since)
                    .SelectMany(p => p.Tags)
                    .GroupBy(t => t)
                    .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
                    .Take(12)
                    .Select(g => new TagCount(g.Key, g.Count()))
                    .ToListAsync();

            var week = await top(DateTime.UtcNow.AddDays(-7));
            var list = week.Count > 0 ? week : await top(null);
            return Ok(new { recent = week.Count > 0, tags = list.Select(t => new { tag = t.Tag, count = t.Count }) });
        }

        private record TagCount(string Tag, int Count);

        // POST: api/posts
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> CreatePost(CreatePostDto dto)
        {
            var userId = CurrentUser.IdOf(User);
            if (userId == null) return Unauthorized();

            var content = dto.Content.Trim();
            if (content.Length == 0) return BadRequest(new { message = "Gönderi boş olamaz." });

            var post = new Post { Content = content, Tags = PostTags.FromContent(content, MaxTags), UserId = userId.Value, CreatedAt = DateTime.UtcNow };
            _context.Posts.Add(post);
            await NotifyMentions(content, userId.Value, null);
            await _context.SaveChangesAsync();

            var created = await Project(_context.Posts.Where(p => p.Id == post.Id)).FirstAsync();
            return CreatedAtAction(nameof(GetPosts), new { id = post.Id }, created);
        }

        /// <summary>Metinde @adı geçenlere haber (kendisi ve alıntılanan kişi hariç; ona ayrıca gider)</summary>
        private async Task NotifyMentions(string content, int authorId, int? exceptUserId)
        {
            foreach (var id in await SocialController.MentionedUserIds(_context, content))
                if (id != exceptUserId)
                    _notifications.Add(id, authorId, $"{CurrentUser.NameOf(User)} bir gönderide senden bahsetti.", "/akis");
        }

        public class NewPostForm
        {
            public string? Content { get; set; }
            /// <summary>Alıntılanan gönderi</summary>
            public int? QuotedPostId { get; set; }
            /// <summary>Anket seçenekleri (2-4); boşsa anket yok</summary>
            public List<string>? PollOptions { get; set; }
            public List<IFormFile>? Images { get; set; }
        }

        // POST: api/posts/yeni   (multipart: content, quotedPostId?, pollOptions[]?, images[]?)
        // Resimli, anketli ya da alıntılı gönderi. Resimler JPG/PNG/WebP, en fazla 4 tane, her biri en fazla 5 MB.
        [HttpPost("yeni")]
        [Authorize]
        [EnableRateLimiting("PartUploadLimiter")]
        [RequestSizeLimit(MaxImages * MaxImageSize + 200_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxImages * MaxImageSize + 200_000)]
        public async Task<IActionResult> CreateRichPost([FromForm] NewPostForm form)
        {
            var userId = CurrentUser.IdOf(User)!.Value;
            var content = form.Content?.Trim() ?? string.Empty;
            var images = (form.Images ?? new()).Where(f => f.Length > 0).ToList();
            var options = (form.PollOptions ?? new()).Select(o => o?.Trim() ?? "").Where(o => o.Length > 0).ToList();

            if (content.Length > 1000) return BadRequest(new { message = "Gönderi en fazla 1000 karakter olabilir." });
            if (content.Length == 0 && images.Count == 0 && form.QuotedPostId == null)
                return BadRequest(new { message = "Gönderi boş olamaz." });
            if (images.Count > MaxImages) return BadRequest(new { message = $"Bir gönderiye en fazla {MaxImages} resim eklenebilir." });
            if (images.Any(i => i.Length > MaxImageSize)) return BadRequest(new { message = "Her resim en fazla 5 MB olabilir." });
            if (form.PollOptions != null && form.PollOptions.Count > 0)
            {
                if (content.Length == 0) return BadRequest(new { message = "Anketin sorusunu gönderi metnine yaz." });
                if (options.Count is < 2 or > 4) return BadRequest(new { message = "Ankette 2 ile 4 arasında seçenek olmalı." });
                if (options.Any(o => o.Length > MaxPollOptionLength)) return BadRequest(new { message = $"Bir seçenek en fazla {MaxPollOptionLength} karakter olabilir." });
                if (options.Distinct(StringComparer.CurrentCultureIgnoreCase).Count() != options.Count) return BadRequest(new { message = "Seçenekler birbirinden farklı olmalı." });
            }

            int? quotedAuthor = null;
            if (form.QuotedPostId is { } quotedId)
            {
                quotedAuthor = await _context.Posts.Where(p => p.Id == quotedId).Select(p => (int?)p.UserId).FirstOrDefaultAsync();
                if (quotedAuthor == null) return BadRequest(new { message = "Alıntılanan gönderi bulunamadı; silinmiş olabilir." });
            }

            var detected = new List<(IFormFile File, string Ext, string Type)>();
            foreach (var image in images)
            {
                if (await ImageFiles.DetectAsync(image) is not { } kind) return BadRequest(new { message = "Resimler JPG, PNG ya da WebP olmalı." });
                detected.Add((image, kind.Ext, kind.ContentType));
            }

            var saved = new List<string>();
            try
            {
                foreach (var (file, ext, type) in detected)
                {
                    var name = $"{Guid.NewGuid():N}{ext}";
                    await using var stream = file.OpenReadStream();
                    await _store.SaveAsync($"uploads/posts/{name}", stream, type);
                    saved.Add($"/uploads/posts/{name}");
                }

                var post = new Post
                {
                    Content = content,
                    Tags = PostTags.FromContent(content, MaxTags),
                    UserId = userId,
                    Images = saved,
                    QuotedPostId = form.QuotedPostId,
                };
                _context.Posts.Add(post);
                if (options.Count > 0) _context.PostPolls.Add(new PostPoll { Post = post, Options = options });
                if (quotedAuthor is { } author && author != userId)
                    _notifications.Add(author, userId, $"{CurrentUser.NameOf(User)} gönderini alıntıladı.", "/akis");
                await NotifyMentions(content, userId, quotedAuthor);
                await _context.SaveChangesAsync();

                var created = await Project(_context.Posts.Where(p => p.Id == post.Id)).FirstAsync();
                return CreatedAtAction(nameof(GetPosts), new { id = post.Id }, created);
            }
            catch
            {
                await UploadFiles.DeleteAsync(_store, saved);
                throw;
            }
        }

        public class VoteDto
        {
            public int Option { get; set; }
        }

        // POST: api/posts/{id}/oy   — ankete oy ver ya da oyunu değiştir
        [HttpPost("{id:int}/oy")]
        [Authorize]
        public async Task<IActionResult> Vote(int id, VoteDto dto)
        {
            var me = CurrentUser.IdOf(User)!.Value;
            var poll = await _context.PostPolls.AsNoTracking().FirstOrDefaultAsync(p => p.PostId == id);
            if (poll == null) return NotFound(new { message = "Anket bulunamadı." });
            if (dto.Option < 0 || dto.Option >= poll.Options.Count) return BadRequest(new { message = "Geçersiz seçenek." });

            var vote = await _context.PollVotes.FirstOrDefaultAsync(v => v.PostId == id && v.UserId == me);
            if (vote == null) _context.PollVotes.Add(new PollVote { PostId = id, UserId = me, Option = dto.Option });
            else vote.Option = dto.Option;
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
            {
                // Aynı anda iki oy: ikincisi ilkini günceller
                _context.ChangeTracker.Clear();
                await _context.PollVotes.Where(v => v.PostId == id && v.UserId == me).ExecuteUpdateAsync(s => s.SetProperty(v => v.Option, dto.Option));
            }
            return Ok(await Project(_context.Posts.Where(p => p.Id == id)).FirstAsync());
        }

        // DELETE: api/posts/{id}/oy   — oyu geri al
        [HttpDelete("{id:int}/oy")]
        [Authorize]
        public async Task<IActionResult> Unvote(int id)
        {
            var me = CurrentUser.IdOf(User)!.Value;
            await _context.PollVotes.Where(v => v.PostId == id && v.UserId == me).ExecuteDeleteAsync();
            var post = await Project(_context.Posts.Where(p => p.Id == id)).FirstOrDefaultAsync();
            return post == null ? NotFound(new { message = "Gönderi bulunamadı." }) : Ok(post);
        }

        // POST / DELETE: api/posts/{id}/kaydet   — kendine kaydet (yalnızca sen görürsün)
        [HttpPost("{id:int}/kaydet")]
        [Authorize]
        public async Task<IActionResult> Bookmark(int id)
        {
            var me = CurrentUser.IdOf(User)!.Value;
            if (!await _context.Posts.AnyAsync(p => p.Id == id)) return NotFound(new { message = "Gönderi bulunamadı." });
            if (!await _context.PostBookmarks.AnyAsync(b => b.PostId == id && b.UserId == me))
            {
                _context.PostBookmarks.Add(new PostBookmark { PostId = id, UserId = me });
                try { await _context.SaveChangesAsync(); }
                catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { }
            }
            return Ok(new { bookmarked = true });
        }

        [HttpDelete("{id:int}/kaydet")]
        [Authorize]
        public async Task<IActionResult> Unbookmark(int id)
        {
            var me = CurrentUser.IdOf(User)!.Value;
            await _context.PostBookmarks.Where(b => b.PostId == id && b.UserId == me).ExecuteDeleteAsync();
            return Ok(new { bookmarked = false });
        }

        // PUT: api/posts/{id}
        [HttpPut("{id:int}")]
        [Authorize]
        public async Task<IActionResult> UpdatePost(int id, CreatePostDto dto)
        {
            var post = await _context.Posts.FindAsync(id);
            if (post == null) return NotFound(new { message = "Gönderi bulunamadı." });
            // Düzenlemeyi yalnızca yazarı yapabilir; yönetici sadece silebilir
            if (CurrentUser.IdOf(User) != post.UserId) return StatusCode(403, new { message = "Bu gönderiyi düzenleyemezsin." });

            var content = dto.Content.Trim();
            if (content.Length == 0) return BadRequest(new { message = "Gönderi boş olamaz." });

            post.Content = content;
            post.Tags = PostTags.FromContent(content, MaxTags); // metin değişince etiketler de yeniden okunur
            post.EditedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return Ok(await Project(_context.Posts.Where(p => p.Id == id)).FirstAsync());
        }

        // DELETE: api/posts/{id}
        [HttpDelete("{id:int}")]
        [Authorize]
        public async Task<IActionResult> DeletePost(int id)
        {
            var post = await _context.Posts.FindAsync(id);
            if (post == null) return NotFound(new { message = "Gönderi bulunamadı." });
            if (!_current.CanManage(User, post.UserId)) return StatusCode(403, new { message = "Bu gönderiyi silemezsin." });

            var commentIds = await _context.Comments.Where(c => c.TargetType == "post" && c.TargetId == id).Select(c => c.Id).ToListAsync();
            _context.Posts.Remove(post);
            _context.Likes.RemoveRange(_context.Likes.Where(l =>
                (l.TargetType == "post" && l.TargetId == id) || (l.TargetType == "comment" && commentIds.Contains(l.TargetId))));
            _context.Comments.RemoveRange(_context.Comments.Where(c => c.TargetType == "post" && c.TargetId == id));
            await _context.SaveChangesAsync();
            await UploadFiles.DeleteAsync(_store, post.Images);
            return Ok(new { success = true });
        }
    }
}
