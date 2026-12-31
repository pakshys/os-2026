namespace RealVirtualMachine.Tests;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Mos;

public sealed class TraceOutputTests
{
    private readonly StringWriter _trace = new();
    private readonly MosKernel _kernel;

    public TraceOutputTests() => _kernel = new MosKernel(new Cpu(), trace: _trace);

    private void AssertTrace(params string[] lines) =>
        Assert.Equal(string.Join(Environment.NewLine, lines) + Environment.NewLine, _trace.ToString());

    [Fact]
    public void CreationAndRecursiveDestructionAreLoggedOncePerProcess()
    {
        var parent = _kernel.Processes.Add("Job_Governor", 60);
        var vm = _kernel.ProcessManager.Create(parent, "VM", 50);
        _kernel.ProcessManager.ChangePriority(vm.Id, 55);
        _kernel.ProcessManager.Destroy(parent.Id);

        AssertTrace(
            "[CREATE]  Job_Governor#1 priority=60 state=READY",
            "[CREATE]  VM#2 priority=50 parent=1 state=READY",
            "[DESTROY] VM#2",
            "[DESTROY] Job_Governor#1");
    }

    [Fact]
    public void SchedulingSuspensionAndActivationShowActualTransitions()
    {
        var vm = _kernel.Processes.Add("VM", 50);
        Assert.False(_kernel.Run(instructionLimit: 0));
        _kernel.ProcessManager.Suspend(vm.Id);
        _kernel.ProcessManager.Activate(vm.Id);

        AssertTrace(
            "[CREATE]  VM#1 priority=50 state=READY",
            "[STATE]   VM#1 READY -> RUN",
            "[STATE]   VM#1 RUN -> READYS",
            "[STATE]   VM#1 READYS -> READY");
    }

    [Fact]
    public void DelayedGrantFollowsReleaseAndPrecedesWakeup()
    {
        var owner = _kernel.Processes.Add("Owner", 100);
        var waiter = _kernel.Processes.Add("Job_Governor", 60);
        _kernel.Resources.Create(owner, ResourceName.UserMemory, true, new BlockData(1), new BlockData(2));
        _kernel.Resources.Request(owner, ResourceName.UserMemory, 2);
        _kernel.Resources.Request(waiter, ResourceName.UserMemory, 2);
        _kernel.ProcessManager.Suspend(waiter.Id);
        _kernel.Resources.Release(owner, ResourceName.UserMemory, owner.Received.ToArray());
        _kernel.ProcessManager.Activate(waiter.Id);

        AssertTrace(
            "[CREATE]  Owner#1 priority=100 state=READY",
            "[CREATE]  Job_Governor#2 priority=60 state=READY",
            "[REQUEST] Owner#1 UserMemory x2",
            "[STATE]   Owner#1 READY -> BLOCK",
            "[GRANT]   Owner#1 UserMemory x2",
            "[STATE]   Owner#1 BLOCK -> READY",
            "[REQUEST] Job_Governor#2 UserMemory x2",
            "[STATE]   Job_Governor#2 READY -> BLOCK",
            "[STATE]   Job_Governor#2 BLOCK -> BLOCKS",
            "[RELEASE] Owner#1 UserMemory x2",
            "[GRANT]   Job_Governor#2 UserMemory x2",
            "[STATE]   Job_Governor#2 BLOCKS -> READYS",
            "[STATE]   Job_Governor#2 READYS -> READY");
    }

    [Fact]
    public void AddressedGrantIdentifiesTheCorrectGovernor()
    {
        var sender = _kernel.Processes.Add("Interrupt", 90);
        var first = _kernel.Processes.Add("Job_Governor", 60);
        var second = _kernel.Processes.Add("Job_Governor", 60);
        _kernel.Resources.Create(sender, ResourceName.FromInterrupt, false);
        _kernel.Resources.Request(first, ResourceName.FromInterrupt);
        _kernel.Resources.Request(second, ResourceName.FromInterrupt);
        _kernel.Resources.Release(sender, ResourceName.FromInterrupt,
            new ResourceElement(sender.Id, second.Id, new FromInterrupt(ProgramInterrupt.None)));

        Assert.DoesNotContain("[GRANT]   Job_Governor#2", _trace.ToString());
        Assert.Contains("[GRANT]   Job_Governor#3 FromInterrupt x1", _trace.ToString());
    }

    [Fact]
    public void TracingIsLocalToEachKernelAndDisabledByDefault()
    {
        _kernel.Processes.Add("Traced", 60);
        var other = new MosKernel(new Cpu());
        var vm = other.Processes.Add("VM", 50);
        other.Resources.Create(vm, ResourceName.Never, false);
        other.Resources.Request(vm, ResourceName.Never);
        other.ProcessManager.Destroy(vm.Id);

        AssertTrace("[CREATE]  Traced#1 priority=60 state=READY");
    }
}
