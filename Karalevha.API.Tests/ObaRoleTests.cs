namespace Karalevha.API.Tests;

/// <summary>Oba rolleri: kurucu yönetir, renkli etiket sohbette görünür, iki yetki işler</summary>
[Collection(ApiCollection.Name)]
public class ObaRoleTests(ApiFactory api)
{
    private async Task<(TestClient Owner, TestClient Member, TestClient Other, int Oba, int Channel)> Setup()
    {
        var owner = await TestClient.Register(api);
        var member = await TestClient.Register(api);
        var other = await TestClient.Register(api);
        var oba = (await owner.Post("/api/obalar", new { name = "Rol testi " + Guid.NewGuid().ToString("N")[..5], description = "x", color = "#d4ff3d" }))["id"].GetValue<int>();
        Assert.True((await member.Post($"/api/obalar/{oba}/join", new { })).Ok);
        Assert.True((await other.Post($"/api/obalar/{oba}/join", new { })).Ok);
        // Başkasının (other) açtığı kanal: üye normalde yönetemez
        var ch = await other.Post($"/api/obachannels/{oba}", new { name = "diger-" + Guid.NewGuid().ToString("N")[..5] });
        return (owner, member, other, oba, ch["id"].GetValue<int>());
    }

    private static async Task<int> Role(TestClient owner, int oba, string name, bool channels = false, bool messages = false)
    {
        var r = await owner.Post($"/api/obaroller/{oba}", new { name, color = "#0066ff", manageChannels = channels, manageMessages = messages });
        Assert.True(r.Ok, r.ToString());
        return r["id"].GetValue<int>();
    }

    [Fact]
    public async Task Rolleri_yalnizca_kurucu_yonetir()
    {
        var (owner, member, _, oba, _) = await Setup();
        Assert.Equal(403, (await member.Post($"/api/obaroller/{oba}", new { name = "Ben", color = "#ffffff" })).Code);
        Assert.Equal(400, (await owner.Post($"/api/obaroller/{oba}", new { name = "Renksiz", color = "mavi" })).Code);
        var maker = await Role(owner, oba, "Maker");
        Assert.Equal(400, (await owner.Post($"/api/obaroller/{oba}", new { name = "Maker", color = "#ffffff" })).Code);

        Assert.Equal(403, (await member.Put($"/api/obaroller/{oba}/uye/{member.Id}", new { roleIds = new[] { maker } })).Code);
        var stranger = await TestClient.Register(api);
        Assert.Equal(400, (await owner.Put($"/api/obaroller/{oba}/uye/{stranger.Id}", new { roleIds = new[] { maker } })).Code);

        var otherOba = (await stranger.Post("/api/obalar", new { name = "Başka oba " + Guid.NewGuid().ToString("N")[..5], description = "x", color = "#d4ff3d" }))["id"].GetValue<int>();
        var foreign = await Role(stranger, otherOba, "Yabancı");
        Assert.Equal(400, (await owner.Put($"/api/obaroller/{oba}/uye/{member.Id}", new { roleIds = new[] { foreign } })).Code);

        Assert.True((await owner.Put($"/api/obaroller/{oba}/uye/{member.Id}", new { roleIds = new[] { maker } })).Ok);
        Assert.Contains("sana rol verildi: Maker", (await member.Get("/api/notifications")).Text);
        var list = await member.Get($"/api/obaroller/{oba}");
        Assert.False(list["canManage"].GetValue<bool>());
        var me = list["members"].AsArray().Single(m => m!["userId"]!.GetValue<int>() == member.Id)!;
        Assert.Equal(maker, me["roleIds"]!.AsArray().Single()!.GetValue<int>());
    }

