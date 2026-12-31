namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Instructions;

public sealed class GetPutData(RealMachine machine) : SystemProcess
{
    public override IEnumerable<Syscall> Body()
    {
        while (true)
        {
            yield return new RequestResource(ResourceName.IoRequest);
            var request = Self.Received[0].Data;

            yield return new RequestResource(ResourceName.ChannelDevice);
            var device = Self.Received[0];

            if (request is VmIoRequest io)
                TransferForVm(io.Vm);
            else if (request is MessageIoRequest message)
                Print(ChannelTypeBasedOnDevice.SupervisorMemory, message.Block);

            yield return new ReleaseResource(ResourceName.ChannelDevice, device);

            if (request is VmIoRequest done)
                yield return new ActivateProcess(done.Vm.Id);
            else if (request is MessageIoRequest sent)
                yield return new ReleaseResource(ResourceName.SupervisorMemory,
                    new ResourceElement(Self.Id, data: new BlockData(sent.Block)));
        }
    }

    private void TransferForVm(ProcessDescriptor vm)
    {
        // GD or PD is the instruction before IC
        var mmu = new Mmu(new Cpu { PTR = vm.Cpu.PTR }, machine.SupervisorMemory, machine.UserMemory);
        mmu.TryReadWord(vm.Cpu.IC - 1, out uint word);
        Decoder.TryDecode(word, out var instruction);

        int pageTableStart = (int)vm.Cpu.PTR * Memory.WordsPerMemoryBlock;
        int virtualBlock = instruction.Address / Memory.WordsPerMemoryBlock;
        int block = (int)machine.SupervisorMemory.ReadWord(pageTableStart + virtualBlock);

        if (instruction.Opcode == Opcode.GD)
            machine.Transfer(ChannelTypeBasedOnDevice.Keyboard, 0, ChannelTypeBasedOnDevice.UserMemory, block);
        else
            Print(ChannelTypeBasedOnDevice.UserMemory, block);
    }

    private void Print(ChannelTypeBasedOnDevice source, int block)
    {
        machine.Transfer(source, block, ChannelTypeBasedOnDevice.Screen, 0);
        machine.Screen.WriteLine();
    }
}