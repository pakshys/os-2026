namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;

public sealed class ReadIn(IReadOnlyList<string> programNames) : SystemProcess
{
    public IReadOnlyList<string> ProgramNames { get; } = programNames;

    public override IEnumerable<Syscall> Body()
    {
        yield return new RequestResource(ResourceName.Never);
    }
}