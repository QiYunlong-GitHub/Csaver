using System.IO.Pipes;
using Csaver.Windows;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Csaver.Tests;

[TestClass]
public sealed class WorkerPipeTests
{
    // Makes the connection the elevated worker makes, through the same connect code the worker runs.
    [TestMethod]
    public async Task TheWorkerCanConnectToTheAppPipe()
    {
        var name = "Csaver-test-" + Guid.NewGuid().ToString("N");
        using var server = WorkerClient.CreateWorkerPipe(name);
        var accepted = server.WaitForConnectionAsync();

        using var client = await WorkerClient.ConnectWorkerPipeAsync(name, 5000);
        await accepted;

        Assert.IsTrue(client.IsConnected);
    }

    // The worker accepts the pipe only when its owner is the user the worker runs as, so the owner is checked directly.
    [TestMethod]
    public void TheWorkerPipeIsOwnedByTheCurrentUser()
    {
        var name = "Csaver-test-" + Guid.NewGuid().ToString("N");
        using var server = WorkerClient.CreateWorkerPipe(name);

        var owner = server.GetAccessControl().GetOwner(typeof(System.Security.Principal.SecurityIdentifier));

        Assert.AreEqual(System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value, owner!.Value);
    }
}
