namespace RealVirtualMachine.Tests;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Mos;

public sealed class InterruptProcessTests
{
    [Theory]
    [InlineData(3, 0, 5, 0, 1, ProcessState.ReadySuspended)] // PI
    [InlineData(0, 1, 5, 1, 0, ProcessState.ReadySuspended)] // GD
    [InlineData(0, 3, 5, 0, 1, ProcessState.ReadySuspended)] // HALT
    [InlineData(0, 0, 0, 0, 0, ProcessState.Ready)]          // timer
    public void HandlesInterrupt(int pi, int si, int ti, int ioCount, int fromCount, ProcessState expected)
    {
        var kernel = new MosKernel(new Cpu());
        var owner = kernel.Processes.Add("Owner", 100);
        kernel.Resources.Create(owner, ResourceName.Interrupt, false);
        kernel.Resources.Create(owner, ResourceName.FromInterrupt, false);
        kernel.Resources.Create(owner, ResourceName.IoRequest, false);

        var parent = kernel.ProcessManager.Create(owner, "Job_Governor", 60);
        var vm = kernel.ProcessManager.Create(parent, "VM", 50,
            state: new CpuState { PI = (byte)pi, SI = (byte)si, TI = (byte)ti });
        var interrupt = kernel.Processes.Add("Interrupt", 90, program: new InterruptProcess());

        //drive the process by hand, one syscall at a time
        Syscall Step()
        {
            Assert.True(interrupt.Steps!.MoveNext());
            interrupt.Steps.Current.Execute(kernel, interrupt);
            return interrupt.Steps.Current;
        }

        Step(); //first request, blocks
        var info = new InterruptInfo(vm, (byte)pi, (byte)si, (byte)ti);
        kernel.Resources.Release(owner, ResourceName.Interrupt, new ResourceElement(vm.Id, data: info));
        while (Step() is not RequestResource) { }

        var from = kernel.Resources.Get(ResourceName.FromInterrupt).Free;
        Assert.Equal(ioCount, kernel.Resources.Get(ResourceName.IoRequest).Free.Count);
        Assert.Equal(fromCount, from.Count);
        Assert.All(from, e => Assert.Equal(parent.Id, e.ReceiverId));
        Assert.Equal(expected, vm.State);
        Assert.Equal(0, vm.Cpu.PI);
        Assert.Equal(0, vm.Cpu.SI);
    }
}