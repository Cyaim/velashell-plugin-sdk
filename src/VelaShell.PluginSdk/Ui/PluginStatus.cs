using System.Globalization;

namespace VelaShell.PluginSdk.Ui;

/// <summary>状态的轻重,决定插件管理里那句话的颜色。数值显式给出并且<b>只增不改</b>(线上按数值传)。</summary>
public enum PluginStatusLevel
{
    /// <summary>普通(缺省)。</summary>
    Normal = 0,

    /// <summary>需要留意(如「配置还没填完」)。</summary>
    Warning = 1,

    /// <summary>出错了,插件现在用不了或只剩一部分能用。</summary>
    Error = 2
}

/// <summary>状态旁边的那个按钮(<see cref="PluginStatus.Action" />)。</summary>
/// <remarks>可用版本:TBD(发版时替换)。</remarks>
/// <param name="Label">按钮文字(如「登录」「重建索引」)。超出 <see cref="PluginStatus.MaxActionLabelLength" /> 截断。</param>
/// <param name="ExecuteAsync">
/// 用户点了之后调用。在后台线程调用;异常由宿主捕获并记入插件日志,不会崩溃宿主。
/// 同一个按钮的上一次还没跑完时不会再调,插件不必自己防重入;令牌在插件停用时取消。
/// 隔离进程里这个委托留在插件进程,点击经 <c>ui/statusAction</c> 通知过来。
/// </param>
public sealed record PluginStatusAction(string Label, Func<CancellationToken, Task> ExecuteAsync);

/// <summary>
/// 插件在「插件管理」自己那一行上显示的一句状态(<see cref="IUiApi.SetPluginStatusAsync" />):
/// 如「未登录」配一个「登录」按钮,或「索引 80%」。
/// <para>
/// 只说<b>此刻是什么样</b>:要留存、可回看的事走 <see cref="PluginNotification" />,要排查的细节走日志。
/// 文字按纯文本显示,不解析 Markdown / HTML / 链接。
/// </para>
/// <para>可用版本:TBD(发版时替换)。</para>
/// </summary>
public sealed record PluginStatus
{
    /// <summary><see cref="Text" /> 的长度上限(字符);超出截断,不报错。</summary>
    public const int MaxTextLength = 120;

    /// <summary><see cref="PluginStatusAction.Label" /> 的长度上限(字符);超出截断,不报错。</summary>
    public const int MaxActionLabelLength = 30;

    /// <summary>状态文字:一行纯文本,本地化由插件自理。不要放机密 —— 宿主会把它存下来(见 <see cref="IUiApi.SetPluginStatusAsync" />)。</summary>
    public required string Text { get; init; }

    /// <summary>轻重,缺省 <see cref="PluginStatusLevel.Normal" />。</summary>
    public PluginStatusLevel Level { get; init; } = PluginStatusLevel.Normal;

    /// <summary>可选的按钮,至多一个;<see langword="null" /> = 只有文字。</summary>
    public PluginStatusAction? Action { get; init; }

    /// <summary>
    /// 宿主、PluginHost 与测试替身共用的校验与整理:控制字符与换行换成空格、去掉双向文本控制符与首尾空白,
    /// 超出上限的文字截断(不切断代理对)。本来就合格时返回自身。
    /// </summary>
    /// <returns>可以直接显示的状态。</returns>
    /// <exception cref="ArgumentException">文字或按钮文字为空,或按钮没有回调。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="Level" /> 不是已定义的值。</exception>
    public PluginStatus Normalize()
    {
        string text = Clean(Text, MaxTextLength);
        if (text.Length == 0)
        {
            throw new ArgumentException("Plugin status text must not be empty.", nameof(Text));
        }
        if (!Enum.IsDefined(Level))
        {
            throw new ArgumentOutOfRangeException(nameof(Level), Level, "Unknown plugin status level.");
        }
        PluginStatusAction? action = Action;
        if (action is not null)
        {
            string label = Clean(action.Label, MaxActionLabelLength);
            if (label.Length == 0 || action.ExecuteAsync is null)
            {
                throw new ArgumentException("A plugin status action needs a label and a callback.", nameof(Action));
            }
            if (label != action.Label)
            {
                action = action with { Label = label };
            }
        }
        return text == Text && ReferenceEquals(action, Action) ? this : this with { Text = text, Action = action };
    }

    private static string Clean(string? value, int maxLength)
    {
        // 行分隔符 / 段落分隔符不算控制字符,但照样会把一行撑成两行。
        string line = string.Concat((value ?? "").Where(c => !IsBidiControl(c)).Select(c => char.GetUnicodeCategory(c)
            is UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator ? ' ' : c)).Trim();
        if (line.Length <= maxLength)
        {
            return line;
        }
        int length = char.IsHighSurrogate(line[maxLength - 1]) ? maxLength - 1 : maxLength;
        return line[..length].TrimEnd();
    }

    /// <summary>能把一行字的显示顺序倒过来的那几个(U+061C、U+200E/F、U+202A–U+202E、U+2066–U+2069):留着,显示出来的就不是插件实际写的。</summary>
    private static bool IsBidiControl(char c) =>
        (int)c is 0x061C or 0x200E or 0x200F or (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069);
}
