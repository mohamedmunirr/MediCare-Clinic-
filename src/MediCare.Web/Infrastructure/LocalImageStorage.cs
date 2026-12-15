using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace MediCare.Web.Infrastructure;

public interface IImageStorage
{
    /// <summary>Validates and stores the image. Never deletes anything: call <see cref="DeleteIfLocalUpload"/> for the OLD file only after the database save succeeded.</summary>
    Task<(bool Success, string? Url, string? Error)> SaveImageAsync(
        IFormFile file,
        string subfolder,
        CancellationToken ct = default);

    void DeleteIfLocalUpload(string? relativeUrl);
}

public sealed class LocalImageStorage : IImageStorage
{
    private const long MaxFileSizeBytes = 5 * 1024 * 1024; // 5 MB
    private static readonly HashSet<string> AllowedSubfolders = new(StringComparer.Ordinal) { "doctors", "home" };
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp" };
    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp" };

    private readonly string _uploadsRoot;

    public LocalImageStorage(IWebHostEnvironment env, IConfiguration config)
        => _uploadsRoot = ResolveRoot(env, config);

    /// <summary>Config key Storage:UploadsRoot lets production point at a folder that survives deployments (e.g. /home/uploads on Azure).</summary>
    public static string ResolveRoot(IWebHostEnvironment env, IConfiguration config)
    {
        var configured = config["Storage:UploadsRoot"];
        return string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(env.ContentRootPath, "App_Data", "uploads")
            : Path.GetFullPath(configured);
    }

    public async Task<(bool Success, string? Url, string? Error)> SaveImageAsync(
        IFormFile file, string subfolder, CancellationToken ct = default)
    {
        if (file is null || file.Length == 0)
            return (false, null, "Please select an image file.");
        if (!AllowedSubfolders.Contains(subfolder))
            return (false, null, "Invalid upload location.");
        if (file.Length > MaxFileSizeBytes)
            return (false, null, "Image size must not exceed 5 MB.");

        var ext = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(ext) || !AllowedExtensions.Contains(ext))
            return (false, null, "Only JPG, PNG, and WEBP images are allowed.");
        if (!AllowedContentTypes.Contains(file.ContentType))
            return (false, null, "Invalid image content type.");

        // The extension and content type come from the browser, so check the real file signature too.
        await using (var probe = file.OpenReadStream())
        {
            var header = new byte[12];
            var read = await probe.ReadAsync(header.AsMemory(0, header.Length), ct);
            if (!LooksLikeImage(header, read))
                return (false, null, "The file is not a valid JPG, PNG, or WEBP image.");
        }

        var targetDir = Path.Combine(_uploadsRoot, subfolder);
        Directory.CreateDirectory(targetDir);

        var fileName = $"{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        var fullPath = Path.Combine(targetDir, fileName);
        await using (var stream = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await file.CopyToAsync(stream, ct);
        }

        return (true, $"/uploads/{subfolder}/{fileName}", null);
    }

    public void DeleteIfLocalUpload(string? relativeUrl)
    {
        if (string.IsNullOrWhiteSpace(relativeUrl) || !relativeUrl.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
            return;

        var relativePath = relativeUrl["/uploads/".Length..].Replace('/', Path.DirectorySeparatorChar);
        var fullPath = Path.GetFullPath(Path.Combine(_uploadsRoot, relativePath));
        var root = Path.GetFullPath(_uploadsRoot) + Path.DirectorySeparatorChar;

        // Never delete outside the uploads folder, whatever the stored value says.
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return;

        try { if (File.Exists(fullPath)) File.Delete(fullPath); }
        catch (IOException) { /* a locked or missing leftover file must not fail the request */ }
        catch (UnauthorizedAccessException) { }
    }

    private static bool LooksLikeImage(byte[] h, int n)
    {
        if (n >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) return true;                                   // JPEG
        if (n >= 8 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47 &&
                      h[4] == 0x0D && h[5] == 0x0A && h[6] == 0x1A && h[7] == 0x0A) return true;                     // PNG
        if (n >= 12 && h[0] == 'R' && h[1] == 'I' && h[2] == 'F' && h[3] == 'F' &&
                       h[8] == 'W' && h[9] == 'E' && h[10] == 'B' && h[11] == 'P') return true;                      // WEBP
        return false;
    }
}
