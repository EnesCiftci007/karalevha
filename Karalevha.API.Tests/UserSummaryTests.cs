namespace Karalevha.API.Tests;

/// <summary>Küçük profil kartı: özet bilgiler, gizli alan yok</summary>
[Collection(ApiCollection.Name)]
public class UserSummaryTests(ApiFactory api)
{
    [Fact]
    public async Task Ozet_sayilari_verir_eposta_gibi_alanlari_vermez()
    {
        var me = await TestClient.Register(api);
        var fan = await TestClient.Register(api);
        var post = (await me.Post("/api/posts", new { content = "özet testi" }))["id"].GetValue<int>();
        Assert.True((await fan.Post($"/api/begeni/post/{post}")).Ok);
        Assert.True((await fan.Post($"/api/users/{me.Username}/follow")).Ok);
        await me.Put("/api/users/me", new { bio = "Robot yapıyorum" });

        var s = await TestClient.Guest(api).Get($"/api/users/{me.Username.ToUpperInvariant()}/ozet");
        Assert.True(s.Ok, s.ToString());
        Assert.Equal(me.Username, s["username"].GetValue<string>());
        Assert.Equal("Robot yapıyorum", s["bio"].GetValue<string>());
        Assert.Equal(1, s["postCount"].GetValue<int>());
        Assert.Equal(1, s["likesReceived"].GetValue<int>());
        Assert.Equal(1, s["followerCount"].GetValue<int>());
        Assert.DoesNotContain("example.test", s.Text); // e-posta yok
        Assert.Equal(404, (await TestClient.Guest(api).Get("/api/users/boyle_biri_yok/ozet")).Code);
    }
}
