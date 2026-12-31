namespace RealVirtualMachine.Tests;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Mos;

public sealed class VmRunnerTests
{
    [Fact]
    public void Loop_IsInterruptedAfterTenInstructions()
    {
        var cpu = new Cpu();
        var userMemory = new Memory(64);
        var supervisorMemory = new Memory(16);

        //page table in block 0, virtual block i = real block i
        for (int i = 0; i < 16; i++)
            supervisorMemory.WriteWord(i, (uint)i);
        userMemory.WriteWord(0x80, 0x9080); //JMP 80

        var kernel = new MosKernel(cpu);
        var vm = kernel.Processes.Add("VM", 50);
        kernel.Resources.Create(vm, ResourceName.Interrupt, false);
        var runner = new VmRunner(kernel, new Mmu(cpu, supervisorMemory, userMemory));

        cpu.PTR = 0;
        cpu.IC = 0x80;
        cpu.TI = Scheduler.TimeQuantum;
        var elements = kernel.Resources.Get(ResourceName.Interrupt).Free;

        for (int i = 0; i < 9; i++)
            runner.Run(vm);
        Assert.Empty(elements);

        runner.Run(vm);

        var info = Assert.IsType<InterruptInfo>(Assert.Single(elements).Data);
        Assert.Equal(0, info.TI);
        Assert.Equal((byte)CpuMode.Supervisor, vm.Cpu.Mode);
    }
}