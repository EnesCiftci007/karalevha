using System.Globalization;
using System.Numerics;
using System.Text;
using Karalevha.API.Services;

namespace Karalevha.API.Tests;

/// <summary>Filament stoğu, STL ölçümü ve 3B baskı tahmini</summary>
[Collection(ApiCollection.Name)]
public class PrintEstimateTests(ApiFactory api)
{
    /// <summary>Kenarı a mm olan küpün 12 üçgeni (dışa bakan sırayla)</summary>
    private static List<(Vector3, Vector3, Vector3)> Cube(float a)
    {
        Vector3 P(int x, int y, int z) => new(x * a, y * a, z * a);
        var q = new (Vector3, Vector3, Vector3, Vector3)[]
        {
            (P(0,0,0), P(0,1,0), P(1,1,0), P(1,0,0)), // alt
            (P(0,0,1), P(1,0,1), P(1,1,1), P(0,1,1)), // üst
            (P(0,0,0), P(1,0,0), P(1,0,1), P(0,0,1)), // ön
            (P(0,1,0), P(0,1,1), P(1,1,1), P(1,1,0)), // arka
            (P(0,0,0), P(0,0,1), P(0,1,1), P(0,1,0)), // sol
            (P(1,0,0), P(1,1,0), P(1,1,1), P(1,0,1)), // sağ
        };
        return q.SelectMany(f => new[] { (f.Item1, f.Item2, f.Item3), (f.Item1, f.Item3, f.Item4) }).ToList();
    }

