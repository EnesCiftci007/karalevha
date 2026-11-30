using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Karalevha.API.Tests;

/// <summary>Şifre değiştirme ve "her yerden çık": eski oturumlar her API örneğinde geçersiz olur</summary>
[Collection(ApiCollection.Name)]
public class PasswordTests(ApiFactory api)
{
    private const string NewPassword = "Yeni-Test-Sifre-2026!";

    private static async Task<bool> Eventually(Func<Task<bool>> condition, int ms = 3000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(ms);
        while (DateTime.UtcNow < until)
        {
            if (await condition()) return true;
            await Task.Delay(50);
        }
        return await condition();
    }

    [Fact]
    public async Task Sifre_degisir_eski_sifreyle_girilemez()
    {
        var me = await TestClient.Register(api);

        var wrong = await me.Post("/api/auth/sifre-degistir", new { currentPassword = "yanlis-sifre", newPassword = NewPassword });
        Assert.Equal(400, wrong.Code);
        var same = await me.Post("/api/auth/sifre-degistir", new { currentPassword = ApiFactory.Password, newPassword = ApiFactory.Password });
        Assert.Equal(400, same.Code);
        var tooShort = await me.Post("/api/auth/sifre-degistir", new { currentPassword = ApiFactory.Password, newPassword = "123" });
        Assert.Equal(400, tooShort.Code);

        var ok = await me.Post("/api/auth/sifre-degistir", new { currentPassword = ApiFactory.Password, newPassword = NewPassword });
        Assert.True(ok.Ok, ok.ToString());
        Assert.True((await me.Get("/api/auth/me")).Ok); // bu cihaz açık kalır

        await Assert.ThrowsAsync<InvalidOperationException>(() => TestClient.Login(api, me.Username, ApiFactory.Password));
        var again = await TestClient.Login(api, me.Username, NewPassword);
        Assert.True((await again.Get("/api/auth/me")).Ok);
    }

    [Fact]
    public async Task Sifre_degisince_diger_cihazlar_her_ornekte_cikar()
    {
        var me = await TestClient.Register(api);
        var otherDevice = await TestClient.Login(api, me.Username, ApiFactory.Password);
        using var b = api.SecondInstance();
        await api.WaitForRoleListenerAsync();
        await b.WaitForRoleListenerAsync();
        var otherOnB = otherDevice.On(b);
        Assert.True((await otherOnB.Get("/api/auth/me")).Ok); // B'nin önbelleğinde

        Assert.True((await me.Post("/api/auth/sifre-degistir", new { currentPassword = ApiFactory.Password, newPassword = NewPassword })).Ok);

        Assert.Equal(401, (await otherDevice.Get("/api/auth/me")).Code);
        Assert.True(await Eventually(async () => (await otherOnB.Get("/api/auth/me")).Code == 401));
        Assert.True((await me.Get("/api/auth/me")).Ok);
    }

    [Fact]
    public async Task Her_yerden_cik_butun_oturumlari_kapatir()
    {
        var me = await TestClient.Register(api);
        var otherDevice = await TestClient.Login(api, me.Username, ApiFactory.Password);

        Assert.True((await me.Post("/api/auth/her-yerden-cik")).Ok);
        Assert.Equal(401, (await me.Get("/api/auth/me")).Code);
        Assert.Equal(401, (await otherDevice.Get("/api/auth/me")).Code);

        var fresh = await TestClient.Login(api, me.Username, ApiFactory.Password); // yeniden girilebilir
        Assert.True((await fresh.Get("/api/auth/me")).Ok);
    }

    [Fact]
    public async Task Surum_bilgisi_olmayan_eski_oturum_sifre_degisene_kadar_gecerli()
    {
        var me = await TestClient.Register(api);
        // Bu sürümden önce verilmiş jeton: içinde oturum sürümü yok
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ApiFactory.JwtKey));
        var token = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            issuer: "Karalevha.API", audience: "Karalevha.Client",
            claims: new[] { new Claim(ClaimTypes.NameIdentifier, me.Id.ToString()), new Claim(ClaimTypes.Name, me.Username) },
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256)));
        var http = new HttpClient(api.Server.CreateHandler()) { BaseAddress = api.Server.BaseAddress };
        http.DefaultRequestHeaders.Add("Cookie", "kl_oturum=" + token);

        Assert.Equal(200, (int)(await http.GetAsync("/api/auth/me")).StatusCode);
        Assert.True((await me.Post("/api/auth/sifre-degistir", new { currentPassword = ApiFactory.Password, newPassword = NewPassword })).Ok);
        Assert.Equal(401, (int)(await http.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Mevcut_sifre_tahmini_sinirlanir()
    {
        var me = await TestClient.Register(api);
        for (var i = 0; i < 10; i++)
            Assert.Equal(400, (await me.Post("/api/auth/sifre-degistir", new { currentPassword = "yanlis-" + i, newPassword = NewPassword })).Code);
        var blocked = await me.Post("/api/auth/sifre-degistir", new { currentPassword = ApiFactory.Password, newPassword = NewPassword });
        Assert.Equal(429, blocked.Code);
    }

    [Fact]
    public async Task Girissiz_sifre_degistirilemez()
    {
        var guest = TestClient.Guest(api);
        Assert.Equal(401, (await guest.Post("/api/auth/sifre-degistir", new { currentPassword = "x", newPassword = NewPassword })).Code);
        Assert.Equal(401, (await guest.Post("/api/auth/her-yerden-cik")).Code);
    }
}
