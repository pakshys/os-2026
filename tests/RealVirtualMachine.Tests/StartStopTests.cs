namespace RealVirtualMachine.Tests;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Mos;

public sealed class StartStopTests
{
    [Fact]
    public void MosEnd_ShutsEverythingDown()
    {
        var kernel = new MosKernel(new Cpu(), new Random(1));
        var root = kernel.Processes.Add("Start_stop", StartStop.Priority, program: new StartStop(["A"]));

        //stubs never finish, so everyone ends up blocked
        Assert.Throws<InvalidOperationException>(() => kernel.Run());
        Assert.Equal(6, kernel.Processes.All.Count);

        kernel.Resources.Release(root, ResourceName.MosEnd, new ResourceElement(root.Id));

        Assert.True(kernel.Run());
        Assert.Empty(kernel.Processes.All);
        Assert.Empty(kernel.Resources.All);
    }
}