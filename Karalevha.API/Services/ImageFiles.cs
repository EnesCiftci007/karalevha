namespace Karalevha.API.Services
{
    /// <summary>
    /// Yüklenen resmin gerçekten JPG, PNG ya da WebP olduğunu ilk baytlarından anlar (dosya adına ve tarayıcının
    /// söylediği türe güvenilmez: .html ya da .svg resim diye yüklenip sitede sayfa olarak açılamasın).
    /// </summary>
    public static class ImageFiles
    {
        private static readonly (string Ext, string Type, byte[] Magic)[] Signatures =
        {
            (".jpg", "image/jpeg", new byte[] { 0xFF, 0xD8, 0xFF }),
            (".png", "image/png", new byte[] { 0x89, 0x50, 0x4E, 0x47 }),
            (".webp", "image/webp", new byte[] { 0x52, 0x49, 0x46, 0x46 }), // RIFF....WEBP
        };

        /// <summary>Resim türü (uzantı, içerik türü); resim değilse null</summary>
        public static async Task<(string Ext, string ContentType)?> DetectAsync(IFormFile file)
        {
            var header = new byte[12];
            await using (var head = file.OpenReadStream())
                _ = await head.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false);
            foreach (var (ext, type, magic) in Signatures)
            {
                if (!header.AsSpan(0, magic.Length).SequenceEqual(magic)) continue;
                if (ext == ".webp" && !(header[8] == 'W' && header[9] == 'E' && header[10] == 'B' && header[11] == 'P')) return null;
                return (ext, type);
            }
            return null;
        }
    }
}
