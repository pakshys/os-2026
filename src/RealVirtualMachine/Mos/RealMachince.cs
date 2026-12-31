namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;

public sealed class RealMachine
{
    private readonly ChannelDevice _channel;

    public RealMachine(Hdd hdd, TextReader keyboard, TextWriter screen)
    {
        Screen = screen;
        _channel = new ChannelDevice(Cpu, UserMemory, SupervisorMemory, hdd, keyboard, screen);
    }

    public Cpu Cpu { get; } = new();
    public Memory UserMemory { get; } = new(64);
    public Memory SupervisorMemory { get; } = new(16);
    public TextWriter Screen { get; }

    // caller must hold the channel device resource
    public void Transfer(ChannelTypeBasedOnDevice sourceType, int sourceBlock,
        ChannelTypeBasedOnDevice destinationType, int destinationBlock)
    {
        Cpu.ST = sourceType;
        Cpu.SB = sourceBlock;
        Cpu.DT = destinationType;
        Cpu.DB = destinationBlock;
        _channel.Xchg();
    }
}