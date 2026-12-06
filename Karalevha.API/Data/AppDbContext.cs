using Microsoft.EntityFrameworkCore;
using Karalevha.API.Models;

namespace Karalevha.API.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        public DbSet<User> Users { get; set; }
        public DbSet<Post> Posts { get; set; }
        public DbSet<Oba> Obalar { get; set; }
        public DbSet<PrintModel> PrintModels { get; set; }
        public DbSet<Project> Projects { get; set; }
        public DbSet<ObaChannel> ObaChannels { get; set; }
        public DbSet<ObaMessage> ObaMessages { get; set; }
        public DbSet<ObaMember> ObaMembers { get; set; }
        public DbSet<ObaChannelMember> ObaChannelMembers { get; set; }
        public DbSet<UserFollow> UserFollows { get; set; }
        public DbSet<ProjectFile> ProjectFiles { get; set; }
        public DbSet<MarketOrder> MarketOrders { get; set; }
        public DbSet<PrintOrder> PrintOrders { get; set; }
        public DbSet<PrintOrderItem> PrintOrderItems { get; set; }
        public DbSet<Equipment> Equipment { get; set; }
        public DbSet<Reservation> Reservations { get; set; }
        public DbSet<ClubEvent> Events { get; set; }
        public DbSet<EventAttendee> EventAttendees { get; set; }
        public DbSet<PrintMake> PrintMakes { get; set; }
        public DbSet<Like> Likes { get; set; }
        public DbSet<Comment> Comments { get; set; }
        public DbSet<Notification> Notifications { get; set; }
        public DbSet<Report> Reports { get; set; }
        public DbSet<ProjectMember> ProjectMembers { get; set; }
        public DbSet<FileVersion> FileVersions { get; set; }
        public DbSet<ObaAnnouncement> ObaAnnouncements { get; set; }
        public DbSet<ObaBoardCard> ObaBoardCards { get; set; }
        public DbSet<ObaTableRow> ObaTableRows { get; set; }
        public DbSet<DirectMessage> DirectMessages { get; set; }
        public DbSet<PostPoll> PostPolls { get; set; }
        public DbSet<PollVote> PollVotes { get; set; }
        public DbSet<PostBookmark> PostBookmarks { get; set; }
        public DbSet<Filament> Filaments { get; set; }
        public DbSet<ObaRole> ObaRoles { get; set; }
        public DbSet<ObaMemberRole> ObaMemberRoles { get; set; }
        public DbSet<ObaChannelRoleRule> ObaChannelRoleRules { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Eşzamanlı (Race Condition) kayıtları veritabanı seviyesinde önlemek için eşsiz (unique) indeksler
            modelBuilder.Entity<User>()
                .HasIndex(u => u.Email)
                .IsUnique();

            modelBuilder.Entity<User>()
                .HasIndex(u => u.NormalizedUsername)
                .IsUnique();

            // Çakışma sorgusu ekipman + zaman aralığına göre yapılır
            modelBuilder.Entity<Reservation>().HasIndex(r => new { r.EquipmentId, r.StartsAt, r.EndsAt });
            // Çakışma garantisi veritabanında: aynı ekipmanın aralıkları kesişemez (EX_Reservations_NoOverlap,
            // migration NoReservationOverlap'te elle yazılı; EF exclusion constraint'i modelleyemez). Kural için
            // tamsayı eşitliğini GiST'te kullanabilen btree_gist eklentisi gerekir.
            modelBuilder.HasPostgresExtension("btree_gist");
            modelBuilder.Entity<Reservation>().ToTable(t => t.HasCheckConstraint("CK_Reservations_EndsAfterStart", "\"EndsAt\" > \"StartsAt\""));
            modelBuilder.Entity<Reservation>().HasOne(r => r.PrintModel).WithMany().OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<ClubEvent>().HasIndex(e => e.StartsAt);
            // Kanal silinince içindeki etkinlikler ve ekipman (rezervasyonlarıyla) da gider
            modelBuilder.Entity<ClubEvent>().HasIndex(e => new { e.ChannelId, e.StartsAt });
            modelBuilder.Entity<ClubEvent>().HasOne(e => e.Channel).WithMany().OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<Equipment>().HasIndex(e => e.ChannelId);
            modelBuilder.Entity<Equipment>().HasOne(e => e.Channel).WithMany().OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<EventAttendee>().HasIndex(a => new { a.EventId, a.UserId }).IsUnique();
            modelBuilder.Entity<EventAttendee>().HasOne(a => a.Event).WithMany().OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PrintMake>().HasIndex(m => m.PrintModelId);
            modelBuilder.Entity<PrintMake>().HasOne(m => m.PrintModel).WithMany().OnDelete(DeleteBehavior.Cascade);

            // Bir kişi aynı şeyi bir kez beğenebilir
            modelBuilder.Entity<Like>().HasIndex(l => new { l.TargetType, l.TargetId, l.UserId }).IsUnique();
            modelBuilder.Entity<Comment>().HasIndex(c => new { c.TargetType, c.TargetId, c.CreatedAt });
            modelBuilder.Entity<Comment>().HasIndex(c => c.ParentId);

            // Proje silinince modelleri ve dosyaları da silinir (diskteki dosyaları controller siler)
            modelBuilder.Entity<PrintModel>().HasOne(m => m.Project).WithMany().HasForeignKey(m => m.ProjectId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<ProjectFile>().HasOne(f => f.Project).WithMany().HasForeignKey(f => f.ProjectId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<ProjectFile>().HasIndex(f => f.ProjectId);
            modelBuilder.Entity<MarketOrder>().HasIndex(o => new { o.UserId, o.CreatedAt });
            modelBuilder.Entity<MarketOrder>().HasIndex(o => o.Status);
            // Proje silinince sipariş geçmişi kalır, yalnızca bağlantı boşalır
            modelBuilder.Entity<MarketOrder>().HasOne(o => o.Project).WithMany().HasForeignKey(o => o.ProjectId).OnDelete(DeleteBehavior.SetNull);
            // Şikâyetler içeriğe ve duruma göre aranır (yönetim sayfası, "zaten bildirdin")
            modelBuilder.Entity<Report>().HasIndex(r => new { r.TargetType, r.TargetId, r.Status });
            modelBuilder.Entity<Report>().HasIndex(r => r.Status);
            // Proje ekibi: bir kişi bir projede bir kez
            modelBuilder.Entity<ProjectMember>().HasIndex(m => new { m.ProjectId, m.UserId }).IsUnique();
            // Sürümler dosyası ya da modeliyle birlikte silinir; yükleyen silinirse sürüm kalır
            modelBuilder.Entity<FileVersion>().HasOne(v => v.ProjectFile).WithMany().HasForeignKey(v => v.ProjectFileId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<FileVersion>().HasOne(v => v.PrintModel).WithMany().HasForeignKey(v => v.PrintModelId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<FileVersion>().HasOne(v => v.User).WithMany().HasForeignKey(v => v.UserId).OnDelete(DeleteBehavior.SetNull);
            modelBuilder.Entity<Oba>().HasIndex(o => o.InviteCode).IsUnique();

            // Bir kişi bir obaya bir kez üye olur; bir kişiyi bir kez takip eder
            modelBuilder.Entity<ObaMember>().HasIndex(m => new { m.ObaId, m.UserId }).IsUnique();
            modelBuilder.Entity<UserFollow>().HasIndex(f => new { f.FollowerId, f.FollowingId }).IsUnique();
            modelBuilder.Entity<UserFollow>().HasIndex(f => f.FollowingId);
            modelBuilder.Entity<UserFollow>().HasOne(f => f.Follower).WithMany().HasForeignKey(f => f.FollowerId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<UserFollow>().HasOne(f => f.Following).WithMany().HasForeignKey(f => f.FollowingId).OnDelete(DeleteBehavior.Cascade);

            // Oba rolleri: oba ya da rol silinince atamalar da gider; hesap silinince kişinin atamaları gider
            modelBuilder.Entity<ObaRole>().HasIndex(r => new { r.ObaId, r.Name }).IsUnique();
            modelBuilder.Entity<ObaRole>().HasOne(r => r.Oba).WithMany().HasForeignKey(r => r.ObaId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<ObaMemberRole>().HasIndex(a => new { a.RoleId, a.UserId }).IsUnique();
            modelBuilder.Entity<ObaMemberRole>().HasIndex(a => new { a.ObaId, a.UserId });
            modelBuilder.Entity<ObaMemberRole>().HasOne(a => a.Role).WithMany().HasForeignKey(a => a.RoleId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<ObaMemberRole>().HasOne(a => a.User).WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<ObaChannelRoleRule>().HasIndex(r => new { r.ChannelId, r.RoleId }).IsUnique();
            modelBuilder.Entity<ObaChannelRoleRule>().HasOne(r => r.Channel).WithMany().HasForeignKey(r => r.ChannelId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<ObaChannelRoleRule>().HasOne(r => r.Role).WithMany().HasForeignKey(r => r.RoleId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<ObaMemberRole>().HasOne<Oba>().WithMany().HasForeignKey(a => a.ObaId).OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<MarketOrder>().Property(o => o.Delivery).HasDefaultValue(MarketDelivery.Pickup);
            modelBuilder.Entity<MarketOrder>().Property(o => o.ContactPreference).HasDefaultValue(MarketContact.Site);
            modelBuilder.Entity<MarketOrder>().HasIndex(o => o.CartId);
            // 3B Baskı İstasyonu
            modelBuilder.Entity<PrintOrder>().HasIndex(o => new { o.UserId, o.CreatedAt });
            modelBuilder.Entity<PrintOrder>().HasIndex(o => o.Status);
            modelBuilder.Entity<PrintOrder>().HasMany(o => o.Items).WithOne(i => i.Order!).HasForeignKey(i => i.OrderId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<PrintOrderItem>().HasOne(i => i.Filament).WithMany().HasForeignKey(i => i.FilamentId).OnDelete(DeleteBehavior.SetNull);
            modelBuilder.Entity<MarketOrder>().HasOne(o => o.Filament).WithMany().HasForeignKey(o => o.FilamentId).OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<User>().Property(u => u.Role).HasDefaultValue(Roles.User);
            // Kulübün en fazla bir Owner'ı olabilir: eşzamanlı kurulum ya da devir iki Owner üretemez
            modelBuilder.Entity<User>().HasIndex(u => u.Role).IsUnique().HasFilter("\"Role\" = 'Owner'").HasDatabaseName("IX_Users_SingleOwner");
            modelBuilder.Entity<User>().Property(u => u.Interests).HasDefaultValueSql("'{}'::text[]");
            modelBuilder.Entity<Post>().Property(p => p.Tags).HasDefaultValueSql("'{}'::text[]");
            // Akış: resimler, alıntı, anket, kaydedilenler. Gönderi silinince anketi, oyları ve kayıtları da gider;
            // onu alıntılayan gönderiler kalır (alıntı boşalır).
            modelBuilder.Entity<Post>().Property(p => p.Images).HasDefaultValueSql("'{}'::text[]");
            modelBuilder.Entity<Post>().HasOne(p => p.QuotedPost).WithMany().HasForeignKey(p => p.QuotedPostId).OnDelete(DeleteBehavior.SetNull);
            modelBuilder.Entity<PostPoll>().HasOne(p => p.Post).WithOne().HasForeignKey<PostPoll>(p => p.PostId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<PollVote>().HasIndex(v => new { v.PostId, v.UserId }).IsUnique();
            modelBuilder.Entity<PollVote>().HasOne<Post>().WithMany().HasForeignKey(v => v.PostId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<PollVote>().HasOne(v => v.User).WithMany().HasForeignKey(v => v.UserId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<PostBookmark>().HasIndex(b => new { b.UserId, b.PostId }).IsUnique();
            modelBuilder.Entity<PostBookmark>().HasOne(b => b.Post).WithMany().HasForeignKey(b => b.PostId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<PostBookmark>().HasOne(b => b.User).WithMany().HasForeignKey(b => b.UserId).OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<ObaChannelMember>().HasIndex(m => new { m.ChannelId, m.UserId }).IsUnique();
            modelBuilder.Entity<ObaChannelMember>().HasOne(m => m.Channel).WithMany().OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<ObaChannelMember>().HasOne(m => m.User).WithMany().OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Notification>().HasIndex(n => new { n.UserId, n.IsRead, n.CreatedAt });
            modelBuilder.Entity<Notification>().HasOne(n => n.Actor).WithMany().HasForeignKey(n => n.ActorId).OnDelete(DeleteBehavior.SetNull);
            modelBuilder.Entity<Notification>().HasOne(n => n.User).WithMany().HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Cascade);

            // Kanal türleri (duyuru, görev panosu, tablo): kanal silinince içerikleri de gider. Hesap silinince
            // duyuruları silinir (AccountDeletion), ortak panodaki kartlar ve tablo satırları ekipte kalır.
            modelBuilder.Entity<ObaChannel>().Property(c => c.TableColumns).HasDefaultValueSql("'{}'::text[]");
            modelBuilder.Entity<ObaChannel>().Property(c => c.BoardColumns).HasDefaultValueSql("'{}'::text[]");
            modelBuilder.Entity<ObaAnnouncement>().HasIndex(a => new { a.ChannelId, a.IsPinned, a.CreatedAt });
            modelBuilder.Entity<ObaAnnouncement>().HasOne(a => a.Channel).WithMany().OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<ObaAnnouncement>().HasOne(a => a.User).WithMany().OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<ObaBoardCard>().HasIndex(c => new { c.ChannelId, c.Column, c.Position });
            modelBuilder.Entity<ObaBoardCard>().HasOne(c => c.Channel).WithMany().OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<ObaBoardCard>().HasOne(c => c.Assignee).WithMany().HasForeignKey(c => c.AssigneeId).OnDelete(DeleteBehavior.SetNull);
            modelBuilder.Entity<ObaBoardCard>().HasOne(c => c.CreatedBy).WithMany().HasForeignKey(c => c.CreatedById).OnDelete(DeleteBehavior.SetNull);
            modelBuilder.Entity<ObaTableRow>().HasIndex(r => new { r.ChannelId, r.Position });
            modelBuilder.Entity<ObaTableRow>().HasOne(r => r.Channel).WithMany().OnDelete(DeleteBehavior.Cascade);
            // Özel mesajlar: iki taraftan biri hesabını silerse konuşma da silinir (KVKK)
            modelBuilder.Entity<DirectMessage>().HasIndex(m => new { m.SenderId, m.RecipientId, m.Id });
            modelBuilder.Entity<DirectMessage>().HasIndex(m => new { m.RecipientId, m.ReadAt });
            modelBuilder.Entity<DirectMessage>().HasOne(m => m.Sender).WithMany().HasForeignKey(m => m.SenderId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<DirectMessage>().HasOne(m => m.Recipient).WithMany().HasForeignKey(m => m.RecipientId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<ObaTableRow>().HasOne(r => r.UpdatedBy).WithMany().HasForeignKey(r => r.UpdatedById).OnDelete(DeleteBehavior.SetNull);
        }
    }
}
