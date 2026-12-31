namespace RealVirtualMachine.Tests;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Mos;

public sealed class GetPutDataTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
    private readonly StringWriter _screen = new();
    private readonly RealMachine _machine;
    private readonly MosKernel _kernel;
    private readonly ProcessDescriptor _owner, _vm, _process;

    public GetPutDataTests()
    {
        _machine = new RealMachine(new Hdd(_path), new StringReader("HI"), _screen);
        _kernel = new MosKernel(_machine.Cpu);
        _owner = _kernel.Processes.Add("Owner", 100);
        _kernel.Resources.Create(_owner, ResourceName.IoRequest, false);
        _kernel.Resources.Create(_owner, ResourceName.ChannelDevice, true, [null]);
        _kernel.Resources.Create(_owner, ResourceName.SupervisorMemory, true);

        //page table in block 0: virtual block i = real block i + 16
        for (int i = 0; i < 16; i++)
            _machine.SupervisorMemory.WriteWord(i, (uint)i + 16);

        _vm = _kernel.ProcessManager.Create(_owner, "VM", 50, state: new CpuState { IC = 0x81 });
        _process = _kernel.Processes.Add("Get_Put_Data", 85, program: new GetPutData(_machine));
        Step(); //first request, blocks
    }

    public void Dispose() => File.Delete(_path);

    private Syscall Step()
    {
        Assert.True(_process.Steps!.MoveNext());
        _process.Steps.Current.Execute(_kernel, _process);
        return _process.Steps.Current;
    }

    private void Serve(ResourceData request)
    {
        _kernel.Resources.Release(_owner, ResourceName.IoRequest, new ResourceElement(_owner.Id, data: request));
        while (Step() is not RequestResource { Name: ResourceName.IoRequest }) { }
    }

    private void ServeVm(uint instruction)
    {
        _machine.UserMemory.WriteWord(24 * 16, instruction); //virtual 80
        _kernel.Processes.SetState(_vm, ProcessState.ReadySuspended);
        Serve(new VmIoRequest(_vm));
        Assert.Equal(ProcessState.Ready, _vm.State);
    }

    [Fact]
    public void Gd_ReadsKeyboardIntoVmBlock()
    {
        ServeVm(0xD010); //GD 10

        Assert.Equal(0x48492020u, _machine.UserMemory.ReadWord(17 * 16));
    }

    [Fact]
    public void Pd_PrintsVmBlock()
    {
        _machine.UserMemory.WriteWord(17 * 16, 0x48490000);

        ServeVm(0xE010); //PD 10

        Assert.Equal("HI" + Environment.NewLine, _screen.ToString());
    }

    [Fact]
    public void Message_IsPrintedAndBlockFreed()
    {
        _machine.SupervisorMemory.WriteWord(5 * 16, 0x48490000);

        Serve(new MessageIoRequest(5));

        Assert.Equal("HI" + Environment.NewLine, _screen.ToString());
        var free = _kernel.Resources.Get(ResourceName.SupervisorMemory).Free;
        Assert.Equal(new BlockData(5), Assert.Single(free).Data);
    }
}