using Npgsql;

namespace Karalevha.API.Services
{
    /// <summary>
    /// API örnekleri arası haberleşme, PostgreSQL LISTEN ile:
    /// - karalevha_roles: herhangi bir örnek bir kişinin rolünü/oturumunu değiştirince (pg_notify) o kişinin
    ///   önbelleği silinir ve bir sonraki istekte veritabanından okunur.
    /// - karalevha_hub: canlı olaylar (sohbet, bildirim, erişim kontrolü) bu örneğin bağlantılarına iletilir (HubRelay).
    /// Bağlantı koparsa rol önbelleği kapatılır (roller her istekte okunur), olaylar yalnızca yerelde iletilir
    /// ve yeniden bağlanılır.
    /// </summary>
    public class RoleChangeListener : BackgroundService
    {
        private readonly CurrentUser _roles;
        private readonly HubRelay _relay;
        private readonly IConfiguration _config;
        private readonly ILogger<RoleChangeListener> _log;

        public RoleChangeListener(CurrentUser roles, HubRelay relay, IConfiguration config, ILogger<RoleChangeListener> log)
        {
            _roles = roles;
            _relay = relay;
            _config = config;
            _log = log;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var relay = _relay.ProcessAsync(stoppingToken);
            await ListenAsync(stoppingToken);
            await relay;
        }

        private async Task ListenAsync(CancellationToken stoppingToken)
        {
            var delay = TimeSpan.FromSeconds(1);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var cs = new NpgsqlConnectionStringBuilder(_config.GetConnectionString("DefaultConnection"))
                    {
                        // Ayrılmış, havuza dönmeyen bağlantı; boşta beklerken kopukluk KeepAlive ile fark edilir
                        Pooling = false,
                        KeepAlive = 30,
                    };
                    await using var conn = new NpgsqlConnection(cs.ConnectionString);
                    await conn.OpenAsync(stoppingToken);
                    conn.Notification += (_, e) =>
                    {
                        if (e.Channel == HubRelay.NotifyChannel) _relay.Received(e.Payload);
                        else if (int.TryParse(e.Payload, out var userId)) _roles.Invalidate(userId);
                        else _roles.ListeningStarted(); // tanınmayan haber: hepsini baştan oku
                    };
                    await using (var cmd = new NpgsqlCommand($"LISTEN {CurrentUser.NotifyChannel}; LISTEN {HubRelay.NotifyChannel}", conn))
                        await cmd.ExecuteNonQueryAsync(stoppingToken);

                    _roles.ListeningStarted();
                    _relay.ListeningStarted();
                    delay = TimeSpan.FromSeconds(1);
                    while (!stoppingToken.IsCancellationRequested)
                        await conn.WaitAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception e)
                {
                    _log.LogWarning(e, "Rol değişikliği dinlenemiyor; roller her istekte veritabanından okunacak");
                }
                finally
                {
                    _relay.ListeningStopped();
                    _roles.ListeningStopped();
                }

                try { await Task.Delay(delay, stoppingToken); } catch (OperationCanceledException) { break; }
                delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 30));
            }
        }
    }
}
