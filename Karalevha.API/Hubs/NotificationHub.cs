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
    public class NotificationHub(ChatConnections connections) : Hub
    {
        // Bağlantı kaydı: oturum kapanınca (şifre değişti, hesap silindi) bu bağlantı da kesilsin
        public override Task OnConnectedAsync()
        {
            connections.Connected(Context, CurrentUser.IdOf(Context.User!));
            return base.OnConnectedAsync();
        }

        public override Task OnDisconnectedAsync(Exception? exception)
        {
            connections.Disconnected(Context.ConnectionId);
            return base.OnDisconnectedAsync(exception);
        }
    }
}
