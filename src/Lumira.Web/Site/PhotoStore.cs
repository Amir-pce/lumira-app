using Lumira.Web.Booking;
using Lumira.Web.Data;

namespace Lumira.Web.Site;

/// <summary>
/// Uploaded pictures on disk, outside wwwroot. The panel sends each one already resized to two
/// sizes, so nothing here decodes an image: it checks that a file is what it claims to be and
/// stores it under a name of its own.
/// </summary>
public class PhotoStore
{
    public const string Url = "/photos";
    private const long MaxBytes = 3_000_000;
    public string Folder { get; }

    public PhotoStore(IConfiguration config, IWebHostEnvironment env)
    {
        Folder = Path.GetFullPath(config["Photos:Folder"] ?? "App_Data/photos", env.ContentRootPath);
        Directory.CreateDirectory(Folder);
    }

    public async Task<(string Src, string Ext)> SaveAsync(IFormFile? large, IFormFile? small, CancellationToken ct)
    {
        if (large is null || small is null) throw new UserError("یک عکس انتخاب کنید.");
        var (l, s) = (await ReadAsync(large, ct), await ReadAsync(small, ct));
        if (l.Ext != s.Ext) throw new UserError("این فایل عکس JPG یا WebP نیست.");
        var name = Guid.NewGuid().ToString("n");
        await File.WriteAllBytesAsync(Path.Combine(Folder, $"{name}-l.{l.Ext}"), l.Bytes, ct);
        await File.WriteAllBytesAsync(Path.Combine(Folder, $"{name}-s.{s.Ext}"), s.Bytes, ct);
        return ($"{Url}/{name}", l.Ext);
    }

    /// <summary>Deletes the files of an uploaded photo. Sample pictures belong to the program and stay.</summary>
    public void Delete(Photo photo)
    {
        if (!photo.Src.StartsWith(Url + "/")) return;
        foreach (var url in new[] { photo.Large, photo.Small }) File.Delete(Path.Combine(Folder, Path.GetFileName(url)));
    }

    private static async Task<(byte[] Bytes, string Ext)> ReadAsync(IFormFile file, CancellationToken ct)
    {
        if (file.Length > MaxBytes) throw new UserError("حجم عکس زیاد است.");
        using var memory = new MemoryStream();
        await file.CopyToAsync(memory, ct);
        var b = memory.ToArray();
        // The first bytes say what a file is; its name and declared type only say what someone called it.
        if (b.Length > 12 && b is [0xFF, 0xD8, 0xFF, ..]) return (b, "jpg");
        if (b.Length > 12 && b.AsSpan(0, 4).SequenceEqual("RIFF"u8) && b.AsSpan(8, 4).SequenceEqual("WEBP"u8)) return (b, "webp");
        throw new UserError("این فایل عکس JPG یا WebP نیست.");
    }
}
