namespace RealVirtualMachine.Mos;

public abstract record Syscall
{
    public abstract void Execute(MosKernel kernel, ProcessDescriptor caller);
}