using System.ComponentModel.DataAnnotations;

namespace Karalevha.API.Models
{
    /// <summary>Gönderiye bağlı anket: soru gönderinin metnidir, burada seçenekler durur</summary>
    public class PostPoll
    {
        [Key]
        public int PostId { get; set; }
        public Post? Post { get; set; }

        /// <summary>2-4 seçenek</summary>
        public List<string> Options { get; set; } = new();
    }

    /// <summary>Ankette kişinin oyu (kişi başına bir; değiştirilebilir)</summary>
    public class PollVote
    {
        public int Id { get; set; }
        public int PostId { get; set; }
        public int UserId { get; set; }
        public User? User { get; set; }
        public int Option { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    /// <summary>Kişinin sonra okumak için kaydettiği gönderi (yalnızca kendisi görür)</summary>
    public class PostBookmark
    {
        public int Id { get; set; }
        public int PostId { get; set; }
        public Post? Post { get; set; }
        public int UserId { get; set; }
        public User? User { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
