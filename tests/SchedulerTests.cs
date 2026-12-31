namespace RealVirtualMachine.Tests;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Mos;

public sealed class SchedulerTests
{
    private sealed record Do(Action<MosKernel, ProcessDescriptor> Action) : Syscall
    {
        public override void Execute(MosKernel kernel, ProcessDescriptor caller) => Action(kernel, caller);
    }

    private sealed class Script(Func<IEnumerable<Syscall>> body) : SystemProcess
    {
        public override IEnumerable<Syscall> Body() => body();
    }

    private readonly MosKernel _kernel = new(new Cpu());
    private readonly List<string> _log = new();

    [Theory]
    [InlineData(90, "a1,b,a2")] // higher priority preempts
    [InlineData(50, "a1,a2,b")] // equal priority waits
    public void NewProcess_PreemptsOnlyIfMoreImportant(int priority, string expected)
    {
        IEnumerable<Syscall> B()
        {
            _log.Add("b");
            yield break;
        }

        IEnumerable<Syscall> A()
        {
            _log.Add("a1");
            yield return new Do((k, _) => k.Processes.Add("B", priority, program: new Script(B)));
            _log.Add("a2");
        }

        _kernel.Processes.Add("A", 50, program: new Script(A));

        Assert.True(_kernel.Run());
        Assert.Equal(expected, string.Join(",", _log));
    }

    [Fact]
    public void Vm_GetsItsRegistersAndTimer()
    {
        var vm = _kernel.Processes.Add("VM", 50);
        vm.Cpu = new CpuState { AX = 7 };
        _kernel.RunVm = _ =>
        {
            Assert.Equal(7, _kernel.Cpu.AX);
            Assert.Equal(Scheduler.TimeQuantum, _kernel.Cpu.TI);
        };

        Assert.False(_kernel.Run(instructionLimit: 1));
    }

    [Fact]
    public void Run_NothingReady_ReportsDeadlock()
    {
        IEnumerable<Syscall> Stuck()
        {
            yield return new Do((k, p) => k.Processes.SetState(p, ProcessState.Block));
        }

        _kernel.Processes.Add("A", 50, program: new Script(Stuck));

        Assert.Throws<InvalidOperationException>(() => _kernel.Run());
    }
}