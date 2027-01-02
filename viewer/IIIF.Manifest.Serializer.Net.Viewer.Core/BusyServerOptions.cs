namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     How long and how often a <see cref="BusyServerRetry" /> waits for a server.
/// </summary>
public sealed record BusyServerOptions
{
    /// <summary>How often a server is asked again before its requests fail; 5 by default. 0 turns waiting off.</summary>
    public int MaxRetries { get; init; } = 5;

    /// <summary>
    ///     The wait before the first retry, doubled for each further one; 1 second by default. If the server asks for a
    ///     longer wait with <c>Retry-After</c>, that applies instead.
    /// </summary>
    public TimeSpan FirstDelay { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>
    ///     The longest wait between two tries; 1 minute by default. If the server asks for more, requests to it fail at
    ///     once instead of being sent too early.
    /// </summary>
    public TimeSpan MaxDelay { get; init; } = TimeSpan.FromMinutes(1);
}
