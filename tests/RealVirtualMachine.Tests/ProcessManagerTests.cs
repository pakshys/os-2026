namespace RealVirtualMachine.Tests;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Mos;

public sealed class ProcessManagerTests
{
    private readonly ProcessTable _processes = new();
    private readonly ResourceManager _resources;
    private readonly ProcessManager _manager;
    private readonly ProcessDescriptor _root;

    public ProcessManagerTests()
    {
        _resources = new ResourceManager(_processes, new Random(1));
        _manager = new ProcessManager(_processes, _resources);
        _root = _processes.Add("Root", 100);
    }

    [Theory]
    [InlineData(ProcessState.Ready, ProcessState.ReadySuspended)]
    [InlineData(ProcessState.Run, ProcessState.ReadySuspended)]
    [InlineData(ProcessState.Block, ProcessState.BlockSuspended)]
    [InlineData(ProcessState.BlockSuspended, ProcessState.BlockSuspended)]
    public void Suspend_ChangesState(ProcessState from, ProcessState expected)
    {
        var process = _manager.Create(_root, "A", 50);
        _processes.SetState(process, from);

        _manager.Suspend(process.Id);

        Assert.Equal(expected, process.State);
    }

    [Theory]
    [InlineData(ProcessState.ReadySuspended, ProcessState.Ready)]
    [InlineData(ProcessState.BlockSuspended, ProcessState.Block)]
    public void Activate_ChangesState(ProcessState from, ProcessState expected)
    {
        var process = _manager.Create(_root, "A", 50);
        _processes.SetState(process, from);

        _manager.Activate(process.Id);

        Assert.Equal(expected, process.State);
    }

    [Fact]
    public void Destroy_RemovesChildrenAndReturnsResources()
    {
        _resources.Create(_root, ResourceName.ChannelDevice, true, [null]);
        var parent = _manager.Create(_root, "Parent", 60);
        var child = _manager.Create(parent, "Child", 50);
        _resources.Create(child, ResourceName.JobStatus, false);
        _resources.Request(child, ResourceName.ChannelDevice);
        var other = _manager.Create(_root, "Other", 50);
        _resources.Request(other, ResourceName.ChannelDevice);

        _manager.Destroy(parent.Id);

        Assert.DoesNotContain(child, _processes.All);
        Assert.Single(_resources.All);
        Assert.Equal(ProcessState.Ready, other.State);
    }
}