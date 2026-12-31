namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Instructions;

public sealed class VmRunner
{
    private readonly MosKernel _kernel;
    private readonly CpuCycler _cycler;

    public VmRunner(MosKernel kernel, Mmu mmu)
    {
        _kernel = kernel;
        _cycler = new CpuCycler(kernel.Cpu, mmu, new Executor(kernel.Cpu, mmu));
    }

    public void Run(ProcessDescriptor vm)
    {
        var cpu = _kernel.Cpu;
        cpu.Mode = (byte)CpuMode.User;

        if (_cycler.Step() == CpuStepResult.Continue)
            return;

        // step already switched to supervisor mode
        vm.Cpu = cpu.Save();
        var info = new InterruptInfo(vm.Id, cpu.PI, cpu.SI, cpu.TI);
        _kernel.Resources.Release(vm, ResourceName.Interrupt, new ResourceElement(vm.Id, data: info));
    }
}