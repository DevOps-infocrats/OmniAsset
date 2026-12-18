using System.Buffers.Binary;
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using OmniAsset.Application.Common;

namespace OmniAsset.Infrastructure.Services;

public class LocalWallpaperStorageService : IWallpaperStorageService
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp"
    };

    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/jpg", "image/png", "image/bmp", "image/x-ms-bmp"
    };

    private readonly string _storageRoot;
    private readonly long _maxFileSizeBytes;

    public LocalWallpaperStorageService(IConfiguration configuration, IHostEnvironment env)
    {
        var configuredRoot = configuration["WallpaperStorage:RootPath"];
        _storageRoot = string.IsNullOrWhiteSpace(configuredRoot)
            ? Path.Combine(env.ContentRootPath, "storage")
            : Path.IsPathRooted(configuredRoot)
                ? configuredRoot
                : Path.Combine(env.ContentRootPath, configuredRoot);

        _maxFileSizeBytes = long.TryParse(configuration["WallpaperStorage:MaxFileSizeBytes"], out var maxBytes) && maxBytes > 0
            ? maxBytes
            : 10 * 1024 * 1024; // 10 MB default
    }

    public async Task<StoredWallpaperImageResult> SaveValidatedImageAsync(
        Guid tenantId,
        Guid templateId,
        string kind,
        string originalFileName,
        string? claimedContentType,
        Stream contentStream,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty)
            throw new ValidationException("Valid TenantId is required.");

        if (!string.Equals(kind, "desktop", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(kind, "lockscreen", StringComparison.OrdinalIgnoreCase))
        {
            throw new ValidationException("Invalid image kind. Expected 'desktop' or 'lockscreen'.");
        }

        var safeOriginalName = Path.GetFileName(originalFileName ?? string.Empty);
        var ext = Path.GetExtension(safeOriginalName).ToLowerInvariant();
        if (string.IsNullOrEmpty(ext) || !AllowedExtensions.Contains(ext))
        {
            throw new ValidationException("Unsupported image format. Only .jpg, .jpeg, .png, and .bmp files are allowed.");
        }

        if (!string.IsNullOrWhiteSpace(claimedContentType) && !AllowedContentTypes.Contains(claimedContentType.Trim()))
        {
            throw new ValidationException($"Unsupported content type '{claimedContentType}'.");
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        long totalRead = 0;
        int read;
        while ((read = await contentStream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            totalRead += read;
            if (totalRead > _maxFileSizeBytes)
            {
                throw new ValidationException($"Image exceeds maximum allowed size of {_maxFileSizeBytes / (1024 * 1024)} MB.");
            }
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        if (totalRead == 0)
            throw new ValidationException("Uploaded image file is empty.");

        var bytes = buffer.ToArray();
        var (detectedFormat, contentType, width, height) = ValidateMagicBytesAndDimensions(bytes);

        if (!IsExtensionCompatible(ext, detectedFormat))
        {
            throw new ValidationException("File extension does not match actual image file signature.");
        }

        var sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var normalizedKind = kind.ToLowerInvariant();
        var normalizedExt = detectedFormat switch
        {
            "png" => ".png",
            "bmp" => ".bmp",
            _ => ".jpg"
        };

        var relativePath = Path.Combine("wallpapers", tenantId.ToString("N"), $"{templateId:N}-{normalizedKind}{normalizedExt}");
        var fullPath = ResolveSafePath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        var tempPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";
        await File.WriteAllBytesAsync(tempPath, bytes, cancellationToken);
        File.Move(tempPath, fullPath, overwrite: true);

        return new StoredWallpaperImageResult(
            FileName: string.IsNullOrWhiteSpace(safeOriginalName) ? $"{normalizedKind}{normalizedExt}" : safeOriginalName,
            StoragePath: relativePath.Replace('\\', '/'),
            ContentType: contentType,
            FileSizeBytes: bytes.LongLength,
            Sha256Hash: sha256,
            Width: width,
            Height: height
        );
    }

    public Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePath(storagePath);
        if (!File.Exists(fullPath))
            throw new NotFoundException("Wallpaper image file not found.");

        Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
        return Task.FromResult(stream);
    }

    public Task DeleteIfExistsAsync(string? storagePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(storagePath))
            return Task.CompletedTask;

        var fullPath = ResolveSafePath(storagePath);
        if (File.Exists(fullPath))
            File.Delete(fullPath);

        return Task.CompletedTask;
    }

    private string ResolveSafePath(string relativePath)
    {
        var rootFull = Path.GetFullPath(_storageRoot);
        var combined = Path.GetFullPath(Path.Combine(rootFull, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!combined.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ValidationException("Invalid storage path.");
        }
        return combined;
    }

    private static bool IsExtensionCompatible(string ext, string detectedFormat) => detectedFormat switch
    {
        "jpeg" => ext is ".jpg" or ".jpeg",
        "png" => ext == ".png",
        "bmp" => ext == ".bmp",
        _ => false
    };

    private static (string Format, string ContentType, int Width, int Height) ValidateMagicBytesAndDimensions(byte[] data)
    {
        // PNG: 89 50 4E 47 0D 0A 1A 0A + IHDR
        if (data.Length >= 24 &&
            data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47 &&
            data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A &&
            data[12] == (byte)'I' && data[13] == (byte)'H' && data[14] == (byte)'D' && data[15] == (byte)'R')
        {
            var width = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16, 4));
            var height = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20, 4));
            if (width <= 0 || height <= 0)
                throw new ValidationException("Invalid PNG image dimensions.");
            return ("png", "image/png", width, height);
        }

        // BMP: 42 4D ('BM') + DIB header
        if (data.Length >= 26 && data[0] == 0x42 && data[1] == 0x4D)
        {
            var dibSize = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(14, 4));
            int width, height;
            if (dibSize >= 40)
            {
                width = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(18, 4));
                height = Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(22, 4)));
            }
            else if (dibSize == 12 && data.Length >= 26)
            {
                width = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(18, 2));
                height = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(20, 2));
            }
            else
            {
                throw new ValidationException("Invalid BMP image header.");
            }

            if (width <= 0 || height <= 0)
                throw new ValidationException("Invalid BMP image dimensions.");
            return ("bmp", "image/bmp", width, height);
        }

        // JPEG: FF D8 FF ... SOF0..SOF3 / SOF5..SOF7 / SOF9..SOF11 / SOF13..SOF15
        if (data.Length >= 4 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
        {
            int pos = 2;
            while (pos + 4 < data.Length)
            {
                if (data[pos] != 0xFF)
                    break;

                while (pos < data.Length && data[pos] == 0xFF)
                    pos++;

                if (pos >= data.Length)
                    break;

                byte marker = data[pos++];
                if (marker == 0xD8 || marker == 0xD9 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7))
                    continue;

                if (pos + 2 > data.Length)
                    break;

                int segmentLength = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(pos, 2));
                if (segmentLength < 2 || pos + segmentLength > data.Length)
                    break;

                if (IsJpegSofMarker(marker) && segmentLength >= 7 && pos + 7 <= data.Length)
                {
                    int height = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(pos + 3, 2));
                    int width = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(pos + 5, 2));
                    if (width <= 0 || height <= 0)
                        throw new ValidationException("Invalid JPEG image dimensions.");
                    return ("jpeg", "image/jpeg", width, height);
                }

                pos += segmentLength;
            }

            throw new ValidationException("Could not decode valid JPEG dimensions.");
        }

        throw new ValidationException("Invalid or unsupported image payload. Only valid JPEG, PNG, and BMP images are permitted.");
    }

    private static bool IsJpegSofMarker(byte marker) =>
        marker is 0xC0 or 0xC1 or 0xC2 or 0xC3 or 0xC5 or 0xC6 or 0xC7 or 0xC9 or 0xCA or 0xCB or 0xCD or 0xCE or 0xCF;
}