    private static byte[] BinaryStl(List<(Vector3 A, Vector3 B, Vector3 C)> tris)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(new byte[80]);
        w.Write((uint)tris.Count);
        foreach (var (a, b, c) in tris)
        {
            w.Write(0f); w.Write(0f); w.Write(0f);
            foreach (var v in new[] { a, b, c }) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
            w.Write((ushort)0);
        }
        return ms.ToArray();
    }

    private static byte[] AsciiStl(List<(Vector3 A, Vector3 B, Vector3 C)> tris)
    {
        var sb = new StringBuilder("solid kup\n");
        foreach (var (a, b, c) in tris)
        {
            sb.Append("facet normal 0 0 0\nouter loop\n");
            foreach (var v in new[] { a, b, c })
                sb.Append(string.Format(CultureInfo.InvariantCulture, "vertex {0} {1} {2}\n", v.X, v.Y, v.Z));
            sb.Append("endloop\nendfacet\n");
        }
        return Encoding.ASCII.GetBytes(sb.Append("endsolid kup\n").ToString());
    }

    [Fact]
    public void Kupun_hacmi_ve_olculeri_dogru_hesaplanir()
    {
        var bin = StlAnalyzer.Analyze(new MemoryStream(BinaryStl(Cube(20))))!;
        Assert.Equal(8.0, bin.VolumeCm3, 2);
        Assert.Equal((20.0, 20.0, 20.0), (bin.SizeX, bin.SizeY, bin.SizeZ));
        Assert.Equal(12, bin.Triangles);

        var ascii = StlAnalyzer.Analyze(new MemoryStream(AsciiStl(Cube(10))))!;
        Assert.Equal(1.0, ascii.VolumeCm3, 2);

        // Ters yüzlü model de pozitif hacim verir
        var flipped = Cube(10).Select(t => (t.Item1, t.Item3, t.Item2)).ToList();
        Assert.Equal(1.0, StlAnalyzer.Analyze(new MemoryStream(BinaryStl(flipped)))!.VolumeCm3, 2);

        Assert.Null(StlAnalyzer.Analyze(new MemoryStream(Encoding.ASCII.GetBytes("bu bir STL değil, sadece metin"))));
        Assert.Null(StlAnalyzer.Analyze(new MemoryStream(Encoding.ASCII.GetBytes("solid x\nvertex 1 2\nendsolid"))));
        Assert.Equal(9.9, StlAnalyzer.EstimateGrams(8.0, 1.24, 100), 1);
        Assert.Equal(2.5, StlAnalyzer.EstimateGrams(8.0, 1.24, 0), 1); // yalnızca duvarlar
    }

    private async Task<(TestClient Admin, int Red, int OutOfStock)> Filaments()
    {
        var admin = await TestClient.Admin(api);
        var red = await admin.Post("/api/filamentler", new { material = "PLA", colorName = "Kırmızı " + Guid.NewGuid().ToString("N")[..4], colorHex = "#ff0000", pricePerGram = 0.5m });
        Assert.True(red.Ok, red.ToString());
        Assert.Equal(1.24m, red["density"].GetValue<decimal>()); // varsayılan PLA yoğunluğu
        var none = await admin.Post("/api/filamentler", new { material = "PETG", colorName = "Siyah " + Guid.NewGuid().ToString("N")[..4], colorHex = "#000000", pricePerGram = 0.6m, inStock = false });
        return (admin, red["id"].GetValue<int>(), none["id"].GetValue<int>());
    }

    [Fact]
    public async Task Filament_stogunu_yalnizca_yoneticiler_duzenler()
    {
        var (admin, red, outOfStock) = await Filaments();
        var member = await TestClient.Register(api);
        Assert.Equal(403, (await member.Post("/api/filamentler", new { material = "PLA", colorName = "Mavi", colorHex = "#0000ff", pricePerGram = 1 })).Code);
        Assert.Equal(400, (await admin.Post("/api/filamentler", new { material = "Tahta", colorName = "x", colorHex = "#000000", pricePerGram = 1 })).Code);
        Assert.Equal(400, (await admin.Post("/api/filamentler", new { material = "PLA", colorName = "x", colorHex = "kirmizi", pricePerGram = 1 })).Code);

        var visible = (await TestClient.Guest(api).Get("/api/filamentler")).Array.Select(f => f!["id"]!.GetValue<int>()).ToList();
        Assert.Contains(red, visible);
        Assert.DoesNotContain(outOfStock, visible); // stokta olmayan misafire görünmez
        Assert.Contains(outOfStock, (await admin.Get("/api/filamentler?hepsi=true")).Array.Select(f => f!["id"]!.GetValue<int>()));
        Assert.DoesNotContain(outOfStock, (await member.Get("/api/filamentler?hepsi=true")).Array.Select(f => f!["id"]!.GetValue<int>()));

        Assert.Equal(403, (await member.Delete($"/api/filamentler/{red}")).Code);
    }

    [Fact]
    public async Task STL_olculur_ve_tahmini_fiyat_verilir()
    {
        var (_, red, _) = await Filaments();
        var member = await TestClient.Register(api);
        var res = await member.Upload("/api/market/stl-analiz", "file", "kup.stl", BinaryStl(Cube(20)),
            new Dictionary<string, string> { ["filamentId"] = red.ToString(), ["infill"] = "100", ["quantity"] = "2" });
        Assert.True(res.Ok, res.ToString());
        Assert.Equal(8.0, res["volumeCm3"].GetValue<double>(), 2);
        Assert.Equal(9.9, res["grams"].GetValue<double>(), 1);
        Assert.Equal(9.90m, res["price"].GetValue<decimal>());

        Assert.Equal(400, (await member.Upload("/api/market/stl-analiz", "file", "kup.obj", BinaryStl(Cube(20)))).Code);
        Assert.Equal(400, (await member.Upload("/api/market/stl-analiz", "file", "bos.stl", TestFiles.Text("solid\nendsolid"))).Code);
        Assert.Equal(401, (await TestClient.Guest(api).Upload("/api/market/stl-analiz", "file", "kup.stl", BinaryStl(Cube(20)))).Code);
    }

    [Fact]
    public async Task Baski_siparisi_tahmini_ve_olculeri_kaydeder()
    {
        var (_, red, outOfStock) = await Filaments();
        var member = await TestClient.Register(api);
        var fields = new Dictionary<string, string> { ["service"] = "baski", ["material"] = "PLA", ["quantity"] = "1", ["filamentId"] = red.ToString(), ["infill"] = "100" };

        var order = await member.Upload("/api/market/siparis", "file", "kup.stl", BinaryStl(Cube(20)), fields);
        Assert.True(order.Ok, order.ToString());
        Assert.Equal(4.95m, order["estimatedPrice"].GetValue<decimal>());
        Assert.StartsWith("PLA · Kırmızı", order["filamentLabel"].GetValue<string>());
        Assert.Equal("20 x 20 x 20 mm", order["dimensions"].GetValue<string>());
        Assert.Null(order.Json!["price"]); // kesin fiyatı yönetici verir

        Assert.Equal(400, (await member.Upload("/api/market/siparis", "file", "kup.stl", BinaryStl(Cube(20)),
            new Dictionary<string, string>(fields) { ["filamentId"] = outOfStock.ToString(), ["material"] = "PETG" })).Code); // stokta yok
        Assert.Equal(400, (await member.Upload("/api/market/siparis", "file", "kup.stl", BinaryStl(Cube(20)),
            new Dictionary<string, string>(fields) { ["material"] = "ABS" })).Code); // malzeme uyuşmuyor
        Assert.Equal(400, (await member.Upload("/api/market/siparis", "file", "parca.dxf", TestFiles.Text("0\nSECTION"),
            new Dictionary<string, string> { ["service"] = "cnc", ["material"] = "MDF", ["quantity"] = "1", ["filamentId"] = red.ToString() })).Code);

        // Filament seçmeden de sipariş verilir; hacim yine hesaplanır
        var plain = await member.Upload("/api/market/siparis", "file", "kup.stl", BinaryStl(Cube(10)),
            new Dictionary<string, string> { ["service"] = "baski", ["material"] = "PETG", ["quantity"] = "3" });
        Assert.True(plain.Ok, plain.ToString());
        Assert.Equal(1.0, plain["volumeCm3"].GetValue<double>(), 2);
        Assert.Null(plain.Json!["estimatedPrice"]);
    }
}
