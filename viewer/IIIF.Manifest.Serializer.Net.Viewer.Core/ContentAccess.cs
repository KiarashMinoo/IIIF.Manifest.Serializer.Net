using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Properties.Services.Auth2.Responses;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Whether the user may see a resource, and what they can do if not.
/// </summary>
public sealed record ContentAccess
{
    internal static readonly ContentAccess Granted = new() { Status = AccessStatus.Granted };

    internal ContentAccess()
    {
    }

    /// <summary>Whether the resource can be shown.</summary>
    public AccessStatus Status { get; internal init; }

    /// <summary>
    ///     The ways for the user to get (full) access. Empty if access is granted, or if there is nothing the user can
    ///     do.
    /// </summary>
    public IReadOnlyList<AccessPrompt> Prompts { get; internal init; } = [];

    /// <summary>Heading of the server's explanation why access isn't granted; empty if it gave none.</summary>
    public IReadOnlyCollection<Label> Heading { get; internal init; } = [];

    /// <summary>The server's explanation why access isn't granted; empty if it gave none.</summary>
    public IReadOnlyCollection<Label> Note { get; internal init; } = [];

    /// <summary>
    ///     With Auth 2.0, the lesser versions to show instead. With Auth 1.0 this is empty, and the server delivers
    ///     the lesser version by itself.
    /// </summary>
    public IReadOnlyList<AuthResourceReference> Substitutes { get; internal init; } = [];

    /// <summary>With Auth 2.0, the resource to request in place of the original once access is granted; usually null.</summary>
    public AuthResourceReference? Location { get; internal init; }

    /// <summary>Joins the results of alternative checks, none of which granted access.</summary>
    internal ContentAccess Merge(ContentAccess other)
    {
        return this with
        {
            Status = (AccessStatus)Math.Min((int)Status, (int)other.Status),
            Prompts = Prompts.Concat(other.Prompts).GroupBy(x => (x.Service.Url, x.Service.TokenUrl)).Select(x => x.First()).ToList().AsReadOnly(),
            Substitutes = Substitutes.Concat(other.Substitutes).ToList().AsReadOnly(),
            Heading = Heading.Count > 0 || Note.Count > 0 ? Heading : other.Heading,
            Note = Heading.Count > 0 || Note.Count > 0 ? Note : other.Note
        };
    }
}
