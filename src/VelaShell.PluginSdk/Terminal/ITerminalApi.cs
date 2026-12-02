namespace VelaShell.PluginSdk.Terminal;

/// <summary>终端缓冲区中的一处搜索命中。</summary>
/// <param name="Line">缓冲区绝对行号(0 = 最旧的滚回行)。</param>
/// <param name="Text">该行完整文本。</param>
public sealed record TerminalMatch(int Line, string Text);

/// <summary>
/// 终端能力:读取/搜索会话的终端输出,以及(经用户授权)向终端回写输入。
/// 读取是**快照**(滚回 + 当前屏幕的行文本,不含颜色属性);
/// 回写走宿主既有的输入串行化队列,"如同用户键入" —— 绝不直写 SSH 流。
/// </summary>
public interface ITerminalApi
{
    /// <summary>读取终端缓冲区末尾至多 <paramref name="maxLines" /> 行(含滚回),按行拼接。</summary>
    Task<string> GetOutputAsync(string sessionId, int maxLines = 1000, CancellationToken cancellationToken = default);

    /// <summary>
    /// 在终端缓冲区中搜索。<paramref name="isRegex" /> 为 false 时做大小写不敏感的
    /// 子串匹配;为 true 时按 .NET 正则(带 1s 超时,非法表达式抛 <see cref="ArgumentException" />)。
    /// </summary>
    Task<IReadOnlyList<TerminalMatch>> SearchOutputAsync(string sessionId, string pattern, bool isRegex = false,
        int maxMatches = 100, CancellationToken cancellationToken = default);

    /// <summary>
    /// 向终端回写输入(如同用户键入,单次 ≤4KB;换行才会执行命令)。
    /// **需要用户授权**:宿主弹窗给出 仅本次 / 本次运行期间 / 始终允许 / 拒绝 四种选择,
    /// "始终允许"按插件持久化;被拒绝抛 <see cref="PluginPermissionDeniedException" />。
    /// </summary>
    Task WriteAsync(string sessionId, string input, CancellationToken cancellationToken = default);

    /// <summary>
    /// 宿主支持命令块动作(<see cref="RegisterCommandBlockAction" />)。旧宿主为 <see langword="false" />,
    /// 此时调用 <see cref="RegisterCommandBlockAction" /> 抛 <see cref="NotSupportedException" />。
    /// <para>可用版本:TBD(发版时替换)。</para>
    /// </summary>
    bool SupportsCommandBlockActions => false;

    /// <summary>
    /// 往终端侧栏的 OSC 133 命令块右键菜单里登记一个动作:用户右键一条命令块、点了它,宿主把那一块的快照
    /// (<see cref="TerminalCommandBlock" />)交给 <see cref="CommandBlockActionDescriptor.ExecuteAsync" />。
    /// 释放返回值即撤下;插件停用时宿主一并撤下。同 id 再登记替换前一份(语言切换时改文字用)。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 动作排在宿主自己的「复制这条命令」「重跑」之后。这条命令还在跑、或命令里夹着屏幕上看不见的字时宿主把它灰掉;
    /// 切不出命令(对端不报 B)但有输出时照样能点,快照里 <see cref="TerminalCommandBlock.Command" /> 为 <see langword="null" />。
    /// </para>
    /// <para>可用版本:TBD(发版时替换)。</para>
    /// </remarks>
    /// <exception cref="ArgumentException"><see cref="CommandBlockActionDescriptor.Id" /> 不以 <c>插件id.</c> 开头。</exception>
    /// <exception cref="NotSupportedException">宿主不支持(<see cref="SupportsCommandBlockActions" /> 为 <see langword="false" />)。</exception>
    IDisposable RegisterCommandBlockAction(CommandBlockActionDescriptor action) =>
        throw new NotSupportedException("This host does not support terminal command block actions.");
}
