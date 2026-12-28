namespace RealVirtualMachine.Supervisor;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Instructions;

//how VM ended: halted normally or stopped with error message
public sealed record ProcessResult(string Name, bool Halted, string? Error);

//supervisor: runs loaded VMs round robin and handles their interrupts
public sealed class Kernel
{
    public const byte TimeQuantum = 10;

    private sealed record Process(string Name, VirtualMachine Vm);

    private readonly Cpu _realCpu;
    private readonly ChannelDevice _channel;
    private readonly VirtualMachineManager _manager;
    private readonly ProgramLoader _loader;
    private readonly TextWriter _console;
    private readonly Queue<Process> _ready = new();
    private readonly List<ProcessResult> _finished = new();
    private readonly Mmu _mmu;
    private readonly CpuCycler _cycler;

    //console = same writer as channel device screen, used for error messages and newline after PD
    public Kernel(Cpu realCpu, ChannelDevice channel, VirtualMachineManager manager, ProgramLoader loader, TextWriter? console = null)
    {
        ArgumentNullException.ThrowIfNull(realCpu);
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(loader);

        _realCpu = realCpu;
        _channel = channel;
        _manager = manager;
        _loader = loader;
        _console = console ?? Console.Out;
        _mmu = manager.CreateMmu(realCpu);
        _cycler = new CpuCycler(realCpu, _mmu, new Executor(realCpu, _mmu));
    }

    public int ReadyCount => _ready.Count;
    public IReadOnlyList<ProcessResult> Finished => _finished;

    //loads program from HDD and adds its VM to ready queue
    public void Load(string name)
    {
        var vm = _loader.Load(name);
        _ready.Enqueue(new Process(name, vm));
    }

    //runs until all VMs stop -> true, or until instruction limit is reached -> false
    public bool Run(int instructionLimit = int.MaxValue)
    {
        int executed = 0;
        while (_ready.Count > 0)
        {
            if (executed >= instructionLimit)
                return false;

            var process = _ready.Peek();
            _realCpu.Restore(process.Vm.State);

            //new time slice
            if (_realCpu.TI == 0)
                _realCpu.TI = TimeQuantum;

            _realCpu.Mode = (byte)CpuMode.User;
            var result = _cycler.Step();
            process.Vm.State = _realCpu.Save();
            executed++;

            if (result == CpuStepResult.Continue)
                continue;

            if (!HandleInterrupt(process))
            {
                _ready.Dequeue();
                continue;
            }

            //timer ran out -> next VM (with one VM it just gets a new slice)
            if (_realCpu.TI == 0)
                _ready.Enqueue(_ready.Dequeue());
        }
        return true;
    }

    //returns false if VM was stopped. PI is checked before SI
    private bool HandleInterrupt(Process process)
    {
        var cpu = _realCpu;

        if (cpu.PI != 0)
        {
            Stop(process, halted: false, Describe((ProgramInterrupt)cpu.PI));
            return false;
        }

        try
        {
            switch ((SupervisorInterrupt)cpu.SI)
            {
                case SupervisorInterrupt.Input:
                    Transfer(ChannelTypeBasedOnDevice.Keyboard, 0, ChannelTypeBasedOnDevice.UserMemory, IoBlock(process));
                    break;

                case SupervisorInterrupt.Output:
                    Transfer(ChannelTypeBasedOnDevice.UserMemory, IoBlock(process), ChannelTypeBasedOnDevice.Screen, 0);
                    _console.WriteLine();
                    break;

                case SupervisorInterrupt.Stop:
                    Stop(process, halted: true, error: null);
                    return false;
            }
        }
        catch (InvalidDataException ex)
        {
            //non ASCII keyboard input or screen data
            Stop(process, halted: false, ex.Message);
            return false;
        }

        return true;
    }

    //GD xy / PD xy use VM block x, y is ignored. IC already points after the instruction
    private int IoBlock(Process process)
    {
        _mmu.TryReadWord(_realCpu.IC - 1, out uint word);
        Decoder.TryDecode(word, out var instruction);
        return process.Vm.UserMemoryBlocks[instruction.Address / Memory.WordsPerMemoryBlock];
    }

    //frees VM memory and remembers how it ended
    private void Stop(Process process, bool halted, string? error)
    {
        _manager.DestroyVirtualMachine(process.Vm);
        if (error != null)
            _console.WriteLine($"{process.Name}: {error}");
        _finished.Add(new ProcessResult(process.Name, halted, error));
    }

    private void Transfer(ChannelTypeBasedOnDevice sourceType, int sourceBlock, ChannelTypeBasedOnDevice destinationType, int destinationBlock)
    {
        _realCpu.ST = sourceType;
        _realCpu.SB = sourceBlock;
        _realCpu.DT = destinationType;
        _realCpu.DB = destinationBlock;
        _channel.Xchg();
    }

    private static string Describe(ProgramInterrupt interrupt) => interrupt switch
    {
        ProgramInterrupt.InvalidAddress => "invalid address",
        ProgramInterrupt.InvalidOpcode => "invalid instruction",
        ProgramInterrupt.DivisionByZero => "division by zero",
        ProgramInterrupt.Overflow => "overflow",
        _ => $"program interrupt {(int)interrupt}"
    };
}
