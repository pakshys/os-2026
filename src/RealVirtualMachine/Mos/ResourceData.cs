namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;

// information carried by a resource element
public abstract record ResourceData;

// user or supervisor memory block number
public sealed record BlockData(int Block) : ResourceData;

// counts are 0 until JCL fills them in
public sealed record JobDescription(
    int JobNumber, string Name, int StartBlock, int Length,
    int DataCount = 0, int CodeCount = 0) : ResourceData;

public sealed record InputEnd(int JobCount) : ResourceData;

public sealed record JobStatus(
    JobStatusKind Kind, int JobNumber,
    JobDescription? Description = null, int? GovernorId = null) : ResourceData;

public sealed record InterruptInfo(ProcessDescriptor Vm, byte PI, byte SI, byte TI) : ResourceData;

// Error = None means HALT
public sealed record FromInterrupt(ProgramInterrupt Error) : ResourceData;

// input or output for a VM
public sealed record VmIoRequest(ProcessDescriptor Vm) : ResourceData;

// print a message stored in a supervisor block
public sealed record MessageIoRequest(int Block) : ResourceData;