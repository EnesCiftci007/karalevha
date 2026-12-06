using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;

namespace Karalevha.API.Tests;

/// <summary>3B Baskı İstasyonu: fiyat sunucuda, stok kontrolü, iletişim bilgileri, yönetici kuyruğu</summary>
[Collection(ApiCollection.Name)]
public class PrintStationTests(ApiFactory api)
{
    /// <summary>Kenarı a mm olan küp (ikili STL): 20 mm → 8 cm³</summary>
    private static byte[] Cube(float a)
    {
        float[][] p = { new[] { 0f, 0, 0 }, new[] { a, 0, 0 }, new[] { a, a, 0 }, new[] { 0f, a, 0 }, new[] { 0f, 0, a }, new[] { a, 0, a }, new[] { a, a, a }, new[] { 0f, a, a } };
        int[][] faces = { new[] { 0, 3, 2, 1 }, new[] { 4, 5, 6, 7 }, new[] { 0, 1, 5, 4 }, new[] { 3, 7, 6, 2 }, new[] { 0, 4, 7, 3 }, new[] { 1, 2, 6, 5 } };
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(new byte[80]);
        w.Write((uint)12);
        foreach (var f in faces)
            foreach (var tri in new[] { new[] { f[0], f[1], f[2] }, new[] { f[0], f[2], f[3] } })
            {
                w.Write(0f); w.Write(0f); w.Write(0f);
                foreach (var i in tri) { w.Write(p[i][0]); w.Write(p[i][1]); w.Write(p[i][2]); }
                w.Write((ushort)0);
            }
        return ms.ToArray();
    }

    private async Task<(int Pla, int Petg, int OutOfStock)> Filaments()
    {
        var admin = await TestClient.Admin(api);
        async Task<int> Add(string material, string color, bool inStock)
        {
            var r = await admin.Post("/api/filamentler", new { material, colorName = color + " " + Guid.NewGuid().ToString("N")[..4], colorHex = "#ff0000", pricePerGram = 1m, inStock });
            Assert.True(r.Ok, r.ToString());
            return r["id"].GetValue<int>();
        }
        return (await Add("PLA", "Kırmızı", true), await Add("PETG", "Mavi", true), await Add("PLA", "Altın", false));
    }

