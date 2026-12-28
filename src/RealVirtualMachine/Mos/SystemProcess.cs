namespace RealVirtualMachine.Mos;

public abstract class SystemProcess
{
    public ProcessDescriptor Self { get; internal set; } = null!;

    public abstract IEnumerable<Syscall> Body();
}