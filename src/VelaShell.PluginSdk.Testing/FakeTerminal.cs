using System.Text.RegularExpressions;
using VelaShell.PluginSdk.Terminal;

namespace VelaShell.PluginSdk.Testing;

/// <summary>
/// <see cref="ITerminalApi" /> 的测试替身:每会话一段可预置的输出行;
/// 回写默认允许并记录,可切 <see cref="DenyWrites" /> 模拟用户拒绝。
/// </summary>
public sealed class FakeTerminal : ITerminalApi
{
    /// <summary>每会话的输出行(测试直接预置)。</summary>
    public Dictionary<string, List<string>> Output { get; } = [with(StringComparer.Ordinal)];

    /// <summary>已回写记录:(sessionId, input)。</summary>
    public List<(string SessionId, string Input)> Writes { get; } = [];

    /// <summary>为 true 时 <see cref="WriteAsync" /> 抛 <see cref="PluginPermissionDeniedException" />。</summary>
    public bool DenyWrites { get; set; }

    private List<string> Lines(string sessionId) =>
        Output.TryGetValue(sessionId, out List<string>? lines) ? lines : Output[sessionId] = [];

    /// <inheritdoc />
    public Task<string> GetOutputAsync(string sessionId, int maxLines = 1000, CancellationToken cancellationToken = default)
    {
        List<string> lines = Lines(sessionId);
        return Task.FromResult(string.Join('\n', lines.TakeLast(maxLines)));
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<TerminalMatch>> SearchOutputAsync(string sessionId, string pattern, bool isRegex = false,
        int maxMatches = 100, CancellationToken cancellationToken = default)
    {
        List<TerminalMatch> matches = [];
        List<string> lines = Lines(sessionId);
        for (int i = 0; i < lines.Count && matches.Count < maxMatches; i++)
        {
            bool hit = isRegex
                ? Regex.IsMatch(lines[i], pattern, RegexOptions.None, TimeSpan.FromSeconds(1))
                : lines[i].Contains(pattern, StringComparison.OrdinalIgnoreCase);
            if (hit)
            {
                matches.Add(new(i, lines[i]));
            }
        }
        return Task.FromResult<IReadOnlyList<TerminalMatch>>(matches);
    }

    /// <inheritdoc />
    public Task WriteAsync(string sessionId, string input, CancellationToken cancellationToken = default)
    {
        if (DenyWrites)
        {
            return Task.FromException(new PluginPermissionDeniedException("User denied terminal write."));
        }
        Writes.Add((sessionId, input));
        return Task.CompletedTask;
    }

    private readonly Dictionary<string, CommandBlockActionDescriptor> _blockActions = [with(StringComparer.Ordinal)];

    /// <summary>为 false 时模拟旧宿主:<see cref="RegisterCommandBlockAction" /> 抛 <see cref="NotSupportedException" />。默认 true。</summary>
    public bool CommandBlockActionsSupported { get; set; } = true;

    /// <inheritdoc />
    public bool SupportsCommandBlockActions => CommandBlockActionsSupported;

    /// <summary>当前登记着的命令块动作(按 id)。</summary>
    public IReadOnlyDictionary<string, CommandBlockActionDescriptor> BlockActions => _blockActions;

    /// <inheritdoc />
    /// <remarks>替身不核对 id 前缀(它不知道插件 id);宿主会核对,见接口说明。</remarks>
    public IDisposable RegisterCommandBlockAction(CommandBlockActionDescriptor action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!CommandBlockActionsSupported)
        {
            throw new NotSupportedException("This host does not support terminal command block actions.");
        }
        _blockActions[action.Id] = action;
        return new BlockActionRegistration(this, action);
    }

    /// <summary>模拟用户在侧栏右键一条命令块、点了 <paramref name="actionId" />。动作没登记时抛 <see cref="KeyNotFoundException" />。</summary>
    public Task ClickCommandBlockActionAsync(string actionId, TerminalCommandBlock block, CancellationToken cancellationToken = default) =>
        _blockActions[actionId].ExecuteAsync(block, cancellationToken);

    private sealed class BlockActionRegistration(FakeTerminal owner, CommandBlockActionDescriptor action) : IDisposable
    {
        public void Dispose()
        {
            // 同 id 已被后来的登记替换时不误删那一份。
            if (owner._blockActions.TryGetValue(action.Id, out CommandBlockActionDescriptor? current) && ReferenceEquals(current, action))
            {
                owner._blockActions.Remove(action.Id);
            }
        }
    }
}
