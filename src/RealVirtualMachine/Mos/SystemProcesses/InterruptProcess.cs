namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;

public sealed class InterruptProcess : SystemProcess
{
    public override IEnumerable<Syscall> Body()
    {
        while (true)
        {
            yield return new RequestResource(ResourceName.Interrupt);
            var info = (InterruptInfo)Self.Received[0].Data!;
            var vm = info.Vm;

            // PI first, then SI
            if (info.PI != 0)
            {
                vm.Cpu = vm.Cpu with { PI = 0 };
                yield return new SuspendProcess(vm.Id);
                yield return TellParent(vm, (ProgramInterrupt)info.PI);
            }
            else if (info.SI != 0)
            {
                vm.Cpu = vm.Cpu with { SI = 0 };
                yield return new SuspendProcess(vm.Id);

                if ((SupervisorInterrupt)info.SI == SupervisorInterrupt.Stop)
                    yield return TellParent(vm, ProgramInterrupt.None); // None = HALT
                else
                    yield return new ReleaseResource(ResourceName.IoRequest,
                        new ResourceElement(Self.Id, data: new VmIoRequest(vm)));
            }
            //TI only: VM is already at the back of the ready list
        }
    }

    private Syscall TellParent(ProcessDescriptor vm, ProgramInterrupt error) =>
        new ReleaseResource(ResourceName.FromInterrupt,
            new ResourceElement(Self.Id, vm.Parent!.Id, new FromInterrupt(error)));
}