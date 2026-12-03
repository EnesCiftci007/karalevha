namespace Karalevha.API.Tests;

/// <summary>Rozetler: yalnızca kulüp yöneticileri verir; profilde ve gönderide görünür</summary>
[Collection(ApiCollection.Name)]
public class BadgeTests(ApiFactory api)
{
    [Fact]
    public async Task Rozeti_yonetici_verir_profilde_ve_gonderide_gorunur()
    {
        var admin = await TestClient.Admin(api);
        var member = await TestClient.Register(api);
        Assert.Equal(403, (await member.Put($"/api/admin/rozet/{member.Id}", new { badge = "Kral" })).Code);
        Assert.Equal(400, (await admin.Put($"/api/admin/rozet/{member.Id}", new { badge = new string('x', 25) })).Code);

        var res = await admin.Put($"/api/admin/rozet/{member.Id}", new { badge = "  Mentor  " });
        Assert.True(res.Ok, res.ToString());
        Assert.Equal("Mentor", res["badge"].GetValue<string>());
        Assert.Contains((await member.Get("/api/notifications")).Array, n => n!["text"]!.GetValue<string>() == "Kulüp yöneticileri sana \"Mentor\" rozetini verdi.");

        Assert.Equal("Mentor", (await TestClient.Guest(api).Get($"/api/users/{member.Username}"))["badge"].GetValue<string>());
        await member.Post("/api/posts", new { content = "rozetli gönderi" });
        var post = (await member.Get("/api/posts?kapsam=benim&limit=1"))["items"].AsArray()[0]!;
        Assert.Equal("Mentor", post["user"]!["badge"]!.GetValue<string>());

        Assert.True((await admin.Put($"/api/admin/rozet/{member.Id}", new { badge = "" })).Ok);
        Assert.Null((await member.Get($"/api/users/{member.Username}")).Json!["badge"]);
    }
}