    private static MultipartFormDataContent Order(IEnumerable<(string Name, byte[] Data, int FilamentId, int Infill)> items, Dictionary<string, string>? fields = null)
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, data, filament, infill) in items)
        {
            var file = new ByteArrayContent(data);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(file, "files", name);
            form.Add(new StringContent(filament.ToString()), "filamentIds");
            form.Add(new StringContent(infill.ToString()), "infills");
        }
        var all = new Dictionary<string, string> { ["name"] = "Deniz Yılmaz", ["phone"] = "0532 123 45 67", ["email"] = "deniz@example.test", ["contact"] = "whatsapp", ["delivery"] = "elden" };
        foreach (var (k, v) in fields ?? new()) all[k] = v;
        foreach (var (k, v) in all) if (v.Length > 0) form.Add(new StringContent(v), k);
        return form;
    }

    [Fact]
    public async Task Fiyat_sunucuda_eski_formulle_hesaplanir_ve_kargo_eklenir()
    {
        var (pla, petg, _) = await Filaments();
        var me = await TestClient.Register(api);
        var tariff = await TestClient.Guest(api).Get("/api/baski/tarife");
        Assert.Equal(200m, tariff["shippingFee"].GetValue<decimal>());

        var analyzed = await me.Upload("/api/baski/analiz", "file", "kup.stl", Cube(20));
        Assert.True(analyzed.Ok, analyzed.ToString());
        Assert.Equal(8.0, analyzed["volumeCm3"].GetValue<double>(), 2);

        var res = await me.PostForm("/api/baski/siparis", Order(
            new[] { ("kup.stl", Cube(20), pla, 20), ("kapak.stl", Cube(20), petg, 40) },
            new() { ["delivery"] = "kargo", ["address"] = "Atatürk Mah. 1. Sokak No: 5, Ankara", ["note"] = "Cuma'ya lazım" }));
        Assert.True(res.Ok, res.ToString());
        var items = res["items"].AsArray();
        Assert.Equal(8.00m, items[0]!["price"]!.GetValue<decimal>());   // 8 cm³ × 1 × 20/20
        Assert.Equal(24.00m, items[1]!["price"]!.GetValue<decimal>());  // 8 cm³ × 1,5 × 40/20
        Assert.Equal("PETG", items[1]!["material"]!.GetValue<string>());
        Assert.Equal(32.00m, res["subtotal"].GetValue<decimal>());
        Assert.Equal(232.00m, res["total"].GetValue<decimal>());
        Assert.Equal("alindi", res["status"].GetValue<string>());

        var mine = await me.Get("/api/baski/siparislerim");
        Assert.Contains("Cuma'ya lazım", mine.Text);
        // Başkasının parçası indirilemez, sahibi indirir
        var itemId = items[0]!["id"]!.GetValue<int>();
        var other = await TestClient.Register(api);
        Assert.Equal(403, (await other.Get($"/api/baski/parca/{itemId}/dosya")).Code);
        Assert.Equal(System.Net.HttpStatusCode.OK, (await me.Raw($"/api/baski/parca/{itemId}/dosya")).StatusCode);
    }

    [Fact]
    public async Task Eksik_bilgi_stok_disi_renk_ve_STL_olmayan_dosya_reddedilir_dosya_kalmaz()
    {
        var (pla, _, outOfStock) = await Filaments();
        var me = await TestClient.Register(api);
        Assert.Equal(401, (await TestClient.Guest(api).PostForm("/api/baski/siparis", Order(new[] { ("a.stl", Cube(10), pla, 20) }))).Code);

        var good = ("a.stl", Cube(10), pla, 20);
        foreach (var bad in new Dictionary<string, string>[]
        {
            new() { ["name"] = "" },
            new() { ["phone"] = "" },
            new() { ["phone"] = "ara beni" },
            new() { ["email"] = "" },
            new() { ["email"] = "deniz@" },
            new() { ["contact"] = "guvercin" },
            new() { ["delivery"] = "kargo" }, // adres yok
        })
            Assert.Equal(400, (await me.PostForm("/api/baski/siparis", Order(new[] { good }, bad))).Code);

        var stock = await me.PostForm("/api/baski/siparis", Order(new[] { good, ("b.stl", Cube(10), outOfStock, 20) }));
        Assert.Equal(400, stock.Code);
        Assert.Contains("stokta yok", stock.ToString());
        Assert.StartsWith("2. parça (b.stl)", stock["message"].GetValue<string>());
        Assert.Equal(400, (await me.PostForm("/api/baski/siparis", Order(new[] { ("c.obj", Cube(10), pla, 20) }))).Code);
        Assert.Equal(400, (await me.PostForm("/api/baski/siparis", Order(new[] { ("d.stl", "bozuk"u8.ToArray(), pla, 20) }))).Code);
        Assert.Equal(400, (await me.PostForm("/api/baski/siparis", Order(new[] { ("e.stl", Cube(10), pla, 5) }))).Code); // doluluk
        Assert.Equal(400, (await me.PostForm("/api/baski/siparis", Order(Enumerable.Repeat(good, 11)))).Code);

        using var db = api.NewDb();
        Assert.False(await db.PrintOrders.AnyAsync(o => o.UserId == me.Id));
    }

    [Fact]
    public async Task Yonetici_kuyrugu_gorur_durumu_ilerletir_sahibi_haber_alir_ve_yalnizca_baslamadan_iptal_eder()
    {
        var (pla, _, _) = await Filaments();
        var me = await TestClient.Register(api);
        var member = await TestClient.Register(api);
        var admin = await TestClient.Admin(api);

        var first = await me.PostForm("/api/baski/siparis", Order(new[] { ("a.stl", Cube(10), pla, 20) }));
        var second = await me.PostForm("/api/baski/siparis", Order(new[] { ("b.stl", Cube(10), pla, 20) }));
        Assert.True(first.Ok && second.Ok, first + " " + second);
        var a = first["id"].GetValue<int>();
        var b = second["id"].GetValue<int>();

        Assert.Equal(403, (await member.Get("/api/baski/siparisler")).Code);
        Assert.Equal(403, (await member.Put($"/api/baski/siparis/{a}/durum", new { status = "hazirlaniyor" })).Code);
        var queue = await admin.Get("/api/baski/siparisler");
        Assert.Contains("0532 123 45 67", queue.Text); // iletişim bilgisi yöneticiye görünür
        Assert.Equal(400, (await admin.Put($"/api/baski/siparis/{a}/durum", new { status = "uctu" })).Code);

        var moved = await admin.Put($"/api/baski/siparis/{a}/durum", new { status = "hazirlaniyor" });
        Assert.True(moved.Ok, moved.ToString());
        Assert.Equal("Hazırlanıyor", moved["statusLabel"].GetValue<string>());
        Assert.Contains($"#{a}: Hazırlanıyor", (await me.Get("/api/notifications")).Text);

        Assert.Equal(400, (await me.Post($"/api/baski/siparis/{a}/iptal")).Code);  // hazırlanıyor
        Assert.Equal(404, (await member.Post($"/api/baski/siparis/{b}/iptal")).Code); // başkasının
        var cancelled = await me.Post($"/api/baski/siparis/{b}/iptal");
        Assert.True(cancelled.Ok, cancelled.ToString());
        Assert.Equal("iptal", cancelled["status"].GetValue<string>());

        Assert.True((await admin.Put($"/api/baski/siparis/{a}/durum", new { status = "teslim" })).Ok);
    }

    [Fact]
    public async Task Hesap_silinince_baski_siparisleri_ve_dosyalari_gider()
    {
        var (pla, _, _) = await Filaments();
        var me = await TestClient.Register(api);
        var res = await me.PostForm("/api/baski/siparis", Order(new[] { ("a.stl", Cube(10), pla, 20) }));
        Assert.True(res.Ok, res.ToString());
        string stored;
        using (var db = api.NewDb()) stored = await db.PrintOrderItems.Where(i => i.OrderId == res["id"].GetValue<int>()).Select(i => i.StoredName).FirstAsync();
        Assert.True(File.Exists(Path.Combine(api.StoragePath("market"), stored)));

        Assert.True((await me.Post("/api/auth/hesabi-sil", new { password = ApiFactory.Password })).Ok);
        using (var db = api.NewDb()) Assert.False(await db.PrintOrders.AnyAsync(o => o.UserId == me.Id));
        Assert.False(File.Exists(Path.Combine(api.StoragePath("market"), stored)));
    }
}
