using System.Collections.Concurrent;
using System.Text.Json;
using Karalevha.API.Data;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;

namespace Karalevha.API.Tests;

/// <summary>Duyuru, görev panosu ve tablo kanalları: kim okur, kim yazar, değişiklik canlı duyulur mu</summary>
[Collection(ApiCollection.Name)]
public class ObaBoardTests(ApiFactory api)
{
    private async Task<(TestClient Owner, TestClient Member, TestClient Outsider, int Oba)> Setup(bool privateOba = false)
    {
        var owner = await TestClient.Register(api);
        var member = await TestClient.Register(api);
        var outsider = await TestClient.Register(api);
        var created = await owner.Post("/api/obalar", new
        {
            name = "Pano testi " + Guid.NewGuid().ToString("N")[..5], description = "x", color = "#d4ff3d",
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
        Assert.Equal(type, res["type"].GetValue<string>());
        return res["id"].GetValue<int>();
    }

    [Fact]
    public async Task Gecersiz_tur_reddedilir_sohbet_disi_kanala_mesaj_yazilmaz()
    {
        var (owner, _, _, oba) = await Setup();
        Assert.Equal(400, (await owner.Post($"/api/obachannels/{oba}", new { name = "ses", type = "ses" })).Code);
        var board = await Channel(owner, oba, "pano");
        Assert.Equal(400, (await owner.Post($"/api/obamessages/{board}", new { content = "merhaba" })).Code);
    }

    [Fact]
    public async Task Duyuruyu_yalnizca_yonetenler_yazar_uyeler_okur_ve_haber_alir()
    {
        var (owner, member, outsider, oba) = await Setup();
        var ch = await Channel(owner, oba, "duyuru");

        Assert.Equal(403, (await member.Post($"/api/obapano/{ch}/duyurular", new { title = "Ben", content = "yazamam" })).Code);
        Assert.Equal(400, (await owner.Post($"/api/obapano/{ch}/duyurular", new { title = "", content = "x" })).Code);
        var first = await owner.Post($"/api/obapano/{ch}/duyurular", new { title = "Toplantı", content = "Cuma 18.00", isPinned = false });
        Assert.True(first.Ok, first.ToString());
        var pinned = await owner.Post($"/api/obapano/{ch}/duyurular", new { title = "Kurallar", content = "Okuyun", isPinned = true });
        Assert.True(pinned.Ok);

        var list = await member.Get($"/api/obapano/{ch}/duyurular");
        Assert.True(list.Ok);
        Assert.False(list["canManage"].GetValue<bool>());
        var items = list["items"].AsArray();
        Assert.Equal("Kurallar", items[0]!["title"]!.GetValue<string>()); // sabitlenen önce
        Assert.Equal(2, items.Count);
        Assert.True((await outsider.Get($"/api/obapano/{ch}/duyurular")).Ok); // açık oba: herkes okur

        var notes = (await member.Get("/api/notifications")).Text;
        Assert.Contains("yeni duyuru: Toplantı", notes);

        var id = first["id"].GetValue<int>();
        Assert.Equal(403, (await member.Delete($"/api/obapano/duyuru/{id}")).Code);
        Assert.True((await owner.Put($"/api/obapano/duyuru/{id}", new { title = "Toplantı (ertelendi)", content = "Pazartesi", isPinned = false })).Ok);
        Assert.True((await owner.Delete($"/api/obapano/duyuru/{id}")).Ok);
        Assert.Single((await member.Get($"/api/obapano/{ch}/duyurular"))["items"].AsArray());
    }

    [Fact]
    public async Task Gizli_obanin_panosunu_disaridan_kimse_okuyamaz()
    {
        var (owner, member, outsider, oba) = await Setup(privateOba: true);
        var board = await Channel(owner, oba, "pano");
        var table = await Channel(owner, oba, "tablo");
        Assert.True((await member.Get($"/api/obapano/{board}/kartlar")).Ok);
        Assert.Equal(403, (await outsider.Get($"/api/obapano/{board}/kartlar")).Code);
        Assert.Equal(403, (await outsider.Get($"/api/obapano/{table}/tablo")).Code);
        Assert.Equal(401, (await TestClient.Guest(api).Get($"/api/obapano/{board}/kartlar")).Code);
        Assert.Equal(404, (await member.Get($"/api/obapano/{board}/tablo")).Code); // tür uyuşmuyor
    }

    [Fact]
    public async Task Gorev_kartlari_eklenir_tasinir_sorumluya_haber_gider()
    {
        var (owner, member, outsider, oba) = await Setup();
        var ch = await Channel(owner, oba, "pano");

        Assert.Equal(403, (await outsider.Post($"/api/obapano/{ch}/kartlar", new { title = "Ben de" })).Code); // üye değil
        Assert.Equal(400, (await member.Post($"/api/obapano/{ch}/kartlar", new { title = "Sorumlu dışarıdan", assigneeId = outsider.Id })).Code);
        Assert.Equal(400, (await member.Post($"/api/obapano/{ch}/kartlar", new { title = "Yanlış sütun", column = "arsiv" })).Code);

        var a = (await member.Post($"/api/obapano/{ch}/kartlar", new { title = "Gövdeyi bas", tag = "baskı", assigneeId = owner.Id }))["id"].GetValue<int>();
        var b = (await member.Post($"/api/obapano/{ch}/kartlar", new { title = "Devreyi lehimle" }))["id"].GetValue<int>();
        Assert.Contains("sana bir görev verdi: Gövdeyi bas", (await owner.Get("/api/notifications")).Text);

        // b "bitti"ye, a da "bitti"nin en üstüne
        Assert.True((await member.Put($"/api/obapano/kart/{b}", new { title = "Devreyi lehimle", column = "bitti" })).Ok);
        var moved = await owner.Put($"/api/obapano/kart/{a}", new { title = "Gövdeyi bas", tag = "baskı", assigneeId = owner.Id, column = "bitti", index = 0 });
        Assert.True(moved.Ok, moved.ToString());

        var cards = (await outsider.Get($"/api/obapano/{ch}/kartlar"))["items"].AsArray(); // açık oba: okunur
        var done = cards.Where(c => c!["column"]!.GetValue<string>() == "bitti").Select(c => c!["id"]!.GetValue<int>()).ToList();
        Assert.Equal(new[] { a, b }, done);

        Assert.Equal(403, (await outsider.Delete($"/api/obapano/kart/{a}")).Code);
        Assert.True((await member.Delete($"/api/obapano/kart/{a}")).Ok);
    }

    [Fact]
    public async Task Pano_sutunlari_ozellesir_kaldirilan_sutunun_kartlari_kaybolmaz()
    {
        var (owner, member, _, oba) = await Setup();
        var ch = await Channel(owner, oba, "pano");
        var start = await member.Get($"/api/obapano/{ch}/kartlar");
        Assert.Equal(new[] { "Yapılacak", "Yapılıyor", "Bitti" }, start["columns"].AsArray().Select(c => c!["title"]!.GetValue<string>()));
        Assert.False(start["canManage"].GetValue<bool>());

        var card = (await member.Post($"/api/obapano/{ch}/kartlar", new { title = "Ortada kalan", column = "yapiliyor" }))["id"].GetValue<int>();
        Assert.Equal(403, (await member.Put($"/api/obapano/{ch}/pano/sutunlar", new { columns = new[] { new { key = (string?)null, title = "X" } } })).Code);
        Assert.Equal(400, (await owner.Put($"/api/obapano/{ch}/pano/sutunlar", new { columns = Array.Empty<object>() })).Code);
        Assert.Equal(400, (await owner.Put($"/api/obapano/{ch}/pano/sutunlar", new { columns = new[] { new { key = "uydurma", title = "X" } } })).Code);

        // "Yapılıyor" kaldırılır, "Bitti" yeniden adlandırılır, yeni "Test" eklenir
        var res = await owner.Put($"/api/obapano/{ch}/pano/sutunlar", new
        {
            columns = new object[]
            {
                new { key = "yapilacak", title = "Fikirler" },
                new { key = (string?)null, title = "Test" },
                new { key = "bitti", title = "Tamam" },
            },
        });
        Assert.True(res.Ok, res.ToString());
        var board = await member.Get($"/api/obapano/{ch}/kartlar");
        Assert.Equal(new[] { "Fikirler", "Test", "Tamam" }, board["columns"].AsArray().Select(c => c!["title"]!.GetValue<string>()));
        var moved = board["items"].AsArray().Single(c => c!["id"]!.GetValue<int>() == card)!;
        Assert.Equal("yapilacak", moved["column"]!.GetValue<string>()); // ilk sütuna taşındı

        var testKey = board["columns"].AsArray()[1]!["key"]!.GetValue<string>();
        Assert.True((await member.Put($"/api/obapano/kart/{card}", new { title = "Ortada kalan", column = testKey })).Ok);
        Assert.Equal(400, (await member.Put($"/api/obapano/kart/{card}", new { title = "Ortada kalan", column = "yapiliyor" })).Code); // artık yok
    }

    [Fact]
    public async Task Tablo_sutunlarini_yoneten_satirlari_uyeler_duzenler()
    {
        var (owner, member, _, oba) = await Setup();
        var ch = await Channel(member, oba, "tablo"); // kanalı açan üye yönetir

        var table = await owner.Get($"/api/obapano/{ch}/tablo");
        Assert.Equal(5, table["columns"].AsArray().Count); // malzeme listesi sütunları

        var row = await owner.Post($"/api/obapano/{ch}/tablo/satir", new { cells = new[] { "Arduino Nano", "2" } });
        Assert.True(row.Ok, row.ToString());
        Assert.Equal(5, row["cells"].AsArray().Count); // eksik hücreler boş
        Assert.Equal(400, (await owner.Post($"/api/obapano/{ch}/tablo/satir", new { cells = Enumerable.Repeat("x", 6) })).Code);

        var id = row["id"].GetValue<int>();
        Assert.True((await member.Put($"/api/obapano/tablo/satir/{id}", new { cells = new[] { "Arduino Nano", "3", "Robotistan" } })).Ok);

        Assert.Equal(403, (await TestClient.Register(api).Result.Put($"/api/obapano/{ch}/tablo/sutunlar", new { columns = new[] { "A" } })).Code);
        Assert.Equal(400, (await member.Put($"/api/obapano/{ch}/tablo/sutunlar", new { columns = Array.Empty<string>() })).Code);
        Assert.Equal(400, (await member.Put($"/api/obapano/{ch}/tablo/sutunlar", new { columns = new[] { "A" }, from = new int?[] { 9 } })).Code);
        // "Adet" silinir, "Tedarikçi" öne alınır, yeni "Durum" eklenir: hücreler sütunlarıyla taşınır
        Assert.True((await member.Put($"/api/obapano/{ch}/tablo/sutunlar", new
        {
            columns = new[] { "Tedarikçi", "Parça", "Durum" },
            from = new int?[] { 2, 0, null },
        })).Ok);
        var after = await owner.Get($"/api/obapano/{ch}/tablo");
        var cells = after["rows"].AsArray()[0]!["cells"]!.AsArray().Select(c => c!.GetValue<string>()).ToArray();
        Assert.Equal(new[] { "Robotistan", "Arduino Nano", "" }, cells);
        Assert.True((await owner.Delete($"/api/obapano/tablo/satir/{id}")).Ok);
    }

    [Fact]
    public async Task Degisiklik_kanali_dinleyene_canli_duyurulur()
    {
        var (owner, member, _, oba) = await Setup();
        var ch = await Channel(owner, oba, "pano");
        var events = new ConcurrentQueue<int>();
        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(api.Server.BaseAddress, "chathub"), o =>
            {
                o.HttpMessageHandlerFactory = _ => api.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult(member.SessionToken);
            }).Build();
        connection.On<JsonElement>("KanalGuncellendi", e => events.Enqueue(e.GetProperty("channelId").GetInt32()));
        await connection.StartAsync();
        await connection.InvokeAsync("JoinChannel", ch.ToString());

        Assert.True((await owner.Post($"/api/obapano/{ch}/kartlar", new { title = "Canlı kart" })).Ok);
        var until = DateTime.UtcNow.AddSeconds(5);
        while (events.IsEmpty && DateTime.UtcNow < until) await Task.Delay(50);
        Assert.Contains(ch, events);
    }

    [Fact]
    public async Task Hesap_silinince_duyurulari_gider_kartlari_ekipte_kalir()
    {
        var (owner, member, _, oba) = await Setup();
        var news = await Channel(member, oba, "duyuru");
        var board = await Channel(owner, oba, "pano");
        Assert.True((await member.Post($"/api/obapano/{news}/duyurular", new { title = "Benim duyurum", content = "x" })).Ok);
        var card = (await member.Post($"/api/obapano/{board}/kartlar", new { title = "Ortak gorev", assigneeId = member.Id }))["id"].GetValue<int>();

        var export = (await member.Raw("/api/auth/verilerim"));
        var json = await export.Content.ReadAsStringAsync();
        Assert.Contains("Benim duyurum", json);
        Assert.Contains("Ortak gorev", json);

        Assert.True((await member.Post("/api/auth/hesabi-sil", new { password = ApiFactory.Password })).Ok);
        using var db = api.NewDb();
        Assert.False(await db.ObaAnnouncements.AnyAsync(a => a.Title == "Benim duyurum"));
        var kept = await db.ObaBoardCards.SingleAsync(c => c.Id == card);
        Assert.Null(kept.CreatedById);
        Assert.Null(kept.AssigneeId);
    }
}
