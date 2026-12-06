namespace Karalevha.API.Tests;

/// <summary>Etkinlik ve atölye artık E-Oba kanallarında: kanal kuralıyla kim görür, kim açar, kim yönetir</summary>
[Collection(ApiCollection.Name)]
public class EventWorkshopChannelTests(ApiFactory api)
{
    private async Task<(TestClient Owner, TestClient Member, TestClient Outsider, int Oba)> Setup(bool privateOba = false)
    {
        var owner = await TestClient.Register(api);
        var member = await TestClient.Register(api);
        var outsider = await TestClient.Register(api);
        var created = await owner.Post("/api/obalar", new
        {
            name = "Kanal testi " + Guid.NewGuid().ToString("N")[..5], description = "x", color = "#d4ff3d",
            isPrivate = privateOba, joinPassword = privateOba ? "oba-sifresi" : null,
        });
        Assert.True(created.Ok, created.ToString());
        var oba = created["id"].GetValue<int>();
        Assert.True((await member.Post($"/api/obalar/{oba}/join", new { password = privateOba ? "oba-sifresi" : null })).Ok);
        return (owner, member, outsider, oba);
    }

    private static async Task<int> Channel(TestClient who, int oba, string type)
    {
        var res = await who.Post($"/api/obachannels/{oba}", new { name = type + "-" + Guid.NewGuid().ToString("N")[..5], type });
        Assert.True(res.Ok, res.ToString());
        return res["id"].GetValue<int>();
    }

    private static object Event(string title, int days = 3) =>
        new { title, location = "Atölye", startsAt = DateTime.UtcNow.Date.AddDays(days).AddHours(15) };

    private static DateTime At(int hour) => DateTime.UtcNow.Date.AddDays(2).AddHours(hour);

    [Fact]
    public async Task Etkinlik_kanalinda_uyeler_etkinlik_acar_disaridaki_katilir_ama_acamaz()
    {
        var (owner, member, outsider, oba) = await Setup();
        var ch = await Channel(owner, oba, "etkinlik");

        var created = await member.Post($"/api/etkinlik/kanal/{ch}", Event("Lehim atölyesi"));
        Assert.True(created.Ok, created.ToString());
        var id = created["id"].GetValue<int>();
        Assert.Equal(ch, created["channelId"].GetValue<int>());
        Assert.Equal(403, (await outsider.Post($"/api/etkinlik/kanal/{ch}", Event("Ben de"))).Code); // üye değil

        var list = await outsider.Get($"/api/etkinlik/kanal/{ch}"); // açık oba: herkes okur
        Assert.True(list.Ok, list.ToString());
        Assert.False(list["canWrite"].GetValue<bool>());
        Assert.Single(list["items"].AsArray());
        Assert.True((await outsider.Post($"/api/etkinlik/{id}/katil")).Ok);

        // Açık obanın açık kanalındaki etkinlik genel listede ve aramada görünür, obasına bağlantı verir
        var everyone = await TestClient.Guest(api).Get("/api/etkinlik?take=100");
        Assert.Contains("Lehim atölyesi", everyone.Text);
        Assert.Contains(everyone.Array, e => e!["id"]!.GetValue<int>() == id && e["obaId"]!.GetValue<int>() == oba);

        // Açan ya da kanalı yöneten düzenler; başkası düzenleyemez
        Assert.Equal(403, (await outsider.Put($"/api/etkinlik/{id}", Event("Değişti"))).Code);
        Assert.True((await owner.Put($"/api/etkinlik/{id}", Event("Lehim atölyesi (ertelendi)", 4))).Ok); // oba kurucusu
        Assert.Contains("zamanı değişti", (await outsider.Get("/api/notifications")).Text);
        Assert.True((await member.Delete($"/api/etkinlik/{id}")).Ok);
        Assert.Empty((await owner.Get($"/api/etkinlik/kanal/{ch}"))["items"].AsArray());
    }

    [Fact]
    public async Task Gizli_obanin_etkinligini_ve_atolyesini_disaridan_kimse_goremez()
    {
        var (owner, member, outsider, oba) = await Setup(privateOba: true);
        var events = await Channel(owner, oba, "etkinlik");
        var workshop = await Channel(owner, oba, "atolye");
        var ev = await member.Post($"/api/etkinlik/kanal/{events}", Event("Gizli toplantı"));
        Assert.True(ev.Ok, ev.ToString());
        var eq = await owner.Post("/api/atolye/ekipman", new { name = "Gizli yazıcı", kind = "yazici", status = "hazir", channelId = workshop });
        Assert.True(eq.Ok, eq.ToString());

        Assert.Equal(403, (await outsider.Get($"/api/etkinlik/kanal/{events}")).Code);
        Assert.Equal(403, (await outsider.Get($"/api/etkinlik/{ev["id"].GetValue<int>()}")).Code);
        Assert.Equal(403, (await outsider.Post($"/api/etkinlik/{ev["id"].GetValue<int>()}/katil")).Code);
        Assert.Equal(403, (await outsider.Get($"/api/atolye/ekipman?kanal={workshop}")).Code);
        Assert.Equal(403, (await outsider.Get($"/api/atolye/rezervasyon?kanal={workshop}")).Code);
        Assert.DoesNotContain("Gizli yazıcı", (await outsider.Get("/api/atolye/ekipman")).Text);
        Assert.DoesNotContain("Gizli toplantı", (await outsider.Get("/api/etkinlik?take=100")).Text);
        Assert.DoesNotContain("Gizli toplantı", (await outsider.Get("/api/search?q=Gizli%20toplant")).Text);

        // Yanlış türdeki kanal kabul edilmez
        Assert.Equal(404, (await owner.Get($"/api/etkinlik/kanal/{workshop}")).Code);
        Assert.Equal(404, (await owner.Get($"/api/atolye/ekipman?kanal={events}")).Code);
    }

