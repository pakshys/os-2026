namespace RealVirtualMachine.Tests;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Mos;

public sealed class StartStopTests
{
    [Fact]
    public void MosEnd_ShutsEverythingDown()
    {
        var machine = new RealMachine(
            new Hdd(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt")),
            TextReader.Null, TextWriter.Null);
        var kernel = new MosKernel(machine.Cpu, new Random(1));
        var root = kernel.Processes.Add("Start_stop", StartStop.Priority,
            program: new StartStop(["A"], machine));

        //stubs never finish, so everyone ends up blocked
        Assert.Throws<InvalidOperationException>(() => kernel.Run());
        Assert.Equal(6, kernel.Processes.All.Count);

        kernel.Resources.Release(root, ResourceName.MosEnd, new ResourceElement(root.Id));

        Assert.True(kernel.Run());
        Assert.Empty(kernel.Processes.All);
        Assert.Empty(kernel.Resources.All);
    }
}