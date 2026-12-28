namespace RealVirtualMachine.Enums;

public enum ProcessState
{
    Run,
    Ready,
    Block,
    ReadySuspended, // READYS
    BlockSuspended  // BLOCKS
}