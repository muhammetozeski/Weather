namespace Weather.Shared.Services;

/// <summary>
/// Key/value text storage the app can rely on offline. Each host supplies its own
/// implementation: the desktop app writes into the per-user app data folder, the web
/// app writes into a folder next to the site content.
/// </summary>
public interface IAppStorage
{
    Task<string?> ReadAsync(string key, CancellationToken cancellationToken = default);

    Task WriteAsync(string key, string content, CancellationToken cancellationToken = default);

    Task DeleteAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Keys currently present, so old cache entries can be swept.</summary>
    Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default);

    /// <summary>When the entry was last written, or null if it does not exist.</summary>
    Task<DateTimeOffset?> GetWriteTimeAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Bytes the entry occupies, or 0 if it does not exist.</summary>
    Task<long> GetSizeAsync(string key, CancellationToken cancellationToken = default);
}
