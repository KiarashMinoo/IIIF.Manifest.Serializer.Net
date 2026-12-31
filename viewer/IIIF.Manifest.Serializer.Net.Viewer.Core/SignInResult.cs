using IIIF.Manifests.Serializer.Properties;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Outcome of <see cref="ContentAuthenticator.SignInAsync" />.
/// </summary>
/// <param name="IsSignedIn">
///     Whether the server issued a token. That doesn't mean that the user may see everything there.
/// </param>
/// <param name="Error">
///     The error code of the specification, e.g. <c>missingAspect</c>; null on success, and when the server gave no
///     valid answer in time. Closing the window without logging in is one of the causes of an error.
/// </param>
/// <param name="Heading">Heading of the server's error message; empty if it gave none.</param>
/// <param name="Note">The server's error message; empty if it gave none. May contain HTML with Auth 1.0.</param>
public sealed record SignInResult(bool IsSignedIn, string? Error, IReadOnlyCollection<Label> Heading, IReadOnlyCollection<Label> Note);