    [Fact]
    public async Task Kanallari_yoneten_rol_her_kanali_yonetir_obadan_ayrilinca_kaybeder()
    {
        var (owner, member, _, oba, ch) = await Setup();
        var body = new { name = "yeni-ad-" + Guid.NewGuid().ToString("N")[..4], isPrivate = false };
        Assert.Equal(403, (await member.Put($"/api/obachannels/kanal/{ch}", body)).Code);

        var mod = await Role(owner, oba, "Moderatör", channels: true);
        Assert.True((await owner.Put($"/api/obaroller/{oba}/uye/{member.Id}", new { roleIds = new[] { mod } })).Ok);
        Assert.True((await member.Put($"/api/obachannels/kanal/{ch}", body)).Ok);
        var listed = (await member.Get($"/api/obachannels/{oba}")).Array.Single(c => c!["id"]!.GetValue<int>() == ch)!;
        Assert.True(listed["canManage"]!.GetValue<bool>());

        // Duyuru kanalına yazabilir
        var news = (await owner.Post($"/api/obachannels/{oba}", new { name = "duyuru-" + Guid.NewGuid().ToString("N")[..4], type = "duyuru" }))["id"].GetValue<int>();
        Assert.True((await member.Post($"/api/obapano/{news}/duyurular", new { title = "Moderatörden", content = "x" })).Ok);

        Assert.True((await member.Post($"/api/obalar/{oba}/leave")).Ok);
        Assert.True((await member.Post($"/api/obalar/{oba}/join", new { })).Ok);
        Assert.Equal(403, (await member.Put($"/api/obachannels/kanal/{ch}", body)).Code); // rolü gitti
    }

    [Fact]
    public async Task Mesajlari_yoneten_rol_baskasinin_mesajini_siler_rol_silinince_kaybeder()
    {
        var (owner, member, other, oba, ch) = await Setup();
        var msg = (await other.Post($"/api/obamessages/{ch}", new { content = "silinecek mesaj" }))["id"].GetValue<int>();
        Assert.Equal(403, (await member.Delete($"/api/obamessages/message/{msg}")).Code);

        var mod = await Role(owner, oba, "Temizlikçi", messages: true);
        Assert.True((await owner.Put($"/api/obaroller/{oba}/uye/{member.Id}", new { roleIds = new[] { mod } })).Ok);
        Assert.True((await member.Delete($"/api/obamessages/message/{msg}")).Ok);

        var msg2 = (await other.Post($"/api/obamessages/{ch}", new { content = "ikinci" }))["id"].GetValue<int>();
        Assert.True((await owner.Delete($"/api/obaroller/rol/{mod}")).Ok);
        Assert.Equal(403, (await member.Delete($"/api/obamessages/message/{msg2}")).Code);
    }

    [Fact]
    public async Task Sohbette_en_ust_rol_etiketi_gorunur()
    {
        var (owner, member, _, oba, ch) = await Setup();
        var low = await Role(owner, oba, "Maker");
        var high = await Role(owner, oba, "Baş mühendis"); // sonra açılan üstte
        Assert.True((await owner.Put($"/api/obaroller/{oba}/uye/{member.Id}", new { roleIds = new[] { low, high } })).Ok);

        var sent = await member.Post($"/api/obamessages/{ch}", new { content = "rollü mesaj" });
        Assert.Equal("Baş mühendis", sent["user"]["role"]!["name"]!.GetValue<string>());
        var history = (await owner.Get($"/api/obamessages/{ch}")).Array.Single(m => m!["content"]!.GetValue<string>() == "rollü mesaj")!;
        Assert.Equal("#0066ff", history["user"]!["role"]!["color"]!.GetValue<string>());

        // Sıra değişince en üstteki değişir
        Assert.True((await owner.Put($"/api/obaroller/rol/{low}", new { name = "Maker", color = "#10b981", position = 2 })).Ok);
        var again = (await owner.Get($"/api/obamessages/{ch}")).Array.Single(m => m!["content"]!.GetValue<string>() == "rollü mesaj")!;
        Assert.Equal("Maker", again["user"]!["role"]!["name"]!.GetValue<string>());
    }
}
