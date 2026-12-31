namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Hardware;

public record CreateProcess(string Name, int Priority,
    SystemProcess? Program = null, CpuState? State = null) : Syscall
{
    public override void Execute(MosKernel kernel, ProcessDescriptor caller) =>
        kernel.ProcessManager.Create(caller, Name, Priority, Program, State);
}

public record DestroyProcess(int Id) : Syscall
{
    public override void Execute(MosKernel kernel, ProcessDescriptor caller) =>
        kernel.ProcessManager.Destroy(Id);
}

public record SuspendProcess(int Id) : Syscall
{
    public override void Execute(MosKernel kernel, ProcessDescriptor caller) =>
        kernel.ProcessManager.Suspend(Id);
}

public record ActivateProcess(int Id) : Syscall
{
    public override void Execute(MosKernel kernel, ProcessDescriptor caller) =>
        kernel.ProcessManager.Activate(Id);
}

public record ChangePriority(int Id, int Priority) : Syscall
{
    public override void Execute(MosKernel kernel, ProcessDescriptor caller) =>
        kernel.ProcessManager.ChangePriority(Id, Priority);
}