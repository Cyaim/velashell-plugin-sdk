using System.Text.Json;
using VelaShell.PluginSdk.Rpc;
using VelaShell.PluginSdk.Testing;
using VelaShell.PluginSdk.Ui;

namespace VelaShell.PluginSdk.Tests;

/// <summary>
/// 插件管理里的状态行:旧宿主如实不支持、文字整理成一行并截断、按钮回调留在插件这一侧、
/// 隔离进程里点到的必须是用户看见的那一份按钮。
/// </summary>
[TestClass]
public sealed class PluginStatusContractTests
{
    private static PluginStatus Status(string text = "未登录", Func<CancellationToken, Task>? click = null) => new()
    {
        Text = text,
        Level = PluginStatusLevel.Warning,
        Action = new("登录", click ?? (_ => Task.CompletedTask))
    };

    private sealed class LegacyUi : IUiApi
    {
        public Task<IPluginPanel> ShowPanelAsync(PanelOptions options, Func<object> contentFactory,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    [TestMethod]
    public void LegacyHost_ReportsNoSupport_AndThrowsInsteadOfPretending()
    {
        IUiApi legacy = new LegacyUi();
        Assert.IsFalse(legacy.SupportsPluginStatus);
        Assert.ThrowsExactly<NotSupportedException>(() => legacy.SetPluginStatusAsync(Status()));
        Assert.ThrowsExactly<NotSupportedException>(() => legacy.SetPluginStatusAsync(null));
    }

    [TestMethod]
    public void Normalize_ReturnsAWellFormedStatusUnchanged()
    {
        PluginStatus status = Status();
        Assert.AreSame(status, status.Normalize());
        var bare = new PluginStatus { Text = "索引 80%" };
        Assert.AreSame(bare, bare.Normalize());
        Assert.AreEqual(PluginStatusLevel.Normal, bare.Level);
        Assert.IsNull(bare.Action);
    }

    [TestMethod]
    public void Normalize_TruncatesTextAndLabel_KeepingTheCallback()
    {
        Func<CancellationToken, Task> click = _ => Task.CompletedTask;
        PluginStatus status = new PluginStatus { Text = new('t', 5000), Action = new(new('b', 5000), click) }.Normalize();
        Assert.AreEqual(new string('t', PluginStatus.MaxTextLength), status.Text);
        Assert.AreEqual(new string('b', PluginStatus.MaxActionLabelLength), status.Action!.Label);
        Assert.AreSame(click, status.Action.ExecuteAsync);

        string exact = new('t', PluginStatus.MaxTextLength);
        Assert.AreEqual(exact, new PluginStatus { Text = exact }.Normalize().Text, "刚好到上限不该动");
    }

    [TestMethod]
    public void Normalize_DoesNotSplitSurrogatePairs()
    {
        string emoji = char.ConvertFromUtf32(0x1F600);
        PluginStatus status = new PluginStatus { Text = new string('t', PluginStatus.MaxTextLength - 1) + emoji + "x" }.Normalize();
        Assert.AreEqual(new string('t', PluginStatus.MaxTextLength - 1), status.Text);
        string fits = new string('t', PluginStatus.MaxTextLength - 2) + emoji;
        Assert.AreEqual(fits, new PluginStatus { Text = fits + "x" }.Normalize().Text);
    }

    [TestMethod]
    [DataRow(0x0A)]
    [DataRow(0x09)]
    [DataRow(0x1B)]
    [DataRow(0x2028)]
    [DataRow(0x2029)]
    public void Normalize_FlattensControlAndLineSeparators(int code)
    {
        char c = (char)code;
        PluginStatus status = (Status($"{c}已登录{c}alice{c}") with { Action = new($"退{c}出", _ => Task.CompletedTask) }).Normalize();
        Assert.AreEqual("已登录 alice", status.Text);
        Assert.AreEqual("退 出", status.Action!.Label);
    }

    [TestMethod]
    [DataRow(0x061C)]
    [DataRow(0x200E)]
    [DataRow(0x200F)]
    [DataRow(0x202A)]
    [DataRow(0x202E)]
    [DataRow(0x2066)]
    [DataRow(0x2069)]
    public void Normalize_RemovesBidiControls(int code)
    {
        char c = (char)code;
        PluginStatus status = (Status($"{c}已{c}登录{c}") with { Action = new($"退{c}出", _ => Task.CompletedTask) }).Normalize();
        Assert.AreEqual("已登录", status.Text);
        Assert.AreEqual("退出", status.Action!.Label);
        Assert.ThrowsExactly<ArgumentException>(() => Status($"{c} {c}").Normalize(), "去掉之后就空了");
    }

    [TestMethod]
    [DataRow(0x200C)]
    [DataRow(0x200D)]
    public void Normalize_KeepsJoiners(int code)
    {
        // 波斯文 / 印地文的字形与合成 emoji 靠它们,不是方向控制符。
        string text = $"a{(char)code}b";
        Assert.AreEqual(text, Status(text).Normalize().Text);
    }

    [TestMethod]
    public void Normalize_RejectsEmptyText_UnknownLevel_AndUnusableActions()
    {
        Assert.ThrowsExactly<ArgumentException>(() => Status("").Normalize());
        Assert.ThrowsExactly<ArgumentException>(() => Status(" \r\n ").Normalize());
        Assert.ThrowsExactly<ArgumentException>(() => Status(null!).Normalize());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => (Status() with { Level = (PluginStatusLevel)42 }).Normalize());
        Assert.ThrowsExactly<ArgumentException>(() => (Status() with { Action = new(" ", _ => Task.CompletedTask) }).Normalize());
        Assert.ThrowsExactly<ArgumentException>(() => (Status() with { Action = new("登录", null!) }).Normalize());
    }

