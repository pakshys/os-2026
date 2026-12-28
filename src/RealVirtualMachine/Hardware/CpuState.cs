namespace RealVirtualMachine.Hardware;

public record CpuState
{
    public int AX { get; init; }
    public int BX { get; init; }
    public int CX { get; init; }
    public int DX { get; init; }
    public byte Flags { get; init; }
    public uint PTR { get; init; }
    public byte Mode { get; init; }
    public ushort IC { get; init; }
    public byte SI { get; init; }
    public byte PI { get; init; }
    public byte TI { get; init; }
}