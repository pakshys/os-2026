namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;

public record CreateResource(ResourceName Name, bool Reusable, params ResourceData?[] Initial) : Syscall
{
    public override void Execute(MosKernel kernel, ProcessDescriptor caller) =>
        kernel.Resources.Create(caller, Name, Reusable, Initial);
}

public record DestroyResource(ResourceName Name) : Syscall
{
    public override void Execute(MosKernel kernel, ProcessDescriptor caller) =>
        kernel.Resources.Destroy(Name);
}

public record RequestResource(ResourceName Name, int Count = 1) : Syscall
{
    public override void Execute(MosKernel kernel, ProcessDescriptor caller) =>
        kernel.Resources.Request(caller, Name, Count);
}

public record ReleaseResource(ResourceName Name, params ResourceElement[] Elements) : Syscall
{
    public override void Execute(MosKernel kernel, ProcessDescriptor caller) =>
        kernel.Resources.Release(caller, Name, Elements);
}