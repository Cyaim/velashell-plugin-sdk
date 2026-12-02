namespace VelaShell.PluginSdk.Terminal;

/// <summary>
/// 用户在终端侧栏右键一条 OSC 133 命令块、点了插件登记的动作时,宿主交给插件的那一块的快照。
/// </summary>
/// <remarks>
/// <para>
/// <b>只在用户点了之后才交出去</b>:插件拿不到用户没点过的块,也不能自己枚举命令块。
/// 宿主在菜单弹出那一刻切好快照,插件拿到的就是用户此刻在菜单里点的那一块。
/// </para>
/// <para>
/// <b>输出已经清洗过</b>:控制字符与 SGR 8 隐藏的字(屏幕上看不见)由宿主剔掉,只留块尾若干行
/// (上限由宿主定,丢掉的行数见 <see cref="OmittedLines" />)。隐藏的字是往下游(比如模型)夹带指令的通道,
/// 剔过没有见 <see cref="HadHiddenText" />。命令里夹着隐藏内容的块(多半是输出里伪造的标记)宿主根本不给点。
/// </para>
/// <para>可用版本:TBD(发版时替换)。</para>
/// </remarks>
/// <param name="SessionId">块所在会话的 id(与 <see cref="Sessions.SessionInfo.SessionId" /> 同一套)。</param>
/// <param name="Command">用户敲的命令;对端 shell 集成不报命令起点(OSC 133 的 B)时为 <see langword="null" />。</param>
/// <param name="Output">块尾的输出;逻辑行之间用 <c>\n</c>,没有输出时为空串。</param>
/// <param name="ExitCode">退出码;对端没报时为 <see langword="null" /> —— 未知,不等于成功。</param>
public sealed record TerminalCommandBlock(string SessionId, string? Command, string Output, int? ExitCode)
{
    /// <summary>宿主从输出前面丢掉的逻辑行数;0 = 一行没丢。</summary>
    public int OmittedLines { get; init; }

    /// <summary>输出里有被剔掉的隐藏内容(SGR 8 的字、控制字符)。</summary>
    public bool HadHiddenText { get; init; }

    /// <summary>shell 上报的工作目录(OSC 7 等);没报时为 <see langword="null" />。</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>
    /// 给人或模型读的主机描述:SSH 会话是 <c>用户@主机</c>(端口不是 22 时带上),本地终端是 <c>local: shell 名</c>;
    /// 说不清时为 <see langword="null" />。只作展示,不要拿它去连接。
    /// </summary>
    public string? Host { get; init; }

    /// <summary>已知失败(退出码非 0)。</summary>
    public bool Failed => ExitCode is not null and not 0;
}

/// <summary>插件往终端侧栏的命令块右键菜单里登记的一个动作(<see cref="ITerminalApi.RegisterCommandBlockAction" />)。</summary>
/// <remarks>可用版本:TBD(发版时替换)。</remarks>
/// <param name="Id">动作 id,必须以 <c>插件id.</c> 开头(与命令同一条命名空间规则)。</param>
/// <param name="Title">菜单文字。语言切换时按同 id 重新登记即可替换。</param>
/// <param name="ExecuteAsync">
/// 用户点了之后调用。在后台线程调用;异常由宿主捕获并记入插件日志,不会崩溃宿主。
/// </param>
public sealed record CommandBlockActionDescriptor(
    string Id,
    string Title,
    Func<TerminalCommandBlock, CancellationToken, Task> ExecuteAsync)
{
    /// <summary>
    /// 块已知失败(退出码非 0)时改用的菜单文字(如「让 AI 看看为什么失败」);<see langword="null" /> = 一律用 <see cref="Title" />。
    /// </summary>
    public string? FailedTitle { get; init; }
}
