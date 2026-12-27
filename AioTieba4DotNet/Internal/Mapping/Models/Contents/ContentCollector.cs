using AioTieba4DotNet.Models.Contents;

namespace AioTieba4DotNet.Internal.Mapping;

internal sealed class ContentCollector
{
    private readonly Content _content = new();

    internal void Add(IFrag fragment)
    {
        _content.Frags.Add(fragment);
        switch (fragment)
        {
            case FragText text:
                _content.Texts.Add(text);
                break;
            case FragAt at:
                _content.Ats.Add(at);
                break;
            case FragEmoji emoji:
                _content.Emojis.Add(emoji);
                break;
            case FragLink link:
                _content.Links.Add(link);
                break;
            case FragImage image:
                _content.Images.Add(image);
                break;
            case FragTiebaPlus plus:
                _content.TiebaPluses.Add(plus);
                break;
            case FragVideo video:
                _content.Video = video;
                break;
            case FragVoice voice:
                _content.Voice = voice;
                break;
        }
    }

    internal Content Complete()
    {
        for (var i = 0; i < _content.Frags.Count; i++)
            _content.Frags[i].Index = i;

        return _content;
    }
}
