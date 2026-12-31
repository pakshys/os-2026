namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;

public class Scheduler(ProcessTable table, Cpu cpu)
{
    public const int TimeQuantum = 10;

    // process whose registers are in the CPU now, it may already be blocked
    private ProcessDescriptor? _loaded;

    public void Schedule()
    {
        var next = table.Ready.FirstOrDefault();
        var current = table.Current;

        if (next == null || (current != null && current.Priority >= next.Priority))
            return;

        if (current != null)
            table.SetState(current, ProcessState.Ready);
        table.SetState(next, ProcessState.Run);

        if (next != _loaded)
        {
            if (_loaded != null)
                _loaded.Cpu = cpu.Save();
            cpu.Restore(next.Cpu);
            _loaded = next;
        }

        if (next.Steps == null && cpu.TI == 0)
            cpu.TI = TimeQuantum;
    }
}