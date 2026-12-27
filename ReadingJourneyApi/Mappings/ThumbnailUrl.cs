namespace ReadingJourneyApi.Mappings;

internal static class ThumbnailUrl
{
    internal static string? Normalize(string? value)
    {
        string? url = value?.Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return null;
        }

        const string googlePrefix = "http://books.google.com/";
        return url.StartsWith(googlePrefix, StringComparison.OrdinalIgnoreCase)
            ? "https://books.google.com/" + url[googlePrefix.Length..]
            : url;
    }
}
