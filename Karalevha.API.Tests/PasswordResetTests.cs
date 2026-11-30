using Microsoft.EntityFrameworkCore;

namespace Karalevha.API.Tests;

/// <summary>Şifremi unuttum: e-postadaki tek kullanımlık bağlantıyla yeni şifre</summary>
[Collection(ApiCollection.Name)]
public class PasswordResetTests(ApiFactory api)
{
    private const string NewPassword = "Sifirlanan-Sifre-2026!";

    private static string EmailOf(TestClient who) => $"{who.Username}@example.test";

    private async Task<string> RequestLink(TestClient who)
    {
        var before = api.Email.SentTo(EmailOf(who)).Count;
        var res = await TestClient.Guest(api).Post("/api/auth/sifremi-unuttum", new { email = EmailOf(who) });
        Assert.True(res.Ok, res.ToString());
        Assert.Equal(before + 1, api.Email.SentTo(EmailOf(who)).Count);
        var link = api.Email.SentTo(EmailOf(who)).Last();
        Assert.StartsWith("http://localhost:5173/sifre-sifirla?", link);
        return api.Email.LastToken(EmailOf(who));
    }

    private Task<Response> Reset(TestClient who, string token, string password = NewPassword) =>
        TestClient.Guest(api).Post("/api/auth/sifre-sifirla", new { email = EmailOf(who), token, newPassword = password });

    [Fact]
    public async Task Baglantiyla_sifre_degisir_baglanti_bir_kez_kullanilir()
    {
        var me = await TestClient.Register(api);
        var token = await RequestLink(me);

        Assert.Equal(400, (await Reset(me, token + "x")).Code);
        var ok = await Reset(me, token);
        Assert.True(ok.Ok, ok.ToString());
        Assert.Equal(400, (await Reset(me, token, "Baska-Sifre-2026!")).Code); // ikinci kez olmaz

        await Assert.ThrowsAsync<InvalidOperationException>(() => TestClient.Login(api, me.Username, ApiFactory.Password));
        Assert.True((await (await TestClient.Login(api, me.Username, NewPassword)).Get("/api/auth/me")).Ok);
        Assert.Equal(401, (await me.Get("/api/auth/me")).Code); // eski oturum kapandı
    }

    [Fact]
    public async Task Kayitli_olmayan_adres_ayni_yaniti_alir()
    {
        var known = await TestClient.Register(api);
        var guest = TestClient.Guest(api);
        var unknown = await guest.Post("/api/auth/sifremi-unuttum", new { email = "kimse-yok@example.test" });
        var registered = await guest.Post("/api/auth/sifremi-unuttum", new { email = EmailOf(known) });
        Assert.Equal(200, unknown.Code);
        Assert.Equal(unknown.Text, registered.Text);
        Assert.Empty(api.Email.SentTo("kimse-yok@example.test"));
    }

    [Fact]
    public async Task Art_arda_istekte_yeni_eposta_gitmez()
    {
        var me = await TestClient.Register(api);
        await RequestLink(me);
        var count = api.Email.SentTo(EmailOf(me)).Count;
        Assert.True((await TestClient.Guest(api).Post("/api/auth/sifremi-unuttum", new { email = EmailOf(me) })).Ok);
        Assert.Equal(count, api.Email.SentTo(EmailOf(me)).Count);
    }

    [Fact]
    public async Task Suresi_dolan_baglanti_gecmez()
    {
        var me = await TestClient.Register(api);
        var token = await RequestLink(me);
        using (var db = api.NewDb())
            await db.Users.Where(u => u.Id == me.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordResetTokenExpiresAt, DateTime.UtcNow.AddMinutes(-1)));
        Assert.Equal(400, (await Reset(me, token)).Code);
        await TestClient.Login(api, me.Username, ApiFactory.Password); // şifre değişmedi
    }

    [Fact]
    public async Task Sifirlama_giris_kilidini_kaldirir()
    {
        var me = await TestClient.Register(api);
        var guest = TestClient.Guest(api);
        for (var i = 0; i < 10; i++)
            await guest.Post("/api/auth/login", new { usernameOrEmail = me.Username, password = "yanlis-" + i });
        Assert.Equal(429, (await guest.Post("/api/auth/login", new { usernameOrEmail = me.Username, password = ApiFactory.Password })).Code);

        Assert.True((await Reset(me, await RequestLink(me))).Ok);
        await TestClient.Login(api, me.Username, NewPassword);
    }

    [Fact]
    public async Task Eposta_altyapisi_yoksa_acikca_soylenir()
    {
        api.Email.CanSend = false;
        try
        {
            var res = await TestClient.Guest(api).Post("/api/auth/sifremi-unuttum", new { email = "biri@example.test" });
            Assert.Equal(503, res.Code);
        }
        finally
        {
            api.Email.CanSend = true;
        }
    }
}
