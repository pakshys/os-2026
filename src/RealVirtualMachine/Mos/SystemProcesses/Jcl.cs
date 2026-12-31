namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;

public sealed class Jcl : SystemProcess
{
    public override IEnumerable<Syscall> Body()
    {
        yield return new RequestResource(ResourceName.Never);
    }
}