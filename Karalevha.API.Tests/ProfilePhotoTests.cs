namespace Karalevha.API.Tests;

/// <summary>Profil fotoğrafı ve kişisel bağlantı</summary>
[Collection(ApiCollection.Name)]
public class ProfilePhotoTests(ApiFactory api)
{
    private string PathOf(string url) => api.StoragePath(url.TrimStart('/'));

    [Fact]
    public async Task Fotograf_yuklenir_degisince_eskisi_silinir_kaldirilir()
    {
        var me = await TestClient.Register(api);
        var first = await me.Upload("/api/users/me/fotograf", "photo", "ben.png", TestFiles.Png);
        Assert.True(first.Ok, first.ToString());
        var url1 = first["avatarUrl"].GetValue<string>();
        Assert.Matches(@"^/uploads/avatars/[0-9a-f]{32}\.png$", url1);
        Assert.True(File.Exists(PathOf(url1)));

        // Profilde, akışta ve oturum bilgisinde görünür
        Assert.Equal(url1, (await me.Get($"/api/users/{me.Username}"))["avatarUrl"].GetValue<string>());
        Assert.Equal(url1, (await me.Get("/api/auth/me"))["avatarUrl"].GetValue<string>());
        await me.Post("/api/posts", new { content = "fotoğraflı gönderi" });
        var post = (await me.Get("/api/posts?kapsam=benim&limit=1"))["items"].AsArray()[0]!;
        Assert.Equal(url1, post["user"]!["avatarUrl"]!.GetValue<string>());

        var second = await me.Upload("/api/users/me/fotograf", "photo", "yeni.png", TestFiles.Png);
        var url2 = second["avatarUrl"].GetValue<string>();
        Assert.NotEqual(url1, url2);
        Assert.False(File.Exists(PathOf(url1))); // eskisi depodan gitti

        Assert.True((await me.Delete("/api/users/me/fotograf")).Ok);
        Assert.False(File.Exists(PathOf(url2)));
        Assert.Null((await me.Get($"/api/users/{me.Username}")).Json!["avatarUrl"]);
    }

    [Fact]
    public async Task Resim_olmayan_ya_da_buyuk_dosya_reddedilir()
    {
        var me = await TestClient.Register(api);
        Assert.Equal(400, (await me.Upload("/api/users/me/fotograf", "photo", "kotu.png", TestFiles.Text("<svg onload=alert(1)>"))).Code);
        Assert.Equal(400, (await me.Upload("/api/users/me/fotograf", "photo", "buyuk.png", TestFiles.Png.Concat(new byte[3 * 1024 * 1024]).ToArray())).Code);
        Assert.Equal(401, (await TestClient.Guest(api).Upload("/api/users/me/fotograf", "photo", "x.png", TestFiles.Png)).Code);
    }

    [Fact]
    public async Task Kisisel_baglanti_yalnizca_http_adresi_olabilir()
    {
        var me = await TestClient.Register(api);
        Assert.Equal(400, (await me.Put("/api/users/me", new { bio = "x", website = "javascript:alert(1)" })).Code);
        Assert.Equal(400, (await me.Put("/api/users/me", new { bio = "x", website = "ftp://ornek.com/dosya" })).Code);
        Assert.Equal(400, (await me.Put("/api/users/me", new { bio = "x", website = "https://" + new string('a', 200) + ".com" })).Code);

        var ok = await me.Put("/api/users/me", new { bio = "Maker", website = "github.com/ornek" });
        Assert.True(ok.Ok, ok.ToString());
        Assert.Equal("https://github.com/ornek", ok["website"].GetValue<string>()); // şema eklenir
        Assert.Equal("https://github.com/ornek", (await TestClient.Guest(api).Get($"/api/users/{me.Username}"))["website"].GetValue<string>());

        // Bağlantı verilmeyen güncelleme bağlantıyı silmez; boş yazı siler
        Assert.True((await me.Put("/api/users/me", new { bio = "Maker 2" })).Ok);
        Assert.Equal("https://github.com/ornek", (await me.Get($"/api/users/{me.Username}"))["website"].GetValue<string>());
        Assert.True((await me.Put("/api/users/me", new { bio = "Maker 2", website = "" })).Ok);
        Assert.Null((await me.Get($"/api/users/{me.Username}")).Json!["website"]);
    }

    [Fact]
    public async Task Hesap_silinince_fotograf_da_silinir()
    {
        var me = await TestClient.Register(api);
        var url = (await me.Upload("/api/users/me/fotograf", "photo", "ben.png", TestFiles.Png))["avatarUrl"].GetValue<string>();
        Assert.True((await me.Post("/api/auth/hesabi-sil", new { password = ApiFactory.Password })).Ok);
        Assert.False(File.Exists(PathOf(url)));
    }
}
