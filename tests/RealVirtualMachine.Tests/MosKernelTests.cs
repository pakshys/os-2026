namespace RealVirtualMachine.Tests;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Mos;
using static RealVirtualMachine.Supervisor.ProgramParser;

public sealed class MosKernelTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
    private readonly Hdd _hdd;
    private readonly RealMachine _machine;
    private readonly MosKernel _kernel;
    private readonly Mmu _mmu;

    public MosKernelTests()
    {
        _hdd = new Hdd(_path);
        _machine = new RealMachine(_hdd, TextReader.Null, TextWriter.Null);
        _kernel = new MosKernel(_machine.Cpu, new Random(1234));
        _mmu = new Mmu(_machine.Cpu, _machine.SupervisorMemory, _machine.UserMemory);
        _kernel.RunVm = new VmRunner(_kernel, _mmu).Run;
    }

    public void Dispose() => File.Delete(_path);

    private void Start(params string[] names) =>
        _kernel.Processes.Add("Start_stop", StartStop.Priority, program: new StartStop(names, _machine));

    [Fact]
    public void LoadedProgramStoresSumBeforeHalting()
    {
        // LW AX,00; LW BX,01; ADD AX,BX; SW AX,02; HALT
        _hdd.WriteProgram("ADD", [AmjTag, 0x41444400, DatTag, 5, 10, CodTag,
            0x2000, 0x2101, 0x4010, 0x3002, 0xF000, EndTag]);
        Start("ADD");

        Assert.False(_kernel.Run(instructionLimit: 4));
        Assert.Equal(0x84, _machine.Cpu.IC);
        Assert.True(_mmu.TryReadWord(2, out uint result));
        Assert.Equal(15u, result);
        Assert.True(_kernel.Run(instructionLimit: 1));
        Assert.Empty(_kernel.Processes.All);
        Assert.Empty(_kernel.Resources.All);
    }

    [Fact]
    public void TimerSwitchesAfterOneQuantumAndExecutionCanResume()
    {
        _hdd.WriteProgram("A", [AmjTag, 0x41000000, DatTag, CodTag,
            .. Enumerable.Repeat(0x1001u, Scheduler.TimeQuantum + 1), 0xF000, EndTag]);
        _hdd.WriteProgram("B", [AmjTag, 0x42000000, DatTag, CodTag, 0xF000, EndTag]);
        Start("A", "B");

        Assert.False(_kernel.Run(Scheduler.TimeQuantum - 1));
        var first = _kernel.Processes.Current!;
        Assert.Equal(1, _machine.Cpu.TI);
        Assert.False(_kernel.Run(1));
        Assert.NotSame(first, _kernel.Processes.Current);
        Assert.Equal(0x80, _machine.Cpu.IC);
        Assert.False(_kernel.Run(1)); // B halts, A resumes
        Assert.Same(first, _kernel.Processes.Current);
        Assert.Equal(0x80 + Scheduler.TimeQuantum, _machine.Cpu.IC);
        Assert.Equal(48, _kernel.Resources.Get(ResourceName.UserMemory).Free.Count);
        Assert.True(_kernel.Run(2));
    }

    [Fact]
    public void FifthJobGetsCleanMemoryWhenTheFirstVmFinishes()
    {
        // Fill all user memory, then dirty each page belonging to the first VM.
        _hdd.WriteProgram("P", [AmjTag, 0x50000000, DatTag, CodTag, 0xF000, EndTag]);
        Start("P", "P", "P", "P", "P");
        Assert.False(_kernel.Run(instructionLimit: 0));
        var firstPages = _machine.SupervisorMemory.ReadBlock((int)_machine.Cpu.PTR);
        foreach (uint page in firstPages)
            _machine.UserMemory.WriteWord((int)page * Memory.WordsPerMemoryBlock + 1, 0xDEADBEEF);

        Assert.False(_kernel.Run(instructionLimit: 1));
        Assert.Empty(_kernel.Resources.Get(ResourceName.UserMemory).Free);
        foreach (uint page in firstPages)
            Assert.Equal(0u, _machine.UserMemory.ReadWord((int)page * Memory.WordsPerMemoryBlock + 1));
        Assert.True(_kernel.Run(instructionLimit: 4));
    }

    [Fact]
    public void FourVmsUseDistinctPageTablesAndDisjointUserMemory()
    {
        _hdd.WriteProgram("P", [AmjTag, 0x50000000, DatTag, 7, CodTag, 0xF000, EndTag]);
        Start("P", "P", "P", "P");

        // Pause after loading, before the first VM instruction.
        Assert.False(_kernel.Run(instructionLimit: 0));
        var vms = _kernel.Processes.All.Where(p => p.Name == "VM").ToList();
        Assert.Equal(4, vms.Count);
        var tables = vms.Select(vm => (int)vm.Cpu.PTR).ToArray();
        Assert.Distinct(tables);
        var free = _kernel.Resources.Get(ResourceName.SupervisorMemory).Free;
        Assert.Equal(12, free.Count);
        Assert.All(free, e => Assert.DoesNotContain(((BlockData)e.Data!).Block, tables));
        var mapped = tables.SelectMany(_machine.SupervisorMemory.ReadBlock).ToArray();
        Assert.Equal(Enumerable.Range(0, 64).Select(i => (uint)i), mapped.Order());

        foreach (var vm in vms)
        {
            var mmu = new Mmu(new Cpu { PTR = vm.Cpu.PTR }, _machine.SupervisorMemory, _machine.UserMemory);
            Assert.True(mmu.TryReadWord(0, out uint data));
            Assert.Equal(7u, data);
            Assert.True(mmu.TryWriteWord(0, 99));
        }
        Assert.True(_kernel.Run(instructionLimit: 4));
    }
}
