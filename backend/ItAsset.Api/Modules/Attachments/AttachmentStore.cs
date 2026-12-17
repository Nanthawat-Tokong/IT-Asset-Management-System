namespace ItAsset.Api.Modules.Attachments;

public sealed class AttachmentOptions
{
    public const string Section = "Attachments";

    /// <summary>Folder for the files. Outside the web root; in production a Docker volume (see deploy/).</summary>
    public string Root { get; set; } = "";
}

public interface IAttachmentStore
{
    Task SaveAsync(string key, Stream content, CancellationToken ct);

    /// <summary>Null when the file is missing.</summary>
    Stream? OpenRead(string key);

    void Delete(string key);
}

/// <summary>Files under <see cref="AttachmentOptions.Root"/>, at keys the service builds from ids alone.</summary>
public sealed class FileSystemAttachmentStore(Microsoft.Extensions.Options.IOptions<AttachmentOptions> options, IWebHostEnvironment environment)
    : IAttachmentStore
{
    private string Root => Path.GetFullPath(string.IsNullOrWhiteSpace(options.Value.Root)
        ? Path.Combine(environment.ContentRootPath, "App_Data", "attachments")
        : options.Value.Root);

    public async Task SaveAsync(string key, Stream content, CancellationToken ct)
    {
        var path = PathOf(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".part";
        await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            await content.CopyToAsync(file, ct);
        }

        File.Move(temporary, path);
    }

    public Stream? OpenRead(string key)
    {
        var path = PathOf(key);
        return File.Exists(path) ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true) : null;
    }

    public void Delete(string key)
    {
        var path = PathOf(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    /// <summary>Refuses any key that would leave the root, as a last line of defence.</summary>
    private string PathOf(string key)
    {
        var root = Root;
        var path = Path.GetFullPath(Path.Combine(root, key));
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Attachment key outside the store");
        }

        return path;
    }
}
