namespace Karalevha.API.Tests;

/// <summary>Tarayıcı hata bildirimi: günlüğe yazılır ama kişisel veri ve gizli değerler yazılmaz</summary>
[Collection(ApiCollection.Name)]
public class ClientErrorTests(ApiFactory api)
{
    private const string Category = "Karalevha.API.Controllers.ClientErrorsController";

    [Fact]
    public async Task Hata_gunluge_yazilir_gizli_degerler_yazilmaz()
    {
        var me = await TestClient.Register(api);
        var marker = "Bilinmeyen-hata-" + Guid.NewGuid().ToString("N")[..6];
        var token = "aWj6TSJ9jGrHM7dDLQS-yAyMog7vcq7bFEEg3GTEgHU";
        var res = await me.Post("/api/istemci-hatasi", new
        {
            message = $"{marker} kisi@example.test için {token}",
            stack = "at Akis (http://localhost:5173/src/pages/Akis.tsx:12:3)",
            url = $"http://localhost:5173/sifre-sifirla?email=kisi%40example.test&token={token}",
            kind = "render",
        });
        Assert.Equal(204, res.Code);

        var line = Assert.Single(api.Logs.From(Category), l => l.Contains(marker));
        Assert.Contains("(render) /sifre-sifirla", line);
        Assert.Contains($"kullanıcı={me.Id}", line);
        Assert.Contains("Akis.tsx", line);
        Assert.DoesNotContain(token, line);
        Assert.DoesNotContain("kisi@example.test", line);
        Assert.DoesNotContain("kisi%40example.test", line);
    }

    [Fact]
    public async Task Girissiz_de_bildirilir_tur_bilinmiyorsa_isaretlenir()
    {
        var marker = "misafir-hatasi-" + Guid.NewGuid().ToString("N")[..6];
        var res = await TestClient.Guest(api).Post("/api/istemci-hatasi", new { message = marker, url = "/akis", kind = "<script>" });
        Assert.Equal(204, res.Code);
        var line = Assert.Single(api.Logs.From(Category), l => l.Contains(marker));
        Assert.Contains("(bilinmiyor) /akis kullanıcı=-", line);
    }

    [Fact]
    public async Task Mesajsiz_ya_da_cok_buyuk_bildirim_reddedilir()
    {
        var guest = TestClient.Guest(api);
        Assert.Equal(400, (await guest.Post("/api/istemci-hatasi", new { message = "" })).Code);
        Assert.Equal(400, (await guest.Post("/api/istemci-hatasi", new { message = new string('x', 2001) })).Code);
    }

    [Fact]
    public async Task Sunucu_hatasi_kisiye_kod_verir_ve_kod_gunlukte_bulunur()
    {
        var res = await TestClient.Guest(api).Get("/error");
        Assert.Equal(500, res.Code);
        var code = res["code"].GetValue<string>();
        Assert.Contains(code[..12], res["message"].GetValue<string>());
        Assert.Contains(api.Logs.From("Program"), l => l.Contains($"Hata kodu {code}"));
    }
}