    [TestMethod]
    public void EnumValuesArePinned()
    {
        Assert.AreEqual(0, (int)PluginStatusLevel.Normal);
        Assert.AreEqual(1, (int)PluginStatusLevel.Warning);
        Assert.AreEqual(2, (int)PluginStatusLevel.Error);
        Assert.HasCount(3, Enum.GetValues<PluginStatusLevel>());
    }

    [TestMethod]
    public void RpcDtos_RoundTrip_AndOldHandshakesMeanNoSupport()
    {
        UiStatusRequest request = UiStatusRequest.From(Status(), 7);
        Assert.AreEqual(new UiStatusRequest(7, "未登录", PluginStatusLevel.Warning, "登录"), request);
        Assert.AreEqual(request, JsonSerializer.Deserialize<UiStatusRequest>(JsonSerializer.Serialize(request)));

        UiStatusRequest clear = JsonSerializer.Deserialize<UiStatusRequest>(JsonSerializer.Serialize(UiStatusRequest.From(null, 8)))!;
        Assert.AreEqual(8, clear.Revision);
        Assert.IsNull(clear.ToStatus(_ => Task.CompletedTask), "没有文字就是清除");
        Assert.IsNull((request with { ActionLabel = null }).ToStatus(_ => Task.CompletedTask)!.Action, "没有按钮文字就没有按钮");

        HandshakeResponse legacy = JsonSerializer.Deserialize<HandshakeResponse>(
            """{"ApiLevel":3,"HostVersion":"1","Locale":"en","Theme":"dark"}""")!;
        Assert.IsFalse(legacy.SupportsPluginStatus, "旧宿主不宣告就是不支持");
        HandshakeResponse modern = legacy with { SupportsPluginStatus = true };
        Assert.AreEqual(modern, JsonSerializer.Deserialize<HandshakeResponse>(JsonSerializer.Serialize(modern)));
        Assert.HasCount(6, typeof(HandshakeResponse).GetMethod("Deconstruct")!.GetParameters());
        string[] methods = [.. typeof(PluginRpc).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!)];
        Assert.HasCount(methods.Length, methods.Distinct(StringComparer.Ordinal), "方法名撞了,隔离进程会把请求派错");
    }

