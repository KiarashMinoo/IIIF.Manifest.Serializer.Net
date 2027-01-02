using System.Text;
using IIIF.Manifests.Serializer.ImageServer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

// So that the methods are found without another using.
namespace Microsoft.AspNetCore.Builder;

/// <summary>Adds the IIIF image server to an ASP.NET Core application.</summary>
public static class ImageServerExtensions
{
    private const string LinkedJson = "application/ld+json";

    /// <summary>Registers the image server. <see cref="MapIiifImages" /> gives it an address.</summary>
    public static IServiceCollection AddIiifImageServer(this IServiceCollection services, Action<ImageServerOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.Configure(configure);
        services.AddSingleton<IiifImageServer>();
        return services;
    }

    /// <summary>
    ///     Serves the images at <c>{prefix}/3/{identifier}</c> for Image API 3.0 and <c>{prefix}/2/{identifier}</c> for 2.1.
    /// </summary>
    /// <returns>For further settings of these addresses, such as <c>RequireAuthorization</c> or <c>RequireRateLimiting</c>.</returns>
    public static RouteGroupBuilder MapIiifImages(this IEndpointRouteBuilder endpoints, string prefix = "/iiif")
    {
        // A wrong setting stops the application at the start, and not only the first request.
        var server = endpoints.ServiceProvider.GetRequiredService<IiifImageServer>();
        var group = endpoints.MapGroup(prefix);
        foreach (var version in new[] { ImageApiVersion.V3, ImageApiVersion.V2 })
        {
            var root = $"/{(int)version}/{{identifier}}";
            Map(root, context => RedirectAsync(context));
            Map($"{root}/info.json", context => SendInfoAsync(context, server, version));
            Map($"{root}/{{region}}/{{size}}/{{rotation}}/{{file}}", context => SendImageAsync(context, server, version));
        }

        return group;

        void Map(string pattern, Func<HttpContext, Task> handler)
        {
            group.MapMethods(pattern, [HttpMethods.Get, HttpMethods.Head], (RequestDelegate)(context => HandleAsync(context, handler)));
            // Browsers ask this without signing in.
            group.MapMethods(pattern, [HttpMethods.Options], (RequestDelegate)AnswerPreflight).WithMetadata(new AllowAnonymousAttribute());
        }
    }

    private static async Task HandleAsync(HttpContext context, Func<HttpContext, Task> handler)
    {
        context.Response.Headers.AccessControlAllowOrigin = "*";
        try
        {
            await handler(context);
        }
        catch (ImageApiException exception)
        {
            context.Response.StatusCode = exception.StatusCode;
            if (exception.StatusCode == StatusCodes.Status503ServiceUnavailable) context.Response.Headers.RetryAfter = "1";
            await context.Response.WriteAsync(exception.Message, context.RequestAborted);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // Viewers do this all the time, when the user moves on before all tiles have arrived.
        }
    }

    private static Task AnswerPreflight(HttpContext context)
    {
        var headers = context.Response.Headers;
        headers.AccessControlAllowOrigin = "*";
        headers.AccessControlAllowMethods = "GET, HEAD, OPTIONS";
        headers.AccessControlAllowHeaders = "*, Authorization";
        context.Response.StatusCode = StatusCodes.Status204NoContent;
        return Task.CompletedTask;
    }

    private static Task RedirectAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status303SeeOther;
        context.Response.Headers.Location = GetImageAddress(context, 0) + "/info.json";
        return Task.CompletedTask;
    }

    private static Task SendInfoAsync(HttpContext context, IiifImageServer server, ImageApiVersion version)
    {
        var image = server.Find(GetIdentifier(context));
        var json = ImageInfoDocument.Create(version, GetImageAddress(context, 1), image.Size, server.Options);
        var contentType = GetInfoContentType(context.Request.Headers.Accept.ToString(), version);
        context.Response.Headers.Vary = HeaderNames.Accept;
        return SendAsync(context, server, server.GetEntityTag(image, contentType + json), contentType, () => Task.FromResult(Encoding.UTF8.GetBytes(json)));
    }

    private static Task SendImageAsync(HttpContext context, IiifImageServer server, ImageApiVersion version)
    {
        var image = server.Find(GetIdentifier(context));
        var request = ImageRequest.Parse(version, image.Size, server.Options.MaxSideLength, Value("region"), Value("size"), Value("rotation"), Value("file"));
        var contentType = request.Format switch
        {
            ImageFormat.Png => "image/png",
            ImageFormat.Webp => "image/webp",
            _ => "image/jpeg"
        };
        return SendAsync(context, server, server.GetEntityTag(image, request.ToString()), contentType, () => server.RenderAsync(image, request, context.RequestAborted));

        string Value(string name) => (string)context.Request.RouteValues[name]!;
    }

    private static async Task SendAsync(HttpContext context, IiifImageServer server, string entityTag, string contentType, Func<Task<byte[]>> getContent)
    {
        // Comparing first saves producing an image that the browser already has.
        var known = context.Request.GetTypedHeaders().IfNoneMatch.Any(x => x.Tag == "*" || x.Tag == entityTag);
        var content = known ? null : await getContent();

        context.Response.Headers.ETag = entityTag;
        context.Response.Headers.CacheControl = server.Options.CacheControl;
        if (content is null)
        {
            context.Response.StatusCode = StatusCodes.Status304NotModified;
            return;
        }

        context.Response.ContentType = contentType;
        context.Response.ContentLength = content.Length;
        if (!HttpMethods.IsHead(context.Request.Method)) await context.Response.Body.WriteAsync(content, context.RequestAborted);
    }

    /// <summary>ASP.NET Core decodes the path except for slashes, which it can't tell apart afterwards.</summary>
    private static string GetIdentifier(HttpContext context)
    {
        return ((string)context.Request.RouteValues["identifier"]!).Replace("%2F", "/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The address of the image as the client sees it, without the last <paramref name="segments" /> segments of the request.</summary>
    private static string GetImageAddress(HttpContext context, int segments)
    {
        var path = context.Request.Path.Value!.TrimEnd('/');
        for (var i = 0; i <= segments; i++) path = path[..path.LastIndexOf('/')];
        return UriHelper.BuildAbsolute(context.Request.Scheme, context.Request.Host, context.Request.PathBase, path) + "/" + Uri.EscapeDataString(GetIdentifier(context));
    }

    private static string GetInfoContentType(string accept, ImageApiVersion version)
    {
        var wantsLinkedJson = accept.Contains(LinkedJson, StringComparison.OrdinalIgnoreCase) || (version == ImageApiVersion.V3 && accept is "" or "*/*");
        if (!wantsLinkedJson) return "application/json";
        return version == ImageApiVersion.V3 ? $"{LinkedJson};profile=\"http://iiif.io/api/image/3/context.json\"" : LinkedJson;
    }
}
