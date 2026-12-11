using System.Text.Json;

namespace VelaShell.PluginSdk.Hosting;

/// <summary>
/// 后台 worker 能力:进程内插件把无界面的后台逻辑放进独立的 PluginHost 子进程,界面仍留在主进程。
/// 可用版本:3.1.0。
/// </summary>
/// <remarks>
/// worker 类型必须位于插件入口程序集内,公开、非抽象、有无参构造并实现 <see cref="IPluginWorker" />;
/// 不要给它标 <see cref="VelaPluginAttribute" />。worker 内不可用界面、嵌套 worker、协议、工作台、
/// 裸隧道、出站网络流与终端视图。插件停用时宿主回收它名下的全部 worker。
/// </remarks>
public interface IPluginWorkers
{
    /// <summary>启动一个 worker 进程并完成其激活。</summary>
    /// <param name="entryType">worker 类型的完整名(<see cref="Type.FullName" />)。</param>
    /// <param name="cancellationToken">取消启动;启动中途取消时宿主回收子进程。</param>
    /// <returns>已激活 worker 的句柄;释放句柄即停止该 worker。</returns>
    /// <exception cref="NotSupportedException">当前宿主或宿主模式不支持 worker。</exception>
    /// <exception cref="InvalidOperationException">已达每插件运行中 worker 的上限。</exception>
    Task<IPluginWorkerClient> StartAsync(string entryType, CancellationToken cancellationToken = default);
}

/// <summary>主进程一侧持有的 worker 句柄。</summary>
public interface IPluginWorkerClient : IAsyncDisposable
{
    /// <summary>worker 子进程 id(诊断用)。</summary>
    int ProcessId { get; }

    /// <summary>worker 是否仍在运行;子进程退出、被回收或句柄已释放后为 false,不会自动重启。</summary>
    bool IsRunning { get; }

    /// <summary>调用 worker 的 <see cref="IPluginWorker.InvokeAsync" />。</summary>
    /// <param name="method">由插件自行约定的操作名。</param>
    /// <param name="payload">JSON 参数;无参数时为 null。</param>
    /// <param name="cancellationToken">
    /// 取消等待。取消或宿主侧等待超时会终止整个 worker(调用不重放、副作用不回滚);
    /// worker 业务代码自己抛出的超时/取消异常只原样返回,不会终止进程。
    /// </param>
    /// <returns>worker 返回的 JSON 结果。</returns>
    Task<JsonElement> InvokeAsync(string method, JsonElement? payload = null,
        CancellationToken cancellationToken = default);
}

/// <summary>运行在 worker 子进程里的入口。生命周期沿用 <see cref="IVelaPlugin" />。</summary>
public interface IPluginWorker : IVelaPlugin
{
    /// <summary>处理一次来自主进程的调用。</summary>
    /// <param name="method">由插件自行约定的操作名。</param>
    /// <param name="payload">JSON 参数;无参数时为 null。</param>
    /// <param name="cancellationToken">worker 停用时取消。</param>
    /// <returns>返回给主进程的 JSON 结果。</returns>
    Task<JsonElement> InvokeAsync(string method, JsonElement? payload, CancellationToken cancellationToken);
}

/// <summary>不支持 worker 的上下文使用的实现:启动即报 <see cref="NotSupportedException" />。</summary>
public sealed class UnsupportedPluginWorkers : IPluginWorkers
{
    private UnsupportedPluginWorkers()
    {
    }

    /// <summary>共享实例。</summary>
    public static IPluginWorkers Instance { get; } = new UnsupportedPluginWorkers();

    /// <inheritdoc />
    public Task<IPluginWorkerClient> StartAsync(string entryType, CancellationToken cancellationToken = default) =>
        Task.FromException<IPluginWorkerClient>(new NotSupportedException("Plugin workers are unavailable in this context."));
}
