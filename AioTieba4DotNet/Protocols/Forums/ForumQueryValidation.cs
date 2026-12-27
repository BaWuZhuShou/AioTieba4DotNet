namespace AioTieba4DotNet.Protocols;

internal static class ForumQueryValidation
{
    internal static void ValidateForumId(ulong fid)
    {
        if (fid == 0)
            throw new ArgumentOutOfRangeException(nameof(fid), fid, "Forum id must be positive.");
    }

    internal static void ValidateRequiredText(string value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("Value must not be empty.", paramName);
    }
}
