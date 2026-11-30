using System.Collections.Concurrent;
using System.Text.Json;
using Karalevha.API.Services;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Karalevha.API.Tests;

/// <summary>
/// Aynı veritabanını kullanan iki API örneği (A ve B). Tarayıcı B'ye bağlıyken A'da olan her şey (mesaj,
/// bildirim, erişimin kalkması, oturumun kapanması) B'deki bağlantıya da ulaşmalı.
/// </summary>
[Collection(ApiCollection.Name)]
public class MultiInstanceHubTests(ApiFactory api)
{
    private sealed class Live : IAsyncDisposable
    {
        public HubConnection Connection { get; }
        public ConcurrentQueue<string> Messages { get; } = new();
        public ConcurrentQueue<int> Deleted { get; } = new();
        public ConcurrentQueue<int> Revoked { get; } = new();
        public ConcurrentQueue<string> Notifications { get; } = new();
        public volatile bool Closed;

        public Live(HubConnection connection)
        {
            Connection = connection;
            connection.On<JsonElement>("ReceiveMessage", m => Messages.Enqueue(m.GetProperty("content").GetString() ?? ""));
            connection.On<int>("MessageDeleted", id => Deleted.Enqueue(id));
            connection.On<int>("KanalErisimiKalkti", id => Revoked.Enqueue(id));
            connection.On<JsonElement>("Bildirim", n => Notifications.Enqueue(n.GetProperty("text").GetString() ?? ""));
            connection.Closed += _ => { Closed = true; return Task.CompletedTask; };
        }

        public ValueTask DisposeAsync() => Connection.DisposeAsync();
    }

