namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;

public abstract class SystemProcess
{
    public ProcessDescriptor Self { get; internal set; } = null!;

    public abstract IEnumerable<Syscall> Body();

    //prints text through Get_Put_Data, at most one block (64 chars)
    protected IEnumerable<Syscall> SendMessage(RealMachine machine, string text)
    {
        yield return new RequestResource(ResourceName.SupervisorMemory);
        var element = Self.Received[0];
        int block = ((BlockData)element.Data!).Block;
        machine.SupervisorMemory.WriteBlock(block, Encode(text));

        //Get_Put_Data frees the block, so it is no longer ours
        Self.Held.RemoveAll(h => h.Element == element);
        yield return new ReleaseResource(ResourceName.IoRequest,
            new ResourceElement(Self.Id, data: new MessageIoRequest(block)));
    }

    private static uint[] Encode(string text)
    {
        var words = new uint[16];
        for (int i = 0; i < 64; i++)
        {
            char c = i < text.Length ? text[i] : '\0';
            words[i / 4] = (words[i / 4] << 8) | (c > 0x7F ? '?' : c);
        }
        return words;
    }
}