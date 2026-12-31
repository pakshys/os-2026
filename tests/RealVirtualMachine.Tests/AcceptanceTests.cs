namespace RealVirtualMachine.Tests;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Mos;

// Table 19. Each case starts the full MOS process tree with a fresh disk.
public sealed class AcceptanceTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
    private readonly StringWriter _screen = new();
    private readonly StringWriter _trace = new();
    private readonly List<(ProcessDescriptor Vm, CpuState Cpu)> _steps = new();
    private readonly RealMachine _machine;
    private readonly MosKernel _kernel;
    private readonly Mmu _mmu;
    private readonly Hdd _hdd;

    public AcceptanceTests()
    {
        _hdd = new Hdd(_path);
        _machine = new RealMachine(_hdd, new StringReader("ONE\nTWO\nTHREE\n"), _screen);
        _kernel = new MosKernel(_machine.Cpu, new Random(42), _trace);
        _mmu = new Mmu(_machine.Cpu, _machine.SupervisorMemory, _machine.UserMemory);
        var runner = new VmRunner(_kernel, _mmu);
        _kernel.RunVm = vm =>
        {
            runner.Run(vm);
            // InterruptProcess clears PI/SI when it handles the interrupt.
            _steps.Add((vm, _machine.Cpu.Save()));
        };
    }

    public void Dispose() => File.Delete(_path);

    private void Start(params string[] jobs)
    {
        foreach (string name in jobs.Distinct())
        {
            string file = name switch
            {
                "HELO" => "hello",
                "ADDR" => "invalid",
                _ => name.ToLowerInvariant()
            };
            string path = Path.Combine(AppContext.BaseDirectory, "programs", file + ".txt");
            _hdd.WriteProgram(name, Cli.ReadProgramFile(path));
        }
        _kernel.Processes.Add("Start_stop", StartStop.Priority, program: new StartStop(jobs, _machine));
    }

    private void Finish()
    {
        Assert.True(_kernel.Run(instructionLimit: 100));
        Assert.Empty(_kernel.Processes.All);
        Assert.Empty(_kernel.Resources.All);
    }

    [Fact]
    public void SingleVm_ComputesSumHaltsAndReturnsMemory()
    {
        Start("ADD");
        Finish();

        Assert.Equal($"OK{Environment.NewLine}", _screen.ToString());
        var (vm, cpu) = _steps.Last();
        Assert.Equal((byte)SupervisorInterrupt.Stop, cpu.SI);
        string trace = _trace.ToString();
        Assert.Contains($"[DESTROY] VM#{vm.Id}", trace);
        Assert.Contains($"[RELEASE] Job_Governor#{vm.Parent!.Id} UserMemory x16", trace);
        Assert.Contains($"[RELEASE] Job_Governor#{vm.Parent.Id} SupervisorMemory x1", trace);
    }

    [Fact]
    public void MultipleVms_TakeTurnsAndKeepTheirDataSeparate()
    {
        Start("ADD", "HELO");
        Finish();

        var first = _steps.First().Vm;
        var second = _steps.First(s => s.Vm != first).Vm;
        Assert.Equal(first.Priority, second.Priority);
        Assert.NotEqual(first.Cpu.PTR, second.Cpu.PTR);
        Assert.Equal(new[] { first, second, first, second },
            _steps.Where(s => s.Cpu.SI != 0).Select(s => s.Vm));
        Assert.Equal($"OK{Environment.NewLine}HELLO, WORLD!{Environment.NewLine}", _screen.ToString());
    }

    [Fact]
    public void Timer_LoopYieldsToAnotherVmAfterTenInstructions()
    {
        Start("LOOP", "HELO");
        Assert.False(_kernel.Run(instructionLimit: 11));

        var loop = _steps[0].Vm;
        Assert.All(_steps.Take(10), step => Assert.Same(loop, step.Vm));
        Assert.Equal(1, _steps[8].Cpu.TI);
        Assert.Equal(0, _steps[9].Cpu.TI);
        Assert.NotSame(loop, _steps[10].Vm);
        Assert.Equal($"HELLO, WORLD!{Environment.NewLine}", _screen.ToString());
    }

    [Fact]
    public void Input_GdStoresKeyboardLineAndResumesAtNextInstruction()
    {
        Start("ECHO");
        Assert.False(_kernel.Run(instructionLimit: 1));

        Assert.Equal((byte)SupervisorInterrupt.Input, Assert.Single(_steps).Cpu.SI);
        Assert.True(_mmu.TryReadWord(0x10, out uint word));
        Assert.Equal(0x4F4E4520u, word); // "ONE "
        Assert.Equal(0x81, _machine.Cpu.IC);
        Assert.Empty(_screen.ToString());
        Finish();
        Assert.Equal("ONE".PadRight(64) + Environment.NewLine, _screen.ToString());
    }

    [Fact]
    public void Output_PdPrintsOneBlockAndResumesAtNextInstruction()
    {
        Start("HELO");
        Assert.False(_kernel.Run(instructionLimit: 1));

        Assert.Equal((byte)SupervisorInterrupt.Output, Assert.Single(_steps).Cpu.SI);
        Assert.Equal(0x81, _machine.Cpu.IC);
        Assert.Equal($"HELLO, WORLD!{Environment.NewLine}", _screen.ToString());
        Finish();
        Assert.Equal((byte)SupervisorInterrupt.Stop, _steps.Last().Cpu.SI);
    }

    [Fact]
    public void MemoryShortage_FifthJobWaitsUntilOneOfFourVmsFinishes()
    {
        Start("HELO", "HELO", "HELO", "HELO", "HELO");
        Assert.False(_kernel.Run(instructionLimit: 0)); // all governors have requested memory
        var main = _kernel.Processes.All.Single(p => p.Name == "Main_proc");
        Assert.Equal(5, main.Children.Count);
        var fifth = main.Children[4];
        var memory = _kernel.Resources.Get(ResourceName.UserMemory);
        Assert.Empty(memory.Free);
        Assert.Equal((fifth, 16), Assert.Single(memory.Waiting));
        Assert.Equal(ProcessState.Block, fifth.State);
        Assert.Empty(fifth.Children);
        Assert.All(main.Children.Take(4), governor => Assert.Single(governor.Children));

        Assert.False(_kernel.Run(instructionLimit: 4)); // four PDs, no HALT yet
        Assert.Equal(ProcessState.Block, fifth.State);
        Assert.False(_kernel.Run(instructionLimit: 1)); // first HALT returns 16 blocks
        Assert.Equal((byte)SupervisorInterrupt.Stop, _steps.Last().Cpu.SI);
        Assert.Empty(memory.Waiting);
        Assert.Single(fifth.Children);
        Finish();
        Assert.Equal(string.Concat(Enumerable.Repeat($"HELLO, WORLD!{Environment.NewLine}", 5)), _screen.ToString());
    }

    [Fact]
    public void ProgramError_DivisionByZeroRaisesPi3AndOtherVmContinues()
    {
        Start("DIV0", "HELO");
        Finish();

        var fault = Assert.Single(_steps, s => s.Cpu.PI != 0);
        Assert.Equal(3, fault.Cpu.PI);
        Assert.NotSame(fault.Vm, _steps.Last().Vm);
        Assert.Equal($"DIV0: division by zero{Environment.NewLine}HELLO, WORLD!{Environment.NewLine}", _screen.ToString());
    }

    [Fact]
    public void InvalidAddress_FetchPastFfRaisesPi1AndOtherVmContinues()
    {
        Start("ADDR", "HELO");
        Finish();

        var fault = Assert.Single(_steps, s => s.Cpu.PI != 0);
        Assert.Equal(1, fault.Cpu.PI);
        Assert.Equal(0x100, fault.Cpu.IC);
        Assert.NotSame(fault.Vm, _steps.Last().Vm);
        Assert.Equal($"ADDR: invalid address{Environment.NewLine}HELLO, WORLD!{Environment.NewLine}", _screen.ToString());
    }

    [Fact]
    public void ChannelContention_ConcurrentEchoJobsWaitAndTransferOneAtATime()
    {
        Start("ECHO", "ECHO", "ECHO");
        Assert.False(_kernel.Run(instructionLimit: 0));

        // Keep the channel busy across two GD instructions so requests really queue.
        var holder = _kernel.Processes.Add("ChannelHolder", 1);
        _kernel.Resources.Request(holder, ResourceName.ChannelDevice);
        Assert.False(_kernel.Run(instructionLimit: 2));
        var channel = _kernel.Resources.Get(ResourceName.ChannelDevice);
        var io = Assert.Single(channel.Waiting).Process;
        Assert.Equal("Get_Put_Data", io.Name);
        Assert.Equal(ProcessState.Block, io.State);
        var queued = Assert.Single(_kernel.Resources.Get(ResourceName.IoRequest).Free);
        Assert.Same(_steps[1].Vm, Assert.IsType<VmIoRequest>(queued.Data).Vm);
        Assert.All(_steps, step =>
        {
            Assert.Equal((byte)SupervisorInterrupt.Input, step.Cpu.SI);
            Assert.Equal(ProcessState.ReadySuspended, step.Vm.State);
        });
        Assert.Empty(_screen.ToString());

        _kernel.ProcessManager.Destroy(holder.Id); // returns the held channel
        Assert.Same(io, Assert.Single(_kernel.Processes.All, p => p.Held.Any(h => h.Resource == channel)));
        Finish();

        string transfer = $"Get_Put_Data#{io.Id} ChannelDevice x1";
        var transfers = _trace.ToString().Split(Environment.NewLine).Where(line => line.EndsWith(transfer));
        string[] cycle = [$"[REQUEST] {transfer}", $"[GRANT]   {transfer}", $"[RELEASE] {transfer}"];
        Assert.Equal(Enumerable.Repeat(cycle, 6).SelectMany(c => c), transfers);
        string[] input = ["ONE", "TWO", "THREE"];
        Assert.Equal(string.Concat(input.Select(s => s.PadRight(64) + Environment.NewLine)), _screen.ToString());
    }
}
