namespace RealVirtualMachine.Tests;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Mos;

public sealed class ProcessTableTests
{
    [Fact]
    public void Ready_IsOrderedByPriorityThenArrival()
    {
        var table = new ProcessTable();
        var first = table.Add("VM1", 50);
        var high = table.Add("Interrupt", 90);
        var second = table.Add("VM2", 50);

        Assert.Equal(new[] { high, first, second }, table.Ready);
    }

    [Fact]
    public void SetState_MovesProcessBetweenLists()
    {
        var table = new ProcessTable();
        var process = table.Add("VM", 50);

        table.SetState(process, ProcessState.Run);
        Assert.Same(process, table.Current);
        Assert.Empty(table.Ready);

        table.SetState(process, ProcessState.Block);
        Assert.Null(table.Current);
        Assert.Contains(process, table.Blocked);

        table.SetState(process, ProcessState.ReadySuspended);
        Assert.Empty(table.Blocked);
        Assert.Empty(table.Ready);
    }
}