using AioTieba4DotNet.Models.Contents;
using AioTieba4DotNet.Models.Threads;

namespace AioTieba4DotNet.Internal.Mapping;

internal static class CommentMapper
{
    internal static Comment FromTbData(SubPostList? dataProto)
    {
        if (dataProto == null) return new Comment { Content = ContentMapper.FromTbData((IEnumerable<PbContent>?)null) };

        var content = ContentMapper.FromTbData(dataProto.Content);
        long replyToId = 0;
        if (content.Frags.Count >= 2 && content.Frags[0] is FragText { Text: "回复 " } prefix)
        {
            // 每个原始项至多生成一个片段。回复 ID 取过滤前的第二项。
            replyToId = dataProto.Content[1].Uid;
            content.Texts.Remove(prefix);
            if (content.Frags[1] is FragText recipient) content.Texts.Remove(recipient);
            if (content.Frags[1] is FragAt mention) content.Ats.Remove(mention);
            content.Frags.RemoveRange(0, 2);
            TrimReplySeparator(content);
        }

        return new Comment
        {
            Content = content,
            Pid = dataProto.Id,
            User = UserInfoTMapper.FromTbData(dataProto.Author),
            AuthorId = dataProto.AuthorId,
            ReplyToId = replyToId,
            Agree = dataProto.Agree?.AgreeNum ?? 0,
            Disagree = dataProto.Agree?.DisagreeNum ?? 0,
            CreateTime = dataProto.Time
        };
    }

    private static void TrimReplySeparator(Content content)
    {
        if (content.Frags.Count == 0 || content.Frags[0] is not FragText first ||
            !first.Text.StartsWith(" :", StringComparison.CurrentCulture))
            return;

        // 收集时两份列表按顺序共享文本对象。此时首片段也是首文本，后续片段保留原下标。
        var trimmedText = first.Text[2..];
        if (trimmedText.Length == 0)
        {
            content.Frags.RemoveAt(0);
            content.Texts.RemoveAt(0);
            return;
        }

        var replacement = new FragText { Text = trimmedText };
        content.Frags[0] = replacement;
        content.Texts[0] = replacement;
    }
}