    [Fact]
    public async Task Atolye_kanalinda_ekipmani_yonetenler_ekler_uyeler_rezerve_eder()
    {
        var (owner, member, outsider, oba) = await Setup();
        var ch = await Channel(owner, oba, "atolye");

        Assert.Equal(403, (await member.Post("/api/atolye/ekipman", new { name = "Yazıcı", kind = "yazici", status = "hazir", channelId = ch })).Code);
        var eq = await owner.Post("/api/atolye/ekipman", new { name = "Bambu A1", kind = "yazici", status = "hazir", channelId = ch });
        Assert.True(eq.Ok, eq.ToString());
        var eqId = eq["id"].GetValue<int>();

        var list = await member.Get($"/api/atolye/ekipman?kanal={ch}");
        Assert.True(list.Ok);
        Assert.True(list["canWrite"].GetValue<bool>());
        Assert.False(list["canManage"].GetValue<bool>());
        Assert.Single(list["items"].AsArray());
        Assert.DoesNotContain("Bambu A1", (await member.Get("/api/atolye/ekipman")).Text); // eski genel liste

        Assert.Equal(403, (await outsider.Post("/api/atolye/rezervasyon", new { equipmentId = eqId, startsAt = At(10), endsAt = At(12) })).Code);
        var res = await member.Post("/api/atolye/rezervasyon", new { equipmentId = eqId, startsAt = At(10), endsAt = At(12) });
        Assert.True(res.Ok, res.ToString());
        Assert.Equal(409, (await owner.Post("/api/atolye/rezervasyon", new { equipmentId = eqId, startsAt = At(11), endsAt = At(13) })).Code);

        var cal = await outsider.Get($"/api/atolye/rezervasyon?kanal={ch}&from={At(0):o}&to={At(24):o}");
        Assert.True(cal.Ok, cal.ToString());
        Assert.Single(cal.Array);

        Assert.Equal(403, (await member.Put($"/api/atolye/ekipman/{eqId}", new { name = "X", kind = "yazici", status = "bakimda" })).Code);
        Assert.True((await owner.Put($"/api/atolye/ekipman/{eqId}", new { name = "Bambu A1", kind = "yazici", status = "hazir" })).Ok);

        // Kanalı yöneten başkasının rezervasyonunu iptal eder, sahibi haber alır
        Assert.True((await owner.Delete($"/api/atolye/rezervasyon/{res["id"].GetValue<int>()}")).Ok);
        Assert.Contains("iptal edildi", (await member.Get("/api/notifications")).Text);
        Assert.True((await owner.Delete($"/api/atolye/ekipman/{eqId}")).Ok);
    }

    [Fact]
    public async Task Yonetici_eski_etkinligi_ve_ekipmani_kanala_tasir_kanal_silinince_gider()
    {
        var admin = await TestClient.Admin(api);
        var (owner, member, _, oba) = await Setup();
        var events = await Channel(owner, oba, "etkinlik");
        var workshop = await Channel(owner, oba, "atolye");

        var legacy = await member.Post("/api/etkinlik", Event("Eski etkinlik"));
        Assert.True(legacy.Ok, legacy.ToString());
        var legacyId = legacy["id"].GetValue<int>();
        Assert.Equal(403, (await member.Post($"/api/etkinlik/{legacyId}/kanala-tasi", new { channelId = events })).Code);
        Assert.Equal(404, (await admin.Post($"/api/etkinlik/{legacyId}/kanala-tasi", new { channelId = workshop })).Code);
        Assert.True((await admin.Post($"/api/etkinlik/{legacyId}/kanala-tasi", new { channelId = events })).Ok);
        Assert.Contains("Eski etkinlik", (await member.Get($"/api/etkinlik/kanal/{events}")).Text);

        var eq = await admin.Post("/api/atolye/ekipman", new { name = "Eski lehim " + Guid.NewGuid().ToString("N")[..4], kind = "lehim", status = "hazir" });
        Assert.True(eq.Ok, eq.ToString());
        var eqId = eq["id"].GetValue<int>();
        Assert.True((await admin.Post($"/api/atolye/ekipman/{eqId}/kanala-tasi", new { channelId = workshop })).Ok);
        Assert.Single((await member.Get($"/api/atolye/ekipman?kanal={workshop}"))["items"].AsArray());
        Assert.Equal(400, (await admin.Post($"/api/atolye/ekipman/{eqId}/kanala-tasi", new { channelId = workshop })).Code);

        Assert.True((await owner.Delete($"/api/obachannels/kanal/{events}")).Ok);
        Assert.Equal(404, (await member.Get($"/api/etkinlik/{legacyId}")).Code);
        Assert.True((await owner.Delete($"/api/obachannels/kanal/{workshop}")).Ok);
        Assert.Equal(404, (await admin.Put($"/api/atolye/ekipman/{eqId}", new { name = "x", kind = "lehim", status = "hazir" })).Code);
    }
}
