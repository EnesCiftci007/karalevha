using System.Globalization;
using System.Numerics;
using System.Text;

namespace Karalevha.API.Services
{
    /// <summary>
    /// STL dosyasından hacim (cm³), dış ölçüler (mm) ve üçgen sayısı. İkili (binary) ve metin (ASCII) STL
    /// okunur. Hacim, her üçgenin orijinle oluşturduğu dörtyüzlülerin işaretli hacimlerinin toplamıdır; kapalı
    /// (su geçirmez) modelde doğrudur. Birim mm kabul edilir (dilimleyicilerin varsayımı).
    /// </summary>
    public static class StlAnalyzer
    {
        public sealed record Result(double VolumeCm3, double SizeX, double SizeY, double SizeZ, int Triangles);

        /// <summary>Kötü niyetli dosyalar sunucuyu yormasın: en fazla bu kadar üçgen okunur</summary>
        public const int MaxTriangles = 5_000_000;

        /// <summary>STL değilse ya da okunamazsa null</summary>
        public static Result? Analyze(Stream stream)
        {
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            var bytes = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);
            if (bytes.Length < 15) return null;

            // İkili STL: 80 bayt başlık + 4 bayt üçgen sayısı + üçgen başına 50 bayt. Bazı ikili dosyalar da "solid" ile
            // başlar; boyut tutuyorsa ikili sayılır.
            if (bytes.Length >= 84)
            {
                var count = BitConverter.ToUInt32(bytes.Slice(80, 4));
                if (count > 0 && count <= MaxTriangles && 84L + 50L * count == bytes.Length)
                    return Binary(bytes, (int)count);
            }
            var head = Encoding.ASCII.GetString(bytes[..Math.Min(bytes.Length, 256)]).TrimStart();
            return head.StartsWith("solid", StringComparison.OrdinalIgnoreCase) ? Ascii(bytes) : null;
        }

        private static Result? Binary(ReadOnlySpan<byte> bytes, int count)
        {
            var acc = new Accumulator();
            for (var i = 0; i < count; i++)
            {
                var o = 84 + i * 50 + 12; // normal vektörü atlanır
                var a = Vertex(bytes, o);
                var b = Vertex(bytes, o + 12);
                var c = Vertex(bytes, o + 24);
                if (!acc.Add(a, b, c)) return null;
            }
            return acc.Result();
        }

        private static Vector3 Vertex(ReadOnlySpan<byte> bytes, int offset) => new(
            BitConverter.ToSingle(bytes.Slice(offset, 4)),
            BitConverter.ToSingle(bytes.Slice(offset + 4, 4)),
            BitConverter.ToSingle(bytes.Slice(offset + 8, 4)));

        private static Result? Ascii(ReadOnlySpan<byte> bytes)
        {
            var acc = new Accumulator();
            var vertices = new List<Vector3>(3);
            var text = Encoding.ASCII.GetString(bytes);
            foreach (var raw in text.AsSpan().EnumerateLines())
            {
                var line = raw.Trim();
                if (!line.StartsWith("vertex", StringComparison.OrdinalIgnoreCase)) continue;
                var parts = line[6..].ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 3 ||
                    !float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ||
                    !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y) ||
                    !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var z))
                    return null;
                vertices.Add(new Vector3(x, y, z));
                if (vertices.Count < 3) continue;
                if (!acc.Add(vertices[0], vertices[1], vertices[2])) return null;
                vertices.Clear();
            }
            return acc.Triangles == 0 ? null : acc.Result();
        }

        private sealed class Accumulator
        {
            private double _volume;
            private Vector3 _min = new(float.MaxValue), _max = new(float.MinValue);
            public int Triangles { get; private set; }

            public bool Add(Vector3 a, Vector3 b, Vector3 c)
            {
                if (++Triangles > MaxTriangles) return false;
                if (!float.IsFinite(a.X + a.Y + a.Z + b.X + b.Y + b.Z + c.X + c.Y + c.Z)) return false;
                _volume += Vector3.Dot(a, Vector3.Cross(b, c)) / 6.0;
                _min = Vector3.Min(_min, Vector3.Min(a, Vector3.Min(b, c)));
                _max = Vector3.Max(_max, Vector3.Max(a, Vector3.Max(b, c)));
                return true;
            }

            public Result Result()
            {
                var size = _max - _min;
                return new Result(Math.Round(Math.Abs(_volume) / 1000.0, 2),
                    Math.Round(size.X, 1), Math.Round(size.Y, 1), Math.Round(size.Z, 1), Triangles);
            }
        }

        /// <summary>
        /// Tahmini filament miktarı (g): dış duvarlar doluluktan bağımsız sayılır (hacmin ~%25'i), içerisi doluluk
        /// oranı kadar. Kaba bir tahmindir; kesin fiyatı yöneticiler verir.
        /// </summary>
        public static double EstimateGrams(double volumeCm3, double density, int infillPercent)
        {
            const double shell = 0.25;
            var fill = Math.Clamp(infillPercent, 0, 100) / 100.0;
            return Math.Round(volumeCm3 * density * (shell + (1 - shell) * fill), 1);
        }
    }
}
