namespace GraceKey;

/// <summary>Where the app keeps its license. Use <see cref="FileLicenseStorage"/>, or write your own.</summary>
public interface ILicenseStorage
{
    /// <summary>Returns the saved text, or null if nothing was saved yet.</summary>
    Task<string?> ReadAsync();

    /// <summary>Replaces the saved text.</summary>
    Task WriteAsync(string text);
}

/// <summary>Keeps the license in one file.</summary>
public sealed class FileLicenseStorage : ILicenseStorage
{
    private readonly string _path;

    /// <summary>Uses this file. Its folder is created when needed.</summary>
    /// <param name="path">Full path. Each app needs its own file.</param>
    public FileLicenseStorage(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("GraceKey: path is required", nameof(path));
        _path = Path.GetFullPath(path);
    }

    /// <inheritdoc />
    public Task<string?> ReadAsync() => Task.FromResult(File.Exists(_path) ? File.ReadAllText(_path) : null);

    /// <inheritdoc />
    public Task WriteAsync(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);

        // Write a second file and swap it in, so a power cut cannot leave half a license behind.
        var temporary = $"{_path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew))
            {
                var bytes = TextCodec.ToUtf8(text);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(_path)) File.Replace(temporary, _path, null);
            else File.Move(temporary, _path);
        }
        finally
        {
            File.Delete(temporary);
        }

        return Task.CompletedTask;
    }
}
