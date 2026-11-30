using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Karalevha.API.Hubs;
using Microsoft.AspNetCore.SignalR;
using Npgsql;

namespace Karalevha.API.Services
{
    /// <summary>
    /// Canlı olayları (sohbet mesajı, bildirim, erişim kontrolü, bağlantı kesme) bütün API örneklerine taşır.
    ///
    /// Her örnek yalnızca kendisine bağlı tarayıcıları bilir. Birden fazla örnek çalışınca A'da yazılan mesajın
    /// B'ye bağlı kişilere de gitmesi gerekir. Bunun için ayrı bir servis (Redis vb.) yerine rol önbelleğinde
    /// olduğu gibi PostgreSQL LISTEN/NOTIFY kullanılır: olay "karalevha_hub" kanalına yazılır, her örnek
    /// (yazan dahil) dinleyicisinden alır ve kendi bağlantılarına iletir.
    ///
    /// NOTIFY yükü en fazla ~8000 bayt olabildiği için büyük olaylar parçalara bölünüp alıcıda birleştirilir.
    /// Dinleme bağlantısı yoksa (kopmuş, kurulmamış) olay bu örnekte doğrudan iletilir; diğer örneklere yine
    /// gönderilmeye çalışılır.
    /// </summary>
    public class HubRelay : IAsyncDisposable
    {
        public const string NotifyChannel = "karalevha_hub";
        /// <summary>Bir NOTIFY parçasının en fazla veri boyutu (bayt); başlık ve PostgreSQL sınırı için pay bırakır</summary>
        public const int ChunkBytes = 7000;

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        /// <summary>K: olay türü. To: grup ya da kişi. M: istemci metodu. A: argümanlar. Ids: kanal listesi.</summary>
        private sealed record Envelope(string K, string? To = null, string? M = null, JsonElement[]? A = null, int[]? Ids = null);

        private sealed class Partial
        {
            public required string[] Parts { get; init; }
            public int Received;
            public DateTime StartedAt { get; } = DateTime.UtcNow;
        }

        private readonly IHubContext<ChatHub> _chat;
        private readonly IHubContext<NotificationHub> _notify;
        private readonly ChatConnections _connections;
        private readonly IServiceScopeFactory _scopes;
        private readonly ILogger<HubRelay> _log;
        private readonly NpgsqlDataSource _db;
        private readonly Channel<Envelope> _inbox = Channel.CreateUnbounded<Envelope>(new UnboundedChannelOptions { SingleReader = true });
        private readonly ConcurrentDictionary<string, Partial> _partial = new();
        private volatile bool _listening;

        public HubRelay(IHubContext<ChatHub> chat, IHubContext<NotificationHub> notify, ChatConnections connections,
            IServiceScopeFactory scopes, IConfiguration config, ILogger<HubRelay> log)
        {
            _chat = chat;
            _notify = notify;
            _connections = connections;
            _scopes = scopes;
            _log = log;
            _db = NpgsqlDataSource.Create(config.GetConnectionString("DefaultConnection")!);
        }

        public ValueTask DisposeAsync() => _db.DisposeAsync();

        public bool IsListening => _listening;
        public void ListeningStarted() => _listening = true;
        public void ListeningStopped() => _listening = false;

        /// <summary>Oba kanalını dinleyen herkese (ChatHub grubu)</summary>
        public Task ToChannelAsync(int channelId, string method, object arg) =>
            PublishAsync(new Envelope("kanal", channelId.ToString(), method, new[] { JsonSerializer.SerializeToElement(arg, Json) }));

        /// <summary>Kişinin açık sekmelerine (NotificationHub)</summary>
        public Task ToUserAsync(int userId, string method, object arg) =>
            PublishAsync(new Envelope("kisi", userId.ToString(), method, new[] { JsonSerializer.SerializeToElement(arg, Json) }));

        /// <summary>Bu kanalları dinleyen bağlantılar her örnekte güncel kurala göre yeniden kontrol edilir</summary>
        public Task RecheckChannelsAsync(IEnumerable<int> channelIds)
        {
            var ids = channelIds.Distinct().ToArray();
            return ids.Length == 0 ? Task.CompletedTask : PublishAsync(new Envelope("kontrol", Ids: ids));
        }

        /// <summary>Kişinin her örnekteki canlı bağlantıları kesilir (hesap silindi, oturumlar kapatıldı)</summary>
        public Task AbortUserAsync(int userId) => PublishAsync(new Envelope("kes", userId.ToString()));

