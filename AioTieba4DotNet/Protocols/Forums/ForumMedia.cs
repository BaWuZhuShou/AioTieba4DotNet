using AioTieba4DotNet.Api.GetImages;
using AioTieba4DotNet.Models.Forums;
using AioTieba4DotNet.Transport;

namespace AioTieba4DotNet.Protocols;

internal sealed class ForumMedia(TiebaOperationDispatcher dispatcher)
{
    internal async Task<ForumImageBytes> GetImageBytesAsync(string imageUrl,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var imageUri = ValidateImageUri(imageUrl);

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<ForumImageBytes>(
                nameof(GetImageBytesAsync),
                TiebaOperationCapabilities.HttpOnly(),
                (session, ct) => new GetImages(session.HttpCore).RequestBytesAsync(imageUri, ct)),
            cancellationToken);
    }

    internal async Task<ForumImage> GetImageAsync(string imageUrl, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var imageUri = ValidateImageUri(imageUrl);

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<ForumImage>(
                nameof(GetImageAsync),
                TiebaOperationCapabilities.HttpOnly(),
                (session, ct) => new GetImages(session.HttpCore).RequestAsync(imageUri, ct)),
            cancellationToken);
    }

    internal async Task<ForumImage> GetImageByHashAsync(string rawHash, ForumImageSize size = ForumImageSize.Small,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateRequiredText(rawHash, nameof(rawHash));

        var imageUrl = size switch
        {
            ForumImageSize.Small => $"http://imgsrc.baidu.com/forum/w=720;q=60;g=0/sign=__/{rawHash}.jpg",
            ForumImageSize.Medium => $"http://imgsrc.baidu.com/forum/w=960;q=60;g=0/sign=__/{rawHash}.jpg",
            ForumImageSize.Large => $"http://imgsrc.baidu.com/forum/pic/item/{rawHash}.jpg",
            _ => null
        };
        if (imageUrl is null)
            return new ForumImage();

        var imageUri = new Uri(imageUrl);

        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<ForumImage>(
                nameof(GetImageByHashAsync),
                TiebaOperationCapabilities.HttpOnly(),
                (session, ct) => new GetImages(session.HttpCore).RequestAsync(imageUri, ct)),
            cancellationToken);
    }

    internal async Task<ForumImage> GetPortraitAsync(string portrait, ForumImageSize size = ForumImageSize.Small,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateRequiredText(portrait, nameof(portrait));

        var path = size switch
        {
            ForumImageSize.Small => "n",
            ForumImageSize.Medium => string.Empty,
            ForumImageSize.Large => "h",
            _ => null
        };
        if (path is null)
            return new ForumImage();

        var imageUri = new Uri($"http://tb.himg.baidu.com/sys/portrait{path}/item/{portrait}");
        return await dispatcher.ExecuteAsync(
            new TiebaOperationDescriptor<ForumImage>(
                nameof(GetPortraitAsync),
                TiebaOperationCapabilities.HttpOnly(),
                (session, ct) => new GetImages(session.HttpCore).RequestAsync(imageUri, ct)),
            cancellationToken);
    }

    private static void ValidateRequiredText(string value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("Value must not be empty.", paramName);
    }

    private static Uri ValidateImageUri(string imageUrl)
    {
        if (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var imageUri) ||
            (imageUri.Scheme != Uri.UriSchemeHttp && imageUri.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("Image url must be an absolute http/https URL.", nameof(imageUrl));

        return imageUri;
    }
}
