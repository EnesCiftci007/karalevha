using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;

namespace Karalevha.API.Tests;

/// <summary>Baskı sepeti, teslimat ve iletişim tercihi</summary>
[Collection(ApiCollection.Name)]
public class MarketCartTests(ApiFactory api)
{
    private static MultipartFormDataContent Cart(IEnumerable<(string Name, byte[] Data, string Material, int Qty)> items, Dictionary<string, string> fields)
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, data, material, qty) in items)
        {
            var file = new ByteArrayContent(data);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(file, "files", name);
            form.Add(new StringContent(material), "materials");
            form.Add(new StringContent(qty.ToString()), "quantities");
            form.Add(new StringContent("0"), "filamentIds");
            form.Add(new StringContent("20"), "infills");
        }
        foreach (var (k, v) in fields) form.Add(new StringContent(v), k);
        return form;
    }

    [Fact]
    public async Task Sepet_tek_seferde_ayri_siparisler_olusturur_kargo_bir_kez_eklenir()
    {
        var me = await TestClient.Register(api);
        var res = await me.PostForm("/api/market/sepet", Cart(
            new[] { ("govde.stl", TestFiles.Stl, "PLA", 2), ("kapak.3mf", TestFiles.Stl, "PETG", 1) },
            new() { ["delivery"] = "kargo", ["address"] = "Atatürk Mah. 1. Sokak No: 5, Ankara", ["phone"] = "0532 123 45 67", ["contact"] = "whatsapp" }));
        Assert.True(res.Ok, res.ToString());
        var orders = res["orders"].AsArray();
        Assert.Equal(2, orders.Count);
        var cartId = res["cartId"].GetValue<string>();
        Assert.All(orders, o => Assert.Equal(cartId, o!["cartId"]!.GetValue<string>()));
        Assert.Equal(200m, orders[0]!["shippingFee"]!.GetValue<decimal>());
        Assert.Null(orders[1]!["shippingFee"]); // ücret sepete bir kez
        Assert.Equal("whatsapp", orders[1]!["contactPreference"]!.GetValue<string>());

        // Telefon ve adres yalnızca sahibine ve yöneticilere
        Assert.Contains("0532 123 45 67", (await me.Get("/api/market/siparislerim")).Text);
        var other = await TestClient.Register(api);
        Assert.Equal(403, (await other.Get("/api/market/siparisler")).Code);
        var admin = await TestClient.Admin(api);
        Assert.Contains("Atatürk Mah.", (await admin.Get("/api/market/siparisler")).Text);
    }

    [Fact]
    public async Task Eksik_bilgiler_reddedilir_ve_dosya_kalmaz()
    {
        var me = await TestClient.Register(api);
        var good = ("a.stl", TestFiles.Stl, "PLA", 1);
        Assert.Equal(400, (await me.PostForm("/api/market/sepet", Cart(new[] { good }, new() { ["delivery"] = "kargo" }))).Code); // adres yok
        Assert.Equal(400, (await me.PostForm("/api/market/sepet", Cart(new[] { good }, new() { ["contact"] = "telefon" }))).Code); // numara yok
        Assert.Equal(400, (await me.PostForm("/api/market/sepet", Cart(new[] { good }, new() { ["phone"] = "ara beni" }))).Code);
        Assert.Equal(400, (await me.PostForm("/api/market/sepet", Cart(Enumerable.Repeat(good, 11), new()))).Code);
        Assert.Equal(400, (await me.PostForm("/api/market/sepet", Cart(Array.Empty<(string, byte[], string, int)>(), new()))).Code);

        // İkinci satır hatalı: hiçbir sipariş kaydedilmez, ilk satırın dosyası da silinir
        using (var db = api.NewDb()) Assert.False(await db.MarketOrders.AnyAsync(o => o.UserId == me.Id));
        var bad = await me.PostForm("/api/market/sepet", Cart(new[] { good, ("b.dxf", TestFiles.Text("0"), "PLA", 1) }, new()));
        Assert.Equal(400, bad.Code);
        Assert.StartsWith("2. dosya (b.dxf)", bad["message"].GetValue<string>());
        using (var db = api.NewDb()) Assert.False(await db.MarketOrders.AnyAsync(o => o.UserId == me.Id));
        var leftovers = Directory.Exists(api.StoragePath("market")) ? Directory.GetFiles(api.StoragePath("market")).Length : 0;
        var ok = await me.PostForm("/api/market/sepet", Cart(new[] { good }, new()));
        Assert.True(ok.Ok, ok.ToString());
        Assert.Equal(leftovers + 1, Directory.GetFiles(api.StoragePath("market")).Length);
        Assert.Equal("elden", ok["orders"].AsArray()[0]!["delivery"]!.GetValue<string>());
    }

    [Fact]
    public async Task Elden_teslimde_adres_saklanmaz_tekli_sipariste_de_secilir()
    {
        var me = await TestClient.Register(api);
        var res = await me.Upload("/api/market/siparis", "file", "parca.stl", TestFiles.Stl, new Dictionary<string, string>
        {
            ["service"] = "baski", ["material"] = "PLA", ["quantity"] = "1",
            ["delivery"] = "elden", ["address"] = "Bu adres gereksiz, saklanmamalı", ["contact"] = "eposta",
        });
        Assert.True(res.Ok, res.ToString());
        Assert.Null(res.Json!["address"]);
        Assert.Equal("eposta", res["contactPreference"].GetValue<string>());
        Assert.Null(res.Json!["shippingFee"]);
    }
}