        private async Task PublishAsync(Envelope envelope)
        {
            var listening = _listening;
            if (!listening) await DeliverAsync(envelope); // kendi dinleyicimiz yok: bu örnekte hemen
            try
            {
                await NotifyAsync(JsonSerializer.Serialize(envelope, Json));
            }
            catch (Exception e)
            {
                _log.LogError(e, "Canlı olay diğer API örneklerine gönderilemedi");
                if (listening) await DeliverAsync(envelope); // en azından bu örnekteki bağlantılar alsın
            }
        }

        private async Task NotifyAsync(string json)
        {
            var parts = Split(json);
            var id = Guid.NewGuid().ToString("N");
            await using var cmd = _db.CreateCommand("SELECT pg_notify(@c, p) FROM unnest(@parts) AS t(p)");
            cmd.Parameters.AddWithValue("c", NotifyChannel);
            cmd.Parameters.AddWithValue("parts", parts.Select((p, i) => $"{id}:{i}:{parts.Count}:{p}").ToArray());
            await cmd.ExecuteNonQueryAsync();
        }

        /// <summary>UTF-8 olarak ChunkBytes'ı aşmayan parçalar (karakterler, vekil çiftler bölünmeden)</summary>
        public static List<string> Split(string text)
        {
            var parts = new List<string>();
            var current = new StringBuilder();
            var bytes = 0;
            for (var i = 0; i < text.Length; i++)
            {
                var len = char.IsHighSurrogate(text[i]) && i + 1 < text.Length ? 2 : 1;
                var size = Encoding.UTF8.GetByteCount(text.AsSpan(i, len));
                if (bytes + size > ChunkBytes)
                {
                    parts.Add(current.ToString());
                    current.Clear();
                    bytes = 0;
                }
                current.Append(text, i, len);
                bytes += size;
                i += len - 1;
            }
            parts.Add(current.ToString());
            return parts;
        }

        /// <summary>Dinleyiciden gelen parça (beklemeden döner; iletim ayrı döngüde)</summary>
        public void Received(string payload)
        {
            try
            {
                var fields = payload.Split(':', 4);
                var (id, index, count, data) = (fields[0], int.Parse(fields[1]), int.Parse(fields[2]), fields[3]);
                string json;
                if (count == 1)
                {
                    json = data;
                }
                else
                {
                    foreach (var (key, stale) in _partial)
                        if (DateTime.UtcNow - stale.StartedAt > TimeSpan.FromMinutes(1)) _partial.TryRemove(key, out _);
                    var partial = _partial.GetOrAdd(id, _ => new Partial { Parts = new string[count] });
                    partial.Parts[index] = data;
                    if (Interlocked.Increment(ref partial.Received) < count) return;
                    _partial.TryRemove(id, out _);
                    json = string.Concat(partial.Parts);
                }
                if (JsonSerializer.Deserialize<Envelope>(json, Json) is { } envelope) _inbox.Writer.TryWrite(envelope);
            }
            catch (Exception e)
            {
                _log.LogWarning(e, "Tanınmayan canlı olay atlandı");
            }
        }

        /// <summary>Gelen olayları sırayla bu örneğin bağlantılarına iletir (dinleyici başlatır)</summary>
        public async Task ProcessAsync(CancellationToken stoppingToken)
        {
            try
            {
                await foreach (var envelope in _inbox.Reader.ReadAllAsync(stoppingToken))
                    await DeliverAsync(envelope);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        }

        private async Task DeliverAsync(Envelope e)
        {
            try
            {
                var args = (e.A ?? Array.Empty<JsonElement>()).Cast<object?>().ToArray();
                switch (e.K)
                {
                    case "kanal":
                        await _chat.Clients.Group(e.To!).SendCoreAsync(e.M!, args);
                        break;
                    case "kisi":
                        await _notify.Clients.User(e.To!).SendCoreAsync(e.M!, args);
                        break;
                    case "kontrol":
                        using (var scope = _scopes.CreateScope())
                            await scope.ServiceProvider.GetRequiredService<ChannelAccessGuard>().RecheckLocalAsync(e.Ids ?? Array.Empty<int>());
                        break;
                    case "kes":
                        if (int.TryParse(e.To, out var userId)) _connections.Abort(userId);
                        break;
                }
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Canlı olay bağlantılara iletilemedi ({Kind})", e.K);
            }
        }
    }
}
