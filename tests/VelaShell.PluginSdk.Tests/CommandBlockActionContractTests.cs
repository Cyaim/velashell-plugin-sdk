using System.Text.Json;
using VelaShell.PluginSdk.Rpc;
using VelaShell.PluginSdk.Terminal;
using VelaShell.PluginSdk.Testing;

namespace VelaShell.PluginSdk.Tests;

/// <summary>
/// 终端命令块动作:插件往侧栏命令块右键菜单里登记一项,用户点了之后宿主把那一块的快照交给插件。
/// 旧宿主如实不宣告;线协载荷与快照一一对应;替身能模拟点击。
/// </summary>
[TestClass]
public sealed class CommandBlockActionContractTests
{
    /// <summary>只实现三个必需方法的旧宿主。</summary>
    private sealed class LegacyTerminal : ITerminalApi
    {
        public Task<string> GetOutputAsync(string sessionId, int maxLines = 1000, CancellationToken cancellationToken = default) =>
            Task.FromResult("");

        public Task<IReadOnlyList<TerminalMatch>> SearchOutputAsync(string sessionId, string pattern, bool isRegex = false,
            int maxMatches = 100, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TerminalMatch>>([]);

        public Task WriteAsync(string sessionId, string input, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private static readonly TerminalCommandBlock Block = new("s1", "git push", "rejected", 1)
    {
        OmittedLines = 12,
        HadHiddenText = true,
        WorkingDirectory = "/srv/app",
        Host = "root@web-1"
    };

    [TestMethod]
    public void LegacyHost_DoesNotAnnounce_AndRefusesRegistration()
    {
        ITerminalApi legacy = new LegacyTerminal();
        Assert.IsFalse(legacy.SupportsCommandBlockActions);
        Assert.ThrowsExactly<NotSupportedException>(() =>
            legacy.RegisterCommandBlockAction(new("p.ask", "Ask", (_, _) => Task.CompletedTask)));
    }

    [TestMethod]
    public void Block_UnknownExitCodeIsNotFailure()
    {
        Assert.IsTrue(Block.Failed);
        Assert.IsFalse((Block with { ExitCode = 0 }).Failed);
        Assert.IsFalse((Block with { ExitCode = null }).Failed, "对端没报退出码 = 未知,不能当失败也不能当成功");
    }

    [TestMethod]
    public void Invocation_RoundTripsTheWholeSnapshot()
    {
        TerminalCommandBlockInvocation wire = TerminalCommandBlockInvocation.From("p.ask", Block);
        TerminalCommandBlockInvocation back = JsonSerializer.Deserialize<TerminalCommandBlockInvocation>(JsonSerializer.Serialize(wire))!;

        Assert.AreEqual(wire, back);
        Assert.AreEqual("p.ask", back.ActionId);
        Assert.AreEqual(Block, back.ToBlock(), "线协载荷的字段与快照一一对应,一个都不能丢");
        Assert.HasCount(
            typeof(TerminalCommandBlock).GetProperties().Count(p => p.Name != nameof(TerminalCommandBlock.Failed)) + 1,
            typeof(TerminalCommandBlockInvocation).GetMethod("Deconstruct")!.GetParameters(),
            "快照加了字段,线协载荷要跟着加(多出来的一个是 ActionId)");
    }

    [TestMethod]
    public void Registration_CarriesTheFailedTitle()
    {
        var registration = new CommandBlockActionRegistration("p.ask", "Ask AI", "Ask AI why this failed");
        Assert.AreEqual(registration,
            JsonSerializer.Deserialize<CommandBlockActionRegistration>(JsonSerializer.Serialize(registration)));
    }

    [TestMethod]
    public void WireNames_AreStable()
    {
        Assert.AreEqual("terminal/blockAction/register", PluginRpc.TerminalBlockActionRegister);
        Assert.AreEqual("terminal/blockAction/unregister", PluginRpc.TerminalBlockActionUnregister);
        Assert.AreEqual("terminal/blockAction/invoke", PluginRpc.TerminalBlockActionInvoke);
    }

    [TestMethod]
    public void Handshake_MissingFieldMeansLegacyHost()
    {
        HandshakeResponse legacy = JsonSerializer.Deserialize<HandshakeResponse>(
            """{"ApiLevel":2,"HostVersion":"1","Locale":"en","Theme":"dark","SupportsSecretsLocked":true}""")!;
        Assert.IsFalse(legacy.SupportsCommandBlockActions, "旧宿主不宣告就是不支持");
        HandshakeResponse modern = legacy with { SupportsCommandBlockActions = true };
        Assert.AreEqual(modern, JsonSerializer.Deserialize<HandshakeResponse>(JsonSerializer.Serialize(modern)));
    }

    [TestMethod]
    public async Task Fake_RecordsRegistration_SimulatesClicks_AndUnregisters()
    {
        var terminal = new FakeTerminal();
        Assert.IsTrue(terminal.SupportsCommandBlockActions);
        var received = new List<TerminalCommandBlock>();

        IDisposable first = terminal.RegisterCommandBlockAction(new("p.ask", "Ask", (b, _) =>
        {
            received.Add(b);
            return Task.CompletedTask;
        }));
        await terminal.ClickCommandBlockActionAsync("p.ask", Block);
        Assert.AreSequenceEqual([Block], received);

        // 语言切换:同 id 重新登记替换前一份,释放旧的那份不误删新的。
        IDisposable second = terminal.RegisterCommandBlockAction(new("p.ask", "询问", (_, _) => Task.CompletedTask) { FailedTitle = "为什么失败" });
        first.Dispose();
        Assert.AreEqual("询问", terminal.BlockActions["p.ask"].Title);
        second.Dispose();
        Assert.IsEmpty(terminal.BlockActions);

        terminal.CommandBlockActionsSupported = false;
        Assert.IsFalse(terminal.SupportsCommandBlockActions);
        Assert.ThrowsExactly<NotSupportedException>(() =>
            terminal.RegisterCommandBlockAction(new("p.ask", "Ask", (_, _) => Task.CompletedTask)));
    }
}
