namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;

public class ProcessTable(TraceOutput? trace = null)
{
    private readonly List<ProcessDescriptor> _all = new();
    private readonly List<ProcessDescriptor> _ready = new();
    private readonly List<ProcessDescriptor> _blocked = new();
    private int _nextId = 1;

    public IReadOnlyList<ProcessDescriptor> All => _all;
    public IReadOnlyList<ProcessDescriptor> Ready => _ready;
    public IReadOnlyList<ProcessDescriptor> Blocked => _blocked;
    public ProcessDescriptor? Current { get; private set; }

    public ProcessDescriptor Add(string name, int priority,
        ProcessDescriptor? parent = null, SystemProcess? program = null)
    {
        var process = new ProcessDescriptor(_nextId++, name, priority, parent)
        {
            State = ProcessState.Ready
        };
        if (program != null)
        {
            process.Cpu = new CpuState { Mode = (byte)CpuMode.Supervisor };
            program.Self = process;
            process.Steps = program.Body().GetEnumerator();
        }

        _all.Add(process);
        parent?.Children.Add(process);
        SetState(process, ProcessState.Ready);
        trace?.Created(process);
        return process;
    }

    public void SetState(ProcessDescriptor process, ProcessState state)
    {
        var previous = process.State;
        Detach(process);
        process.State = state;

        switch (state)
        {
            case ProcessState.Run:
                if (Current != null)
                    throw new InvalidOperationException("Another process is already running.");
                Current = process;
                break;
            case ProcessState.Ready:
                //after all processes with the same or higher priority
                int index = _ready.FindIndex(p => p.Priority < process.Priority);
                _ready.Insert(index < 0 ? _ready.Count : index, process);
                break;
            case ProcessState.Block:
            case ProcessState.BlockSuspended:
                _blocked.Add(process);
                break;
        }

        if (previous != state)
            trace?.StateChanged(process, previous);
    }

    public void Remove(ProcessDescriptor process)
    {
        Detach(process);
        bool removed = _all.Remove(process);
        process.Parent?.Children.Remove(process);
        if (removed)
            trace?.Destroyed(process);
    }

    private void Detach(ProcessDescriptor process)
    {
        _ready.Remove(process);
        _blocked.Remove(process);
        if (Current == process)
            Current = null;
    }
}
