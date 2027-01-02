namespace IIIF.Manifests.Serializer.ImageServer;

/// <summary>A request that can't be answered with an image. The message is sent to the client.</summary>
internal sealed class ImageApiException(int statusCode, string message, Exception? innerException = null) : Exception(message, innerException)
{
    public int StatusCode { get; } = statusCode;

    public static ImageApiException BadRequest(string message)
    {
        return new ImageApiException(400, message);
    }
}
