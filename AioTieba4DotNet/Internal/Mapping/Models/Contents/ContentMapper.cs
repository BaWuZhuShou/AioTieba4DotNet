using AioTieba4DotNet.Models.Contents;
using Google.Protobuf.Collections;

namespace AioTieba4DotNet.Internal.Mapping;

internal static class ContentMapper
{
    private enum PbSource
    {
        Thread,
        SharedThread,
        Post
    }

    internal static Content FromTbData(ThreadInfo.Types.OriginThreadInfo threadInfo)
    {
        var collector = Collect(threadInfo.Content, PbSource.SharedThread);
        AppendMedia(collector, threadInfo.VideoInfo, threadInfo.VoiceInfo);
        return collector.Complete();
    }

    internal static Content FromTbData(ThreadInfo? threadInfo)
    {
        if (threadInfo is null) return MissingContent();

        var collector = Collect(threadInfo.FirstPostContent, PbSource.Thread);
        AppendMedia(collector, threadInfo.VideoInfo, threadInfo.VoiceInfo);
        return collector.Complete();
    }

    internal static Content FromTbData(PostInfoList.Types.PostInfoContent postInfoContent)
    {
        var collector = new ContentCollector();
        foreach (var fragment in postInfoContent.PostContent)
        {
            var type = (uint)fragment.Type;
            switch (type)
            {
                case 0 or 4 or 9 or 18 or 27 or 44:
                    collector.Add(FragTextMapper.FromTbData(fragment));
                    break;
                case 1:
                    collector.Add(FragLinkMapper.FromTbData(fragment));
                    break;
                case 2 or 11:
                    collector.Add(new FragEmoji { Id = fragment.Text });
                    break;
                case 10:
                    collector.Add(new FragVoice
                    {
                        Md5 = fragment.VoiceMd5,
                        Duration = (int)(double.TryParse(fragment.DuringTime, out var ms) ? ms / 1000 : 0)
                    });
                    break;
                default:
                    Console.WriteLine($"Unknown fragment type. type: {type}");
                    break;
            }
        }

        return collector.Complete();
    }

    internal static Content FromTbData(PostInfoList dataRes)
    {
        // 完整记录的首帖使用楼层片段规则，随后才追加独立媒体。
        var collector = Collect(dataRes.FirstPostContent, PbSource.Post);
        foreach (var media in dataRes.Media)
        {
            if (media.Type != 5) collector.Add(FragImageMapper.FromTbData(media));
        }

        var video = dataRes.VideoInfo is { VideoWidth: > 0 } ? dataRes.VideoInfo : null;
        AppendMedia(collector, video, dataRes.VoiceInfo);
        return collector.Complete();
    }

    internal static Content FromTbData(IEnumerable<PbContent>? contentProtos) =>
        contentProtos is null ? MissingContent() : Collect(contentProtos, PbSource.Post).Complete();

    private static Content MissingContent() => new() { Voice = new FragVoice(), Video = new FragVideo() };

    private static ContentCollector Collect(IEnumerable<PbContent> fragments, PbSource source)
    {
        var collector = new ContentCollector();
        foreach (var fragment in fragments)
        {
            switch (fragment.Type)
            {
                case 0 or 4 or 9 or 18 or 27 or 44:
                    collector.Add(FragTextMapper.FromTbData(fragment));
                    break;
                case 1:
                    collector.Add(FragLinkMapper.FromTbData(fragment));
                    break;
                case 2:
                    collector.Add(FragAtMapper.FromTbData(fragment));
                    break;
                case 11:
                    collector.Add(FragEmojiMapper.FromTbData(fragment));
                    break;
                case 3 or 20:
                    collector.Add(FragImageMapper.FromTbData(fragment));
                    break;
                case 35 or 36 or 37:
                    collector.Add(FragTiebaPlusMapper.FromTbData(fragment));
                    break;
                case 10:
                    if (source != PbSource.Thread) collector.Add(FragVoiceMapper.FromTbData(fragment));
                    break;
                case 5:
                    if (source == PbSource.Post) collector.Add(FragVideoMapper.FromTbData(fragment));
                    break;
                case 34:
                    break;
                default:
                    if (source != PbSource.Post) Console.WriteLine($"Unknown fragment type. type: {fragment.Type}");
                    break;
            }
        }

        return collector;
    }

    private static void AppendMedia(ContentCollector collector, VideoInfo? video, RepeatedField<Voice> voices)
    {
        if (video is not null) collector.Add(FragVideoMapper.FromTbData(video));
        if (voices.Count > 0) collector.Add(FragVoiceMapper.FromTbData(voices[0]));
    }
}
