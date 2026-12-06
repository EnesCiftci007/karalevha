using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;

namespace Karalevha.API.Tests;

/// <summary>Oba ekranındaki üye listesi ve çevrimiçi durumu</summary>
[Collection(ApiCollection.Name)]
public class ObaMemberListTests(ApiFactory api)
{
    private async Task<(TestClient Owner, TestClient Member, TestClient Outsider, int Oba)> Setup(bool privateOba)
    {
        var owner = await TestClient.Register(api);
        var member = await TestClient.Register(api);
        var outsider = await TestClient.Register(api);
        var created = await owner.Post("/api/obalar", new
        {
            name = "Üye listesi " + Guid.NewGuid().ToString("N")[..5], description = "x", color = "#d4ff3d",
            isPrivate = privateOba, joinPassword = privateOba ? "oba-sifresi" : null,
        });
        Assert.True(created.Ok, created.ToString());
        var oba = created["id"].GetValue<int>();
        Assert.True((await member.Post($"/api/obalar/{oba}/join", new { password = privateOba ? "oba-sifresi" : null })).Ok);
        return (owner, member, outsider, oba);
    }

    private async Task<HubConnection> Connect(TestClient who)
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(api.Server.BaseAddress, "notificationhub"), o =>
            {
                o.HttpMessageHandlerFactory = _ => api.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult(who.SessionToken);
            })
            .Build();
        await connection.StartAsync();
        return connection;
    }

    [Fact]
    public async Task Kurucu_ve_uyeler_listelenir_baglanan_cevrimici_gorunur()
    {
        var (owner, member, outsider, oba) = await Setup(privateOba: false);

        var list = (await outsider.Get($"/api/obachannels/{oba}/uyeler")).Array;
        Assert.Equal(2, list.Count);
        Assert.DoesNotContain(list, p => p!["username"]!.GetValue<string>() == outsider.Username); // üye değil
        Assert.All(list, p => Assert.False(p!["online"]!.GetValue<bool>()));
        Assert.True(list.Single(p => p!["username"]!.GetValue<string>() == owner.Username)!["isOwner"]!.GetValue<bool>());

        // Bildirim bağlantısı açılınca çevrimiçi olur, listede öne geçer
        await using var live = await Connect(member);
        await live.InvokeAsync("Nabiz");
        var after = (await outsider.Get($"/api/obachannels/{oba}/uyeler")).Array;
        Assert.Equal(member.Username, after[0]!["username"]!.GetValue<string>());
        Assert.True(after[0]!["online"]!.GetValue<bool>());

        // Misafir listeyi görür ama çevrimiçi bilgisini görmez
        var guest = (await TestClient.Guest(api).Get($"/api/obachannels/{oba}/uyeler")).Array;
        Assert.All(guest, p => Assert.Null(p!["online"]));

        // İki dakikadan eski görülme çevrimdışı sayılır
        using (var db = api.NewDb())
            await db.Users.Where(u => u.Id == member.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.LastSeenAt, DateTime.UtcNow.AddMinutes(-3)));
        var later = (await outsider.Get($"/api/obachannels/{oba}/uyeler")).Array;
        Assert.False(later.Single(p => p!["username"]!.GetValue<string>() == member.Username)!["online"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Gizli_obanin_uyelerini_disaridan_kimse_goremez()
    {
        var (_, member, outsider, oba) = await Setup(privateOba: true);
        Assert.Equal(403, (await outsider.Get($"/api/obachannels/{oba}/uyeler")).Code);
        Assert.Equal(401, (await TestClient.Guest(api).Get($"/api/obachannels/{oba}/uyeler")).Code);
        Assert.Equal(2, (await member.Get($"/api/obachannels/{oba}/uyeler")).Array.Count);
        Assert.Equal(404, (await member.Get("/api/obachannels/999999/uyeler")).Code);
    }
}
