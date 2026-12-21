namespace ASP.MongoDb.API.Security
{
    public static class ImageValidator
    {
        private const long MaxFileSize = 5 * 1024 * 1024;

        private static readonly Dictionary<string, byte[][]> Signatures = new()
        {
            [".jpg"] = new[]
            {
                new byte[] { 0xFF, 0xD8, 0xFF }
            },

            [".jpeg"] = new[]
            {
                new byte[] { 0xFF, 0xD8, 0xFF }
            },

            [".png"] = new[]
            {
                new byte[]
                {
                    0x89, 0x50, 0x4E, 0x47,
                    0x0D, 0x0A, 0x1A, 0x0A
                }
            },

            [".webp"] = new[]
            {
                new byte[]
                {
                    0x52, 0x49, 0x46, 0x46
                }
            }
        };

        public static async Task<bool> IsValidImage(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return false;

            if (file.Length > MaxFileSize)
                return false;

            var extension = Path.GetExtension(file.FileName)
                .ToLowerInvariant();

            if (!Signatures.TryGetValue(extension, out var signatures))
                return false;

            await using var stream = file.OpenReadStream();

            foreach (var signature in signatures)
            {
                var buffer = new byte[signature.Length];

                var bytesRead = await stream.ReadAsync(buffer);

                if (bytesRead != signature.Length)
                    continue;

                if (buffer.SequenceEqual(signature))
                    return true;

                stream.Position = 0;
            }

            return false;
        }
    }
}