namespace RealVirtualMachine.Hardware;


/// class for general virtual processorand addr translator for virtual machine manager class
/// generally path work for supervisor or cli solution +-
public sealed class VirtualMachine
{
    internal VirtualMachine(CpuState state, int pageTableBlock, int[] userMemoryBlocks)
    {
        State = state;
        PageTableBlock = pageTableBlock;
        UserMemoryBlocks = Array.AsReadOnly(userMemoryBlocks);
    }

    public CpuState State { get; set; }

    /// supervisor-memory block containing VM page table. and mem blocks by VM
    public int PageTableBlock { get; }

    public IReadOnlyList<int> UserMemoryBlocks { get; }
}