    [TestMethod]
    public async Task IsolatedStatus_ReachesTheHost_AndTheClickComesBackWithItsRevision()
    {
        await using RpcTestPipes pipes = await RpcTestPipes.ConnectAsync();
        await using var host = new RpcConnection(pipes.Server);
        await using var plugin = new RpcConnection(pipes.Client);
        PluginStatus? shown = null;
        var clicked = new TaskCompletionSource<UiStatusActionInvocation>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.SetRequestHandler((method, payload, _) =>
        {
            Assert.AreEqual(PluginRpc.UiStatus, method);
            UiStatusRequest request = payload!.Value.Deserialize<UiStatusRequest>()!;
            shown = request.ToStatus(_ => host.NotifyAsync(PluginRpc.UiStatusAction,
                new UiStatusActionInvocation(request.Revision)))?.Normalize();
            return Task.FromResult<object?>(null);
        });
        plugin.SetNotificationHandler((method, payload) =>
        {
            if (method == PluginRpc.UiStatusAction)
            {
                clicked.TrySetResult(payload!.Value.Deserialize<UiStatusActionInvocation>()!);
            }
        });
        host.Start();
        plugin.Start();

        await plugin.RequestAsync<object>(PluginRpc.UiStatus, UiStatusRequest.From(Status(), 5), TimeSpan.FromSeconds(5));
        Assert.AreEqual("未登录", shown!.Text);
        Assert.AreEqual(PluginStatusLevel.Warning, shown.Level);
        Assert.AreEqual("登录", shown.Action!.Label);

        await shown.Action.ExecuteAsync(CancellationToken.None);
        Assert.AreEqual(5, (await clicked.Task.WaitAsync(TimeSpan.FromSeconds(5))).Revision);

        await plugin.RequestAsync<object>(PluginRpc.UiStatus, UiStatusRequest.From(null, 6), TimeSpan.FromSeconds(5));
        Assert.IsNull(shown);
    }

    [TestMethod]
    public async Task Fake_KeepsTheLatestStatus_AndClicksItsAction()
    {
        using var context = new TestPluginContext();
        FakeUi ui = context.FakeUi;
        int clicks = 0;
        Assert.IsTrue(context.Ui.SupportsPluginStatus);

        await context.Ui.SetPluginStatusAsync(Status(new string('t', 500), _ =>
        {
            clicks++;
            return Task.CompletedTask;
        }));
        Assert.AreEqual(PluginStatus.MaxTextLength, ui.Status!.Text.Length, "替身与宿主同样截断");
        await ui.ClickStatusActionAsync();
        Assert.AreEqual(1, clicks);

        await context.Ui.SetPluginStatusAsync(new() { Text = "已登录" });
        Assert.AreEqual("已登录", ui.Status!.Text);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => ui.ClickStatusActionAsync());

        await context.Ui.SetPluginStatusAsync(null);
        Assert.IsNull(ui.Status);
        Assert.HasCount(3, ui.StatusChanges);
        Assert.IsNull(ui.StatusChanges[^1]);
    }

    [TestMethod]
    public void Fake_RecordsNothingWhenRejected()
    {
        var ui = new FakeUi();
        Assert.ThrowsExactly<ArgumentException>(() => ui.SetPluginStatusAsync(Status(" ")));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.ThrowsExactly<OperationCanceledException>(() => ui.SetPluginStatusAsync(Status(), cancelled.Token));
        ui.SupportsPluginStatus = false;
        Assert.ThrowsExactly<NotSupportedException>(() => ui.SetPluginStatusAsync(Status()));
        Assert.IsNull(ui.Status);
        Assert.IsEmpty(ui.StatusChanges);
    }
}
