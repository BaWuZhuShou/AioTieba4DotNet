namespace AioTieba4DotNet.Models.Contents;

/// <summary>
///     保存未识别内容片段的原始类型和文本。
/// </summary>
public sealed class FragUnknown : IFrag
{
    /// <summary>
    ///     获取内容片段的原始类型值。
    /// </summary>
    public string Type { get; init; } = string.Empty;

    /// <summary>
    ///     获取内容片段携带的文本。
    /// </summary>
    public override string Text { get; init; } = string.Empty;

    /// <summary>
    ///     获取表示此片段的类名。
    /// </summary>
    /// <returns>类名 <c>FragUnknown</c>。</returns>
    public override string GetFragType()
    {
        return nameof(FragUnknown);
    }

    /// <summary>
    ///     将片段转换为字典。
    /// </summary>
    /// <returns>以 <c>type</c> 保存原始类型、以 <c>text</c> 保存文本的字典。</returns>
    public override Dictionary<string, object> ToDict()
    {
        return new Dictionary<string, object> { ["type"] = Type, ["text"] = Text };
    }

    /// <summary>
    ///     生成此片段的文本表示。
    /// </summary>
    /// <returns>包含类名、原始类型和文本的字符串。</returns>
    public override string ToString()
    {
        return $"{GetFragType()} {nameof(Type)}: {Type}, {nameof(Text)}: {Text}";
    }
}
