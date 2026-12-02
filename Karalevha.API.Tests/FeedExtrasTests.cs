using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace Karalevha.API.Tests;

/// <summary>Akış: resimli gönderi, anket, alıntı, kaydetme, medya süzgeci, bahsetme</summary>
[Collection(ApiCollection.Name)]
public class FeedExtrasTests(ApiFactory api)
{
    private static MultipartFormDataContent Form(string? content, IEnumerable<(string Name, byte[] Data)>? images = null,
        IEnumerable<string>? poll = null, int? quote = null)
    {
        var form = new MultipartFormDataContent();
        if (content != null) form.Add(new StringContent(content), "content");
        foreach (var o in poll ?? Array.Empty<string>()) form.Add(new StringContent(o), "pollOptions");
        if (quote != null) form.Add(new StringContent(quote.ToString()!), "quotedPostId");
        foreach (var (name, data) in images ?? Array.Empty<(string, byte[])>())
        {
            var file = new ByteArrayContent(data);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(file, "images", name);
        }
        return form;
    }

    private static int Id(Response r) => r["id"].GetValue<int>();

    [Fact]
    public async Task Resimli_gonderi_yalnizca_gercek_resim_kabul_eder()
    {
        var me = await TestClient.Register(api);
        var ok = await me.PostForm("/api/posts/yeni", Form("Yeni gövde baskısı", new[] { ("a.png", TestFiles.Png), ("b.png", TestFiles.Png) }));
        Assert.True(ok.Ok, ok.ToString());
        var images = ok["images"].AsArray().Select(i => i!.GetValue<string>()).ToList();
        Assert.Equal(2, images.Count);
        Assert.All(images, i => Assert.Matches(@"^/uploads/posts/[0-9a-f]{32}\.png$", i));
        var served = await me.Raw(images[0]);
        Assert.Equal("image/png", served.Content.Headers.ContentType?.MediaType);

        var html = TestFiles.Text("<html><script>alert(1)</script></html>");
        Assert.Equal(400, (await me.PostForm("/api/posts/yeni", Form("x", new[] { ("kotu.png", html) }))).Code);
        Assert.Equal(400, (await me.PostForm("/api/posts/yeni", Form("x", Enumerable.Range(0, 5).Select(i => ($"{i}.png", TestFiles.Png))))).Code);
        Assert.Equal(400, (await me.PostForm("/api/posts/yeni", Form("  "))).Code);

        // Silinince resimler de depodan gider
        Assert.True((await me.Delete($"/api/posts/{Id(ok)}")).Ok);
        Assert.False(File.Exists(api.StoragePath(images[0].TrimStart('/'))));
    }

    [Fact]
    public async Task Ankette_oy_verilir_degistirilir_geri_alinir()
    {
        var me = await TestClient.Register(api);
        var other = await TestClient.Register(api);
        Assert.Equal(400, (await me.PostForm("/api/posts/yeni", Form("Tek seçenek?", poll: new[] { "Evet" }))).Code);
        Assert.Equal(400, (await me.PostForm("/api/posts/yeni", Form("Aynı?", poll: new[] { "PLA", "pla" }))).Code);
        Assert.Equal(400, (await me.PostForm("/api/posts/yeni", Form(null, poll: new[] { "PLA", "PETG" }))).Code); // soru yok

        var post = await me.PostForm("/api/posts/yeni", Form("Hangi filament?", poll: new[] { "PLA", "PETG", "ABS" }));
        Assert.True(post.Ok, post.ToString());
        var id = Id(post);
        Assert.Equal(3, post["poll"]["options"].AsArray().Count);

        Assert.Equal(400, (await other.Post($"/api/posts/{id}/oy", new { option = 3 })).Code);
        Assert.True((await other.Post($"/api/posts/{id}/oy", new { option = 0 })).Ok);
        var changed = await other.Post($"/api/posts/{id}/oy", new { option = 1 });
        Assert.Equal(1, changed["poll"]["mine"].GetValue<int>());
        Assert.True((await me.Post($"/api/posts/{id}/oy", new { option = 1 })).Ok);

        var votes = await me.Post($"/api/posts/{id}/oy", new { option = 1 });
        var petg = votes["poll"]["votes"].AsArray().Single(v => v!["option"]!.GetValue<int>() == 1)!;
        Assert.Equal(2, petg["count"]!.GetValue<int>());
        Assert.DoesNotContain(votes["poll"]["votes"].AsArray(), v => v!["option"]!.GetValue<int>() == 0); // ilk oy taşındı

        var undone = await other.Delete($"/api/posts/{id}/oy");
        Assert.Null(undone["poll"]["mine"]);
        Assert.Equal(404, (await other.Post("/api/posts/999999/oy", new { option = 0 })).Code);
    }

