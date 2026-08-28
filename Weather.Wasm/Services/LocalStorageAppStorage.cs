using System.Text;
using Microsoft.JSInterop;
using Weather.Shared.Services;

namespace Weather.Wasm.Services;

/// <summary>
/// Browser-backed <see cref="IAppStorage"/>. The other hosts get a folder; this one gets
/// localStorage, which survives a reload and a closed tab but is scoped to the origin.
/// </summary>
/// <remarks>
/// Two things the file system gives away for free have to be stored by hand here: the
/// write time, which the browser does not record, and the size, which is derived from the
/// content. Each entry therefore keeps a companion key holding its write timestamp.
/// </remarks>
public sealed class LocalStorageAppStorage : IAppStorage
{
    /// <summary>Appended to an entry's key to hold its write time. Kept out of key listings.</summary>
    private const string TimeSuffix = "::written";

    private readonly IJSRuntime _js;
    private readonly string _prefix;
    private readonly ILogger<LocalStorageAppStorage> _logger;

    public LocalStorageAppStorage(IJSRuntime js, string prefix, ILogger<LocalStorageAppStorage> logger)
    {
        _js = js;
        _prefix = prefix;
        _logger = logger;
    }

    /// <summary>Shown in Settings where the desktop app shows a folder path.</summary>
    public string DirectoryPath => "localStorage / " + _prefix;

    public async Task<string?> ReadAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            return await _js.InvokeAsync<string?>("weatherStorage.get", cancellationToken, _prefix + key);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (JSException ex)
        {
            // A blocked or unavailable localStorage (private mode, storage disabled) reads
            // as "nothing saved" rather than as a failure: the app can still run online.
            _logger.LogWarning(ex, "Browser storage refused a read of {Key}; treating it as absent.", key);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not read {Key} from browser storage.", key);
            return null;
        }
    }

    public async Task WriteAsync(string key, string content, CancellationToken cancellationToken = default)
    {
        var full = _prefix + key;
        var written = DateTimeOffset.UtcNow.ToString("O");

        try
        {
            // The script reports back rather than throwing on a full store: it first drops
            // the oldest entries under this prefix and retries, because a dropped forecast
            // only costs a round trip while a lost write would look like a saved setting.
            var outcome = await _js.InvokeAsync<string>(
                "weatherStorage.set", cancellationToken, full, content, written, _prefix, TimeSuffix);

            switch (outcome)
            {
                case "ok":
                    break;

                case "evicted":
                    _logger.LogInformation(
                        "Browser storage was full; older entries under {Prefix} were dropped to save {Key}.",
                        _prefix, key);
                    break;

                default:
                    _logger.LogWarning(
                        "Browser storage could not save {Key} ({Outcome}); the value is kept in memory only.",
                        key, outcome);
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Nothing to fall back to — an unwritable store means this session keeps its
            // state in memory and the next visit starts fresh. Losing the write is better
            // than taking the app down with it.
            _logger.LogError(ex, "Could not write {Key} to browser storage.", key);
        }
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            await _js.InvokeVoidAsync("weatherStorage.remove", cancellationToken, _prefix + key, TimeSuffix);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not delete {Key} from browser storage.", key);
        }
    }

    public async Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default)
    {
        try
        {
            var keys = await _js.InvokeAsync<string[]>(
                "weatherStorage.keys", cancellationToken, _prefix + prefix, TimeSuffix);

            // Hand back the caller's own key space, not the storage-wide one.
            return keys.Select(k => k[_prefix.Length..]).ToList();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not list entries under {Prefix} in browser storage.", _prefix + prefix);
            return [];
        }
    }

    public async Task<DateTimeOffset?> GetWriteTimeAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            var stamp = await _js.InvokeAsync<string?>(
                "weatherStorage.get", cancellationToken, _prefix + key + TimeSuffix);

            if (string.IsNullOrEmpty(stamp))
            {
                return null;
            }

            return DateTimeOffset.TryParse(
                stamp,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind,
                out var parsed)
                ? parsed
                : null;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not read the write time of {Key} from browser storage.", key);
            return null;
        }
    }

    public async Task<long> GetSizeAsync(string key, CancellationToken cancellationToken = default)
    {
        var content = await ReadAsync(key, cancellationToken).ConfigureAwait(false);

        // localStorage keeps UTF-16 in memory but the figure the app shows is meant to be
        // comparable with the file sizes the desktop host reports, so measure it as UTF-8.
        return content is null ? 0 : Encoding.UTF8.GetByteCount(content);
    }
}
