using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Karalevha.API.Tests;

/// <summary>Masa (kanal grubu) ve kanal bazında rol izinleri: göster, salt okunur, gizle</summary>
[Collection(ApiCollection.Name)]
public class ChannelRoleRuleTests(ApiFactory api)
{
    private async Task<(TestClient Owner, TestClient Member, int Oba, int Role)> Setup()
    {
        var owner = await TestClient.Register(api);
        var member = await TestClient.Register(api);
        var oba = (await owner.Post("/api/obalar", new { name = "Kural testi " + Guid.NewGuid().ToString("N")[..5], description = "x", color = "#d4ff3d" }))["id"].GetValue<int>();
        Assert.True((await member.Post($"/api/obalar/{oba}/join", new { })).Ok);
        var role = (await owner.Post($"/api/obaroller/{oba}", new { name = "Ekip", color = "#ff8800" }))["id"].GetValue<int>();
        Assert.True((await owner.Put($"/api/obaroller/{oba}/uye/{member.Id}", new { roleIds = new[] { role } })).Ok);
        return (owner, member, oba, role);
    }

    private static async Task<int> Channel(TestClient owner, int oba, bool isPrivate = false, string? desk = null)
    {
        var res = await owner.Post($"/api/obachannels/{oba}", new { name = "k-" + Guid.NewGuid().ToString("N")[..6], isPrivate, desk });
        Assert.True(res.Ok, res.ToString());
        return res["id"].GetValue<int>();
    }

    private static Task<Response> Rules(TestClient who, int ch, int role, string? mode) =>
        who.Put($"/api/obachannels/kanal/{ch}/roller", new { rules = new[] { new { roleId = role, mode } } });

    private static async Task<bool> Sees(TestClient who, int oba, int ch) =>
        (await who.Get($"/api/obachannels/{oba}")).Array.Any(c => c!["id"]!.GetValue<int>() == ch);

    [Fact]
    public async Task Masa_kaydedilir_ve_listelenir()
    {
        var (owner, member, oba, _) = await Setup();
        var ch = await Channel(owner, oba, desk: "  Mekanik   ekip ");
        var listed = (await member.Get($"/api/obachannels/{oba}")).Array.Single(c => c!["id"]!.GetValue<int>() == ch)!;
        Assert.Equal("Mekanik ekip", listed["desk"]!.GetValue<string>());

        Assert.True((await owner.Put($"/api/obachannels/kanal/{ch}", new { name = "mekanik", isPrivate = false, desk = "" })).Ok);
        Assert.Null((await member.Get($"/api/obachannels/{oba}")).Array.Single(c => c!["id"]!.GetValue<int>() == ch)!["desk"]);
    }

    [Fact]
    public async Task Gizle_kanali_saklar_salt_okunur_yazdirmaz_goster_gizliyi_acar()
    {
        var (owner, member, oba, role) = await Setup();
        var open = await Channel(owner, oba);
        var secret = await Channel(owner, oba, isPrivate: true);

        Assert.Equal(403, (await Rules(member, open, role, "gizle")).Code); // kanalı yönetmiyor
        Assert.Equal(400, (await Rules(owner, open, role, "sahip")).Code);

        // Gizle
        Assert.True((await Rules(owner, open, role, "gizle")).Ok);
        Assert.False(await Sees(member, oba, open));
        Assert.Equal(403, (await member.Get($"/api/obamessages/{open}")).Code);
        Assert.True(await Sees(owner, oba, open)); // kurucu etkilenmez

        // Salt okunur
        Assert.True((await Rules(owner, open, role, "salt-okunur")).Ok);
        Assert.True(await Sees(member, oba, open));
        Assert.True((await member.Get($"/api/obamessages/{open}")).Ok);
        Assert.Equal(403, (await member.Post($"/api/obamessages/{open}", new { content = "yazamam" })).Code);

        // Göster: gizli kanal açılır
        Assert.False(await Sees(member, oba, secret));
        Assert.True((await Rules(owner, secret, role, "goster")).Ok);
        Assert.True(await Sees(member, oba, secret));
        Assert.True((await member.Post($"/api/obamessages/{secret}", new { content = "artık buradayım" })).Ok);

        // Kural kaldırılınca eski hâl
        Assert.True((await Rules(owner, secret, role, null)).Ok);
        Assert.False(await Sees(member, oba, secret));
    }

    [Fact]
    public async Task Rollerden_biri_goster_derse_o_kazanir_bahsetme_gizlenene_gitmez()
    {
        var (owner, member, oba, role) = await Setup();
        var second = (await owner.Post($"/api/obaroller/{oba}", new { name = "Misafir", color = "#888888" }))["id"].GetValue<int>();
        var ch = await Channel(owner, oba);
        Assert.True((await owner.Put($"/api/obachannels/kanal/{ch}/roller", new
        {
            rules = new[] { new { roleId = role, mode = "goster" }, new { roleId = second, mode = "gizle" } },
        })).Ok);
        Assert.True((await owner.Put($"/api/obaroller/{oba}/uye/{member.Id}", new { roleIds = new[] { role, second } })).Ok);
        Assert.True(await Sees(member, oba, ch));

        // Yalnızca "gizle" rolü kalınca bahsetme bildirimi gitmez
        Assert.True((await owner.Put($"/api/obaroller/{oba}/uye/{member.Id}", new { roleIds = new[] { second } })).Ok);
        Assert.True((await owner.Post($"/api/obamessages/{ch}", new { content = $"@{member.Username} bunu görmemelisin" })).Ok);
        Assert.DoesNotContain("senden bahsetti", (await member.Get("/api/notifications")).Text);
    }

    [Fact]
    public async Task Rolle_gizlenen_kanali_dinleyen_baglanti_cikarilir()
    {
        var (owner, member, oba, role) = await Setup();
        var ch = await Channel(owner, oba);
        var revoked = new ConcurrentQueue<int>();
        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(api.Server.BaseAddress, "chathub"), o =>
            {
                o.HttpMessageHandlerFactory = _ => api.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult(member.SessionToken);
            }).Build();
        connection.On<int>("KanalErisimiKalkti", id => revoked.Enqueue(id));
        await connection.StartAsync();
        await connection.InvokeAsync("JoinChannel", ch.ToString());

        Assert.True((await Rules(owner, ch, role, "gizle")).Ok);
        var until = DateTime.UtcNow.AddSeconds(5);
        while (revoked.IsEmpty && DateTime.UtcNow < until) await Task.Delay(50);
        Assert.Contains(ch, revoked);
    }
}
