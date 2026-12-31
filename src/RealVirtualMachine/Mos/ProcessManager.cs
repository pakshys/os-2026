namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;

public sealed class ProcessManager(ProcessTable processes, ResourceManager resources)
{
    public ProcessDescriptor Create(ProcessDescriptor parent, string name, int priority,
        SystemProcess? program = null, CpuState? state = null)
    {
        var process = processes.Add(name, priority, parent, program);
        if (state != null)
            process.Cpu = state;
        return process;
    }

    public void Destroy(int id)
    {
        var process = Find(id);
        resources.CancelWait(process);

        foreach (var child in process.Children.ToList())
            Destroy(child.Id);
        foreach (var resource in process.Created.ToList())
            resources.Destroy(resource.Name);

        resources.ReturnHeld(process);
        processes.Remove(process);
        process.Steps?.Dispose();
    }

    public void Suspend(int id)
    {
        var process = Find(id);
        if (process.State == ProcessState.Block)
            processes.SetState(process, ProcessState.BlockSuspended);
        else if (process.State is ProcessState.Run or ProcessState.Ready)
            processes.SetState(process, ProcessState.ReadySuspended);
    }

    public void Activate(int id)
    {
        var process = Find(id);
        if (process.State == ProcessState.BlockSuspended)
            processes.SetState(process, ProcessState.Block);
        else if (process.State == ProcessState.ReadySuspended)
            processes.SetState(process, ProcessState.Ready);
    }

    public void ChangePriority(int id, int priority)
    {
        var process = Find(id);
        process.Priority = priority;
        if (process.State == ProcessState.Ready)
            processes.SetState(process, ProcessState.Ready);
    }

    private ProcessDescriptor Find(int id) => processes.All.First(p => p.Id == id);
}