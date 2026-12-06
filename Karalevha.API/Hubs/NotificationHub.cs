using Karalevha.API.Data;
using Karalevha.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Karalevha.API.Hubs
{
    /// <summary>
    /// Canlı bildirimler. İstemci yalnızca dinler; sunucu NotificationService üzerinden kişiye
    /// (Clients.User, JWT'deki NameIdentifier) gönderir. Jeton ?access_token= ile gelir (Program.cs).
    /// </summary>
    [Authorize]
    public class NotificationHub(ChatConnections connections, Presence presence, AppDbContext db) : Hub
    {
        // Bağlantı kaydı: oturum kapanınca (şifre değişti, hesap silindi) bu bağlantı da kesilsin
        public override async Task OnConnectedAsync()
        {
            var userId = CurrentUser.IdOf(Context.User!);
            connections.Connected(Context, userId);
            if (userId is int id) await presence.TouchAsync(db, id);
            await base.OnConnectedAsync();
        }

        /// <summary>Açık sekme dakikada bir çağırır: kişi çevrimiçi görünsün (bkz. Presence)</summary>
        public async Task Nabiz()
        {
            if (CurrentUser.IdOf(Context.User!) is int id) await presence.TouchAsync(db, id);
        }

        public override Task OnDisconnectedAsync(Exception? exception)
        {
            connections.Disconnected(Context.ConnectionId);
            return base.OnDisconnectedAsync(exception);
        }
    }
}
