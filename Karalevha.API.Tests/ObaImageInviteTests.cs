namespace Karalevha.API.Tests;

/// <summary>Oba resmi, kapak görseli ve kullanıcı adıyla davet</summary>
[Collection(ApiCollection.Name)]
public class ObaImageInviteTests(ApiFactory api)
{
    private async Task<(TestClient Owner, int Oba)> NewOba(bool isPrivate = false)
    {
        var owner = await TestClient.Register(api);
        var res = await owner.Post("/api/obalar", new
        {
            name = "Görsel testi " + Guid.NewGuid().ToString("N")[..5], description = "x", color = "#d4ff3d",
            isPrivate, joinPassword = isPrivate ? "gizli-sifre" : null,
        });
        Assert.True(res.Ok, res.ToString());
        return (owner, res["id"].GetValue<int>());
    }

    [Fact]
    public async Task Kurucu_resim_ve_kapak_yukler_eskisi_silinir()
    {
        var (owner, oba) = await NewOba();
        var member = await TestClient.Register(api);
        Assert.Equal(403, (await member.Upload($"/api/obalar/{oba}/gorsel?tur=resim", "image", "r.png", TestFiles.Png)).Code);
        Assert.Equal(400, (await owner.Upload($"/api/obalar/{oba}/gorsel?tur=arka", "image", "r.png", TestFiles.Png)).Code);
        Assert.Equal(400, (await owner.Upload($"/api/obalar/{oba}/gorsel?tur=resim", "image", "r.png", TestFiles.Text("<svg/>"))).Code);

        var first = (await owner.Upload($"/api/obalar/{oba}/gorsel?tur=resim", "image", "r.png", TestFiles.Png))["imagePath"].GetValue<string>();
        var banner = (await owner.Upload($"/api/obalar/{oba}/gorsel?tur=kapak", "image", "k.png", TestFiles.Png))["bannerPath"].GetValue<string>();
        var listed = (await member.Get("/api/obalar")).Array.Single(o => o!["id"]!.GetValue<int>() == oba)!;
        Assert.Equal(first, listed["imagePath"]!.GetValue<string>());
        Assert.Equal(banner, listed["bannerPath"]!.GetValue<string>());

        var second = (await owner.Upload($"/api/obalar/{oba}/gorsel?tur=resim", "image", "r2.png", TestFiles.Png))["imagePath"].GetValue<string>();
        Assert.False(File.Exists(api.StoragePath(first.TrimStart('/'))));
        Assert.True((await owner.Delete($"/api/obalar/{oba}/gorsel?tur=resim")).Ok);
        Assert.False(File.Exists(api.StoragePath(second.TrimStart('/'))));

        // Oba silinince kapak da gider
        Assert.True((await owner.Delete($"/api/obalar/{oba}")).Ok);
        Assert.False(File.Exists(api.StoragePath(banner.TrimStart('/'))));
    }

    [Fact]
    public async Task Kullanici_adiyla_davet_edilen_baglantiyla_katilir()
    {
        var (owner, oba) = await NewOba(isPrivate: true);
        var friend = await TestClient.Register(api);
        var member = await TestClient.Register(api);

        Assert.Equal(403, (await member.Post($"/api/obalar/{oba}/davet-et", new { username = friend.Username })).Code);
        Assert.Equal(404, (await owner.Post($"/api/obalar/{oba}/davet-et", new { username = "boyle_biri_yok" })).Code);
        Assert.Equal(400, (await owner.Post($"/api/obalar/{oba}/davet-et", new { username = owner.Username })).Code);

        Assert.True((await owner.Post($"/api/obalar/{oba}/davet-et", new { username = "@" + friend.Username })).Ok);
        Assert.True((await owner.Post($"/api/obalar/{oba}/davet-et", new { username = friend.Username })).Ok); // ikinci kez bildirim yok
        var notes = (await friend.Get("/api/notifications")).Array.Where(n => n!["text"]!.GetValue<string>().Contains("obasına davet etti")).ToList();
        var note = Assert.Single(notes)!;
        var code = note["link"]!.GetValue<string>().Split('/').Last();

        Assert.True((await friend.Post($"/api/obalar/davet/{code}/katil")).Ok); // gizli obaya şifresiz
        Assert.Equal(400, (await owner.Post($"/api/obalar/{oba}/davet-et", new { username = friend.Username })).Code); // artık üye
    }
}
