using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;

namespace Karalevha.API.Tests;

/// <summary>Özel mesajlar: yalnızca iki taraf görür, canlı gelir, okunma ve şikâyet</summary>
[Collection(ApiCollection.Name)]
public class DirectMessageTests(ApiFactory api)
{
    private static async Task<Response> Say(TestClient from, TestClient to, string text)
    {
        // Yavaş mod 1 saniye: art arda gönderimlerde bekle
        for (var i = 0; ; i++)
        {
            var res = await from.Post($"/api/mesajlar/{to.Username}", new { content = text });
            if (res.Code != 429 || i > 20) return res;
            await Task.Delay(100);
        }
    }

    [Fact]
    public async Task Mesajlasilir_okunmamis_sayilir_acinca_okunur()
    {
        var a = await TestClient.Register(api);
        var b = await TestClient.Register(api);

        Assert.True((await Say(a, b, "selam")).Ok);
        Assert.True((await Say(a, b, "yarın atölyede misin?")).Ok);
        Assert.Equal(2, (await b.Get("/api/mesajlar/okunmamis"))["count"].GetValue<int>());

        var convs = (await b.Get("/api/mesajlar")).Array;
        var conv = Assert.Single(convs);
        Assert.Equal(a.Username, conv!["partner"]!["username"]!.GetValue<string>());
        Assert.Equal(2, conv["unread"]!.GetValue<int>());
        Assert.Equal("yarın atölyede misin?", conv["lastMessage"]!["content"]!.GetValue<string>());

        var thread = await b.Get($"/api/mesajlar/{a.Username}");
        Assert.Equal(new[] { "selam", "yarın atölyede misin?" }, thread["items"].AsArray().Select(m => m!["content"]!.GetValue<string>()));
        Assert.Equal(0, (await b.Get("/api/mesajlar/okunmamis"))["count"].GetValue<int>());

        Assert.True((await Say(b, a, "evet")).Ok);
        var fromA = await a.Get($"/api/mesajlar/{b.Username}");
        Assert.Equal(3, fromA["items"].AsArray().Count);
        Assert.NotNull(fromA["items"].AsArray()[0]!["readAt"]); // b okudu
    }

    [Fact]
    public async Task Baskasinin_konusmasi_gorulmez_silinmez()
    {
        var a = await TestClient.Register(api);
        var b = await TestClient.Register(api);
        var c = await TestClient.Register(api);
        var sent = await Say(a, b, "gizli plan");
        var id = sent["id"].GetValue<int>();

        Assert.Empty((await c.Get($"/api/mesajlar/{a.Username}"))["items"].AsArray()); // c yalnızca kendi konuşmasını görür
        Assert.Empty((await c.Get("/api/mesajlar")).Array);
        Assert.Equal(404, (await c.Delete($"/api/mesajlar/mesaj/{id}")).Code);
        Assert.Equal(404, (await b.Delete($"/api/mesajlar/mesaj/{id}")).Code); // alıcı da silemez, yalnızca gönderen
        Assert.True((await a.Delete($"/api/mesajlar/mesaj/{id}")).Ok);
        Assert.Empty((await b.Get($"/api/mesajlar/{a.Username}"))["items"].AsArray());
    }

    [Fact]
    public async Task Gecersiz_mesajlar_reddedilir()
    {
        var a = await TestClient.Register(api);
        var b = await TestClient.Register(api);
        Assert.Equal(400, (await a.Post($"/api/mesajlar/{a.Username}", new { content = "ben" })).Code);
        Assert.Equal(400, (await a.Post($"/api/mesajlar/{b.Username}", new { content = "   " })).Code);
        Assert.Equal(400, (await a.Post($"/api/mesajlar/{b.Username}", new { content = new string('x', 2001) })).Code);
        Assert.Equal(404, (await a.Post("/api/mesajlar/boyle_biri_yok", new { content = "x" })).Code);
        Assert.Equal(401, (await TestClient.Guest(api).Get("/api/mesajlar")).Code);
        Assert.True((await a.Post($"/api/mesajlar/{b.Username}", new { content = "bir" })).Ok);
        Assert.Equal(429, (await a.Post($"/api/mesajlar/{b.Username}", new { content = "iki" })).Code); // yavaş mod
    }

    [Fact]
    public async Task Mesaj_baska_ornekteki_sekmeye_canli_ulasir()
    {
        var a = await TestClient.Register(api);
        var b = await TestClient.Register(api);
        using var second = api.SecondInstance();
        var relay = second.Service<Karalevha.API.Services.HubRelay>();
        for (var i = 0; i < 100 && !relay.IsListening; i++) await Task.Delay(50);

        var got = new ConcurrentQueue<string>();
        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(second.Server.BaseAddress, "notificationhub"), o =>
            {
                o.HttpMessageHandlerFactory = _ => second.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult(b.SessionToken);
            }).Build();
        connection.On<JsonElement>("OzelMesaj", e => got.Enqueue(e.GetProperty("message").GetProperty("content").GetString()!));
        await connection.StartAsync();

        Assert.True((await Say(a, b, "canlı mı?")).Ok); // A örneğinde
        var until = DateTime.UtcNow.AddSeconds(5);
        while (got.IsEmpty && DateTime.UtcNow < until) await Task.Delay(50);
        Assert.Contains("canlı mı?", got);
    }

    [Fact]
    public async Task Yalnizca_alici_bildirir_yonetici_bildirileni_kaldirir()
    {
        var a = await TestClient.Register(api);
        var b = await TestClient.Register(api);
        var c = await TestClient.Register(api);
        var admin = await TestClient.Admin(api);
        var id = (await Say(a, b, "hakaret içeren mesaj"))["id"].GetValue<int>();
        var other = (await Say(a, c, "normal mesaj"))["id"].GetValue<int>();

        Assert.Equal(404, (await c.Post("/api/sikayetler", new { targetType = "dm", targetId = id, reason = "taciz" })).Code);
        Assert.Equal(404, (await admin.Delete($"/api/mesajlar/mesaj/{other}")).Code); // bildirilmemiş mesaj yöneticiye kapalı
        Assert.True((await b.Post("/api/sikayetler", new { targetType = "dm", targetId = id, reason = "taciz" })).Ok);

        var reports = (await admin.Get("/api/sikayetler")).Text;
        Assert.Contains("hakaret içeren mesaj", reports);
        Assert.True((await admin.Delete($"/api/mesajlar/mesaj/{id}")).Ok);
        Assert.True((await admin.Post("/api/sikayetler/karar", new { targetType = "dm", targetId = id, status = "kaldirildi" })).Ok);
    }

    [Fact]
    public async Task Hesap_silinince_konusma_gider_disari_aktarilir()
    {
        var a = await TestClient.Register(api);
        var b = await TestClient.Register(api);
        Assert.True((await Say(a, b, "veri-disa-aktarim-mesaji")).Ok);
        var json = await (await b.Raw("/api/auth/verilerim")).Content.ReadAsStringAsync();
        Assert.Contains("veri-disa-aktarim-mesaji", json);

        Assert.True((await a.Post("/api/auth/hesabi-sil", new { password = ApiFactory.Password })).Ok);
        using var db = api.NewDb();
        Assert.False(await db.DirectMessages.AnyAsync(m => m.Content == "veri-disa-aktarim-mesaji"));
        Assert.Empty((await b.Get("/api/mesajlar")).Array);
    }
}
