namespace RealVirtualMachine.Tests;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Mos;

public sealed class ResourceManagerTests
{
    private readonly ProcessTable _processes = new();
    private readonly ResourceManager _resources;
    private readonly ProcessDescriptor _owner;

    public ResourceManagerTests()
    {
        _resources = new ResourceManager(_processes, new Random(1));
        _owner = _processes.Add("Owner", 100);
        _resources.Create(_owner, ResourceName.JobStatus, reusable: false);
    }

    private void Send(int? receiver = null) =>
        _resources.Release(_owner, ResourceName.JobStatus, new ResourceElement(_owner.Id, receiver));

    [Fact]
    public void Request_WaitsForFullCount()
    {
        var process = _processes.Add("A", 50);
        _resources.Request(process, ResourceName.JobStatus, 2);

        Send();
        Assert.Equal(ProcessState.Block, process.State);

        Send();
        Assert.Equal(ProcessState.Ready, process.State);
        Assert.Equal(2, process.Received.Count);
    }

    [Fact]
    public void Element_GoesOnlyToItsReceiver()
    {
        var first = _processes.Add("A", 50);
        var second = _processes.Add("B", 50);
        _resources.Request(first, ResourceName.JobStatus);
        _resources.Request(second, ResourceName.JobStatus);

        Send(second.Id);

        Assert.Equal(ProcessState.Block, first.State);
        Assert.Equal(ProcessState.Ready, second.State);
    }

    [Fact]
    public void SuspendedWaiter_BecomesReadySuspended()
    {
        var process = _processes.Add("A", 50);
        _resources.Request(process, ResourceName.JobStatus);
        _processes.SetState(process, ProcessState.BlockSuspended);

        Send();

        Assert.Equal(ProcessState.ReadySuspended, process.State);
    }

    [Fact]
    public void SeededUserBlockAllocationIsReproducible()
    {
        static int[] Allocate(int seed)
        {
            var processes = new ProcessTable();
            var resources = new ResourceManager(processes, new Random(seed));
            var owner = processes.Add("Owner", 100);
            resources.Create(owner, ResourceName.UserMemory, true,
                Enumerable.Range(0, 64).Select(i => new BlockData(i)).ToArray());
            resources.Request(owner, ResourceName.UserMemory, 16);
            return owner.Received.Select(e => ((BlockData)e.Data!).Block).ToArray();
        }

        Assert.Equal(Allocate(1234), Allocate(1234));
        Assert.NotEqual(Allocate(1234), Allocate(5678));
    }

    [Fact]
    public void ReusableElement_IsHeldUntilReleased()
    {
        _resources.Create(_owner, ResourceName.ChannelDevice, true, [null]);
        var process = _processes.Add("A", 50);

        _resources.Request(process, ResourceName.ChannelDevice);
        var element = Assert.Single(process.Held).Element;
        _resources.Release(process, ResourceName.ChannelDevice, element);

        Assert.Empty(process.Held);
        Assert.Single(_resources.Get(ResourceName.ChannelDevice).Free);
    }
}