    private static async Task<Live> Connect(ApiFactory instance, string hub, TestClient who)
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(instance.Server.BaseAddress, hub), o =>
            {
                o.HttpMessageHandlerFactory = _ => instance.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult(who.SessionToken);
            })
            .Build();
        var live = new Live(connection);
        await connection.StartAsync();
        return live;
    }

    private static async Task<bool> Eventually(Func<bool> condition, int ms = 5000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(ms);
        while (DateTime.UtcNow < until)
        {
            if (condition()) return true;
            await Task.Delay(50);
        }
        return condition();
    }

    private static async Task WaitListening(ApiFactory instance)
    {
        var relay = instance.Service<HubRelay>();
        for (var i = 0; i < 100 && !relay.IsListening; i++) await Task.Delay(50);
        Assert.True(relay.IsListening, "canlı olay dinleyicisi bağlanmadı");
    }

    private async Task<(ApiFactory B, TestClient Owner, TestClient Member, int Oba, int Public, int Private)> Setup()
    {
        var b = api.SecondInstance();
        await WaitListening(api);
        await WaitListening(b);
        var owner = await TestClient.Register(api);
        var member = await TestClient.Register(api);
        var oba = (await owner.Post("/api/obalar", new { name = "Örnek testi " + Guid.NewGuid().ToString("N")[..5], description = "x", color = "#d4ff3d" }))["id"].GetValue<int>();
        Assert.True((await member.Post($"/api/obalar/{oba}/join", new { })).Ok);
        var channels = (await owner.Get($"/api/obachannels/{oba}")).Json!.AsArray();
        var pub = channels.First(c => !c!["isPrivate"]!.GetValue<bool>())!["id"]!.GetValue<int>();
        var priv = await owner.Post($"/api/obachannels/{oba}", new { name = "gizli-" + Guid.NewGuid().ToString("N")[..5], isPrivate = true, memberIds = new[] { member.Id } });
        Assert.True(priv.Ok, priv.ToString());
        return (b, owner, member, oba, pub, priv["id"].GetValue<int>());
    }

    [Fact]
    public async Task A_da_yazilan_ve_silinen_mesaj_B_ye_bagli_kisiye_ulasir()
    {
        var (b, owner, member, _, pub, _) = await Setup();
        using var _b = b;
        await using var onB = await Connect(b, "chathub", member);
        await onB.Connection.InvokeAsync("JoinChannel", pub.ToString());

        var sent = await owner.Post($"/api/obamessages/{pub}", new { content = "A'dan merhaba" }); // A'da
        Assert.True(sent.Ok, sent.ToString());
        Assert.True(await Eventually(() => onB.Messages.Contains("A'dan merhaba")));
        Assert.Single(onB.Messages, m => m == "A'dan merhaba"); // bir kez

        var id = sent["id"].GetValue<int>();
        Assert.True((await owner.Delete($"/api/obamessages/message/{id}")).Ok);
        Assert.True(await Eventually(() => onB.Deleted.Contains(id)));
    }

    [Fact]
    public async Task Buyuk_mesaj_parcalanip_eksiksiz_ulasir()
    {
        var (b, owner, member, _, pub, _) = await Setup();
        using var _b = b;
        await using var onB = await Connect(b, "chathub", member);
        await using var onA = await Connect(api, "chathub", member);
        await onB.Connection.InvokeAsync("JoinChannel", pub.ToString());
        await onA.Connection.InvokeAsync("JoinChannel", pub.ToString());

        // En büyük mesaj: 2000 karakter, Türkçe harf ve emoji (NOTIFY'ın 8000 bayt sınırını birkaç kat aşar)
        var text = string.Concat(Enumerable.Repeat("ğüşİçö🙂\"<", 2000 / 11)).PadRight(2000, 'ş');
        Assert.True((await owner.Post($"/api/obamessages/{pub}", new { content = text })).Ok);
        Assert.True(await Eventually(() => onB.Messages.Contains(text)));
        Assert.True(await Eventually(() => onA.Messages.Contains(text)));
    }

    [Fact]
    public async Task A_daki_bildirim_B_deki_sekmeye_ulasir()
    {
        var (b, _, member, _, _, _) = await Setup();
        using var _b = b;
        await api.ClearOwnerAsync();
        var founder = await TestClient.Register(api);
        await api.SetRoleAsync(founder.Username, Karalevha.API.Models.Roles.Owner);
        await using var onB = await Connect(b, "notificationhub", member);

        Assert.True((await founder.Post("/api/admin/set-role", new { userId = member.Id, role = "Admin" })).Ok); // A'da
        Assert.True(await Eventually(() => !onB.Notifications.IsEmpty));
    }

    [Fact]
    public async Task A_da_erisim_kalkinca_B_deki_baglanti_cikar()
    {
        var (b, owner, member, _, _, priv) = await Setup();
        using var _b = b;
        await using var onB = await Connect(b, "chathub", member);
        await onB.Connection.InvokeAsync("JoinChannel", priv.ToString());

        var update = await owner.Put($"/api/obachannels/kanal/{priv}", new { name = "gizli-kanal", isPrivate = true, memberIds = Array.Empty<int>() }); // A'da
        Assert.True(update.Ok, update.ToString());
        Assert.True(await Eventually(() => onB.Revoked.Contains(priv)));

        await owner.Post($"/api/obamessages/{priv}", new { content = "artık görmemeli" });
        await Task.Delay(1000);
        Assert.DoesNotContain("artık görmemeli", onB.Messages);
    }

    [Fact]
    public async Task A_da_sifre_degisince_B_deki_baglantilar_kesilir()
    {
        var (b, _, member, _, pub, _) = await Setup();
        using var _b = b;
        await using var chatOnB = await Connect(b, "chathub", member);
        await using var bellOnB = await Connect(b, "notificationhub", member);
        await chatOnB.Connection.InvokeAsync("JoinChannel", pub.ToString());

        Assert.True((await member.Post("/api/auth/sifre-degistir", new { currentPassword = ApiFactory.Password, newPassword = "Yeni-Test-Sifre-2026!" })).Ok); // A'da
        Assert.True(await Eventually(() => chatOnB.Closed && bellOnB.Closed));
    }

    [Fact]
    public void Parcalama_karakterleri_bolmez_ve_sinira_uyar()
    {
        var text = string.Concat(Enumerable.Repeat("a🙂ş", 5000));
        var parts = HubRelay.Split(text);
        Assert.True(parts.Count > 1);
        Assert.Equal(text, string.Concat(parts));
        Assert.All(parts, p => Assert.True(System.Text.Encoding.UTF8.GetByteCount(p) <= HubRelay.ChunkBytes));
        Assert.All(parts, p => Assert.False(char.IsHighSurrogate(p[^1])));
    }
}
