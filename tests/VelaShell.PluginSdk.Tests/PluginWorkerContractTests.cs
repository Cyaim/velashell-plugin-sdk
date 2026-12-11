using System.Text.Json;
using VelaShell.PluginSdk.Hosting;
using VelaShell.PluginSdk.Rpc;
using VelaShell.PluginSdk.Testing;

namespace VelaShell.PluginSdk.Tests;

[TestClass]
public sealed class PluginWorkerContractTests
{
    [TestMethod]
    public async Task PluginWorkers_DefaultContextFailsExplicitly()
    {
        using var context = new TestPluginContext();
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => context.Workers.StartAsync("test.Worker"));
    }

    [TestMethod]
    public void PluginWorkerInvocation_RoundTripsJsonPayload()
    {
        var request = new PluginWorkerInvocation("reload", JsonSerializer.SerializeToElement(new { Enabled = true }));
        string json = JsonSerializer.Serialize(request);
        PluginWorkerInvocation? restored = JsonSerializer.Deserialize<PluginWorkerInvocation>(json);
        Assert.IsNotNull(restored);
        Assert.AreEqual("reload", restored.Method);
        Assert.IsTrue(restored.Payload!.Value.GetProperty("Enabled").GetBoolean());
    }
}
