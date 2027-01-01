namespace IIIF.Manifests.Serializer.Viewer.Maui;

/// <summary>
///     The cookies of the browser, for requests outside of it. Can be used from any thread.
/// </summary>
internal interface ICookieJar
{
    /// <summary>Returns the value of the Cookie header for a request; empty if there are no cookies.</summary>
    string GetHeader(Uri url);

    /// <summary>Keeps a cookie that came with a response.</summary>
    /// <param name="url">The request.</param>
    /// <param name="header">Value of the Set-Cookie header.</param>
    void Store(Uri url, string header);
}
