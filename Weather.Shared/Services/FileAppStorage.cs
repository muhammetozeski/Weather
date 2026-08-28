using Microsoft.Extensions.Logging;

namespace Weather.Shared.Services;

/// <summary>
/// File-backed <see cref="IAppStorage"/> used by both hosts; they only differ in which
/// directory they hand it. Writes go through a temp file and a replace so a crash or a
/// power cut can never leave a half-written cache entry behind.
/// </summary>
public sealed class FileAppStorage : IAppStorage
{
    private const int RetryCount = 3;
    private const string Extension = ".json";

    private readonly string _directory;
    private readonly ILogger<FileAppStorage> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public FileAppStorage(string directory, ILogger<FileAppStorage> logger)
    {
        _directory = directory;
        _logger = logger;

        // The directory is created on the first write, not here: an app that never gets far
        // enough to save anything should not leave empty folders behind.
    }

    /// <summary>Where the JSON files live. Shown in Settings so the user can find them.</summary>
    public string DirectoryPath => _directory;

    public async Task<string?> ReadAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = PathFor(key);

        for (var attempt = 1; attempt <= RetryCount; attempt++)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return null;
                }

                return await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (IOException ex) when (attempt < RetryCount)
            {
                // Another write may be replacing the file right now; give it a moment.
                _logger.LogDebug(ex, "Read of {Path} failed (attempt {Attempt}); retrying.", path, attempt);
                await Task.Delay(40 * attempt, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not read {Path}.", path);
                return null;
            }
        }

        _logger.LogWarning("Gave up reading {Path} after {Count} attempts.", path, RetryCount);
        return null;
    }

    public async Task WriteAsync(string key, string content, CancellationToken cancellationToken = default)
    {
        var path = PathFor(key);
        var temp = path + ".tmp";

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            for (var attempt = 1; attempt <= RetryCount; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(_directory);
                    await File.WriteAllTextAsync(temp, content, cancellationToken).ConfigureAwait(false);

                    if (File.Exists(path))
                    {
                        File.Replace(temp, path, destinationBackupFileName: null, ignoreMetadataErrors: true);
                    }
                    else
                    {
                        File.Move(temp, path);
                    }

                    return;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (IOException ex) when (attempt < RetryCount)
                {
                    _logger.LogDebug(ex, "Write of {Path} failed (attempt {Attempt}); retrying.", path, attempt);
                    await Task.Delay(50 * attempt, cancellationToken).ConfigureAwait(false);
                }
                catch (UnauthorizedAccessException ex)
                {
                    _logger.LogError(ex, "No permission to write {Path}.", path);
                    return;
                }
            }

            // Last resort: a plain overwrite is still better than losing the entry entirely.
            try
            {
                await File.WriteAllTextAsync(path, content, cancellationToken).ConfigureAwait(false);
                _logger.LogWarning("Fell back to a direct write for {Path}.", path);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not write {Path} at all.", path);
            }
        }
        finally
        {
            TryDeleteTemp(temp);
            _gate.Release();
        }
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = PathFor(key);

        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not delete {Path}.", path);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!Directory.Exists(_directory))
            {
                return Task.FromResult<IReadOnlyList<string>>([]);
            }

            var keys = Directory
                .EnumerateFiles(_directory, "*" + Extension)
                .Select(Path.GetFileNameWithoutExtension)
                .Where(name => name is not null && name.StartsWith(prefix, StringComparison.Ordinal))
                .Select(name => name!)
                .ToList();

            return Task.FromResult<IReadOnlyList<string>>(keys);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not list entries in {Directory}.", _directory);
            return Task.FromResult<IReadOnlyList<string>>([]);
        }
    }

    public Task<DateTimeOffset?> GetWriteTimeAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = PathFor(key);

        try
        {
            return Task.FromResult<DateTimeOffset?>(
                File.Exists(path) ? File.GetLastWriteTimeUtc(path) : null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not stat {Path}.", path);
            return Task.FromResult<DateTimeOffset?>(null);
        }
    }

    public Task<long> GetSizeAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = PathFor(key);

        try
        {
            var info = new FileInfo(path);
            return Task.FromResult(info.Exists ? info.Length : 0L);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not measure {Path}.", path);
            return Task.FromResult(0L);
        }
    }

    private string PathFor(string key) => Path.Combine(_directory, Sanitize(key) + Extension);

    private static string Sanitize(string key)
    {
        Span<char> buffer = stackalloc char[key.Length];
        var invalid = Path.GetInvalidFileNameChars();

        for (var i = 0; i < key.Length; i++)
        {
            buffer[i] = invalid.Contains(key[i]) ? '_' : key[i];
        }

        return new string(buffer);
    }

    private void TryDeleteTemp(string temp)
    {
        try
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not remove the temp file {Temp}.", temp);
        }
    }
}