    [Fact]
    public async Task Alinti_yazara_haber_verir_asil_silinince_bosalir()
    {
        var author = await TestClient.Register(api);
        var quoter = await TestClient.Register(api);
        var original = await author.Post("/api/posts", new { content = "Asıl gönderi" });
        var oid = original["id"].GetValue<int>();

        var quote = await quoter.PostForm("/api/posts/yeni", Form("Buna katılıyorum", quote: oid));
        Assert.True(quote.Ok, quote.ToString());
        Assert.Equal("Asıl gönderi", quote["quoted"]["content"].GetValue<string>());
        Assert.Contains("gönderini alıntıladı", (await author.Get("/api/notifications")).Text);
        Assert.Equal(400, (await quoter.PostForm("/api/posts/yeni", Form("x", quote: 999999))).Code);

        Assert.True((await author.Delete($"/api/posts/{oid}")).Ok);
        var feed = (await quoter.Get("/api/posts?kapsam=benim&limit=10"))["items"].AsArray();
        var kept = feed.Single(p => p!["id"]!.GetValue<int>() == Id(quote))!;
        Assert.Null(kept["quoted"]);
    }

    [Fact]
    public async Task Kaydedilenler_yalnizca_kaydedene_gorunur()
    {
        var me = await TestClient.Register(api);
        var other = await TestClient.Register(api);
        var id = (await other.Post("/api/posts", new { content = "Kaydedilecek gönderi" }))["id"].GetValue<int>();

        Assert.True((await me.Post($"/api/posts/{id}/kaydet")).Ok);
        Assert.True((await me.Post($"/api/posts/{id}/kaydet")).Ok); // ikinci kez sorun değil
        var saved = (await me.Get("/api/posts?kapsam=kaydedilen&limit=10"))["items"].AsArray();
        var item = Assert.Single(saved);
        Assert.True(item!["isBookmarked"]!.GetValue<bool>());
        Assert.Empty((await other.Get("/api/posts?kapsam=kaydedilen&limit=10"))["items"].AsArray());
        Assert.Equal(401, (await TestClient.Guest(api).Get("/api/posts?kapsam=kaydedilen&limit=10")).Code);

        Assert.True((await me.Delete($"/api/posts/{id}/kaydet")).Ok);
        Assert.Empty((await me.Get("/api/posts?kapsam=kaydedilen&limit=10"))["items"].AsArray());
    }

    [Fact]
    public async Task Medya_suzgeci_yalnizca_resimli_gonderileri_getirir()
    {
        var me = await TestClient.Register(api);
        await me.Post("/api/posts", new { content = "Yazı gönderisi " + me.Username });
        var withImage = Id(await me.PostForm("/api/posts/yeni", Form("Resimli " + me.Username, new[] { ("r.png", TestFiles.Png) })));
        var media = (await me.Get("/api/posts?kapsam=benim&medya=true&limit=10"))["items"].AsArray();
        Assert.Equal(new[] { withImage }, media.Select(p => p!["id"]!.GetValue<int>()));
    }

    [Fact]
    public async Task Gonderide_bahsedilen_haber_alir()
    {
        var me = await TestClient.Register(api);
        var friend = await TestClient.Register(api);
        Assert.True((await me.Post("/api/posts", new { content = $"@{friend.Username} şuna bak" })).Ok);
        Assert.Contains("bir gönderide senden bahsetti", (await friend.Get("/api/notifications")).Text);
    }

    [Fact]
    public async Task Hesap_silinince_gonderi_resimleri_de_silinir()
    {
        var me = await TestClient.Register(api);
        var post = await me.PostForm("/api/posts/yeni", Form("silinecek", new[] { ("s.png", TestFiles.Png) }));
        var image = post["images"].AsArray()[0]!.GetValue<string>();
        Assert.True(File.Exists(api.StoragePath(image.TrimStart('/'))));
        Assert.True((await me.Post("/api/auth/hesabi-sil", new { password = ApiFactory.Password })).Ok);
        Assert.False(File.Exists(api.StoragePath(image.TrimStart('/'))));
    }
}
