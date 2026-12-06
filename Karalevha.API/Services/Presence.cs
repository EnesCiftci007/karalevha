using System.Collections.Concurrent;
using Karalevha.API.Data;
using Microsoft.EntityFrameworkCore;

namespace Karalevha.API.Services
{
    /// <summary>
    /// Çevrimiçi durumu. Giriş yapmış kişinin açık sekmesi bildirim bağlantısı (NotificationHub) üzerinden
    /// dakikada bir "Nabiz" gönderir; sunucu User.LastSeenAt'i yazar. Son <see cref="OnlineWindow"/> içinde
    /// görülen kişi çevrimiçi sayılır. Bilgi veritabanında durduğu için API birden fazla örnekle çalışsa da
    /// doğrudur. Aynı kişi için bir örnekten en fazla <see cref="WriteEvery"/>'de bir yazılır.
    /// </summary>
    public class Presence
    {
        public static readonly TimeSpan OnlineWindow = TimeSpan.FromMinutes(2);
        private static readonly TimeSpan WriteEvery = TimeSpan.FromSeconds(30);

        private readonly ConcurrentDictionary<int, DateTime> _lastWrite = new();

        public static bool IsOnline(DateTime? lastSeenAt) => lastSeenAt != null && lastSeenAt > DateTime.UtcNow - OnlineWindow;

        public async Task TouchAsync(AppDbContext db, int userId)
        {
            var now = DateTime.UtcNow;
            if (_lastWrite.TryGetValue(userId, out var last) && now - last < WriteEvery) return;
            _lastWrite[userId] = now;
            await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.LastSeenAt, now));
        }
    }
}
