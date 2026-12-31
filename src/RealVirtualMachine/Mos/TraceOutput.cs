namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;

public sealed class TraceOutput(TextWriter output)
{
    public void Created(ProcessDescriptor process)
    {
        string parent = process.Parent == null ? "" : $" parent={process.Parent.Id}";
        output.WriteLine($"[CREATE]  {Name(process)} priority={process.Priority}{parent} state={State(process.State)}");
    }

    public void Destroyed(ProcessDescriptor process) =>
        output.WriteLine($"[DESTROY] {Name(process)}");

    public void StateChanged(ProcessDescriptor process, ProcessState previous) =>
        output.WriteLine($"[STATE]   {Name(process)} {State(previous)} -> {State(process.State)}");

    public void Requested(ProcessDescriptor process, ResourceName resource, int count) =>
        output.WriteLine($"[REQUEST] {Name(process)} {resource} x{count}");

    public void Released(ProcessDescriptor process, ResourceName resource, int count) =>
        output.WriteLine($"[RELEASE] {Name(process)} {resource} x{count}");

    public void Granted(ProcessDescriptor process, ResourceName resource, int count) =>
        output.WriteLine($"[GRANT]   {Name(process)} {resource} x{count}");

    private static string Name(ProcessDescriptor process) => $"{process.Name}#{process.Id}";

    private static string State(ProcessState state) => state switch
    {
        ProcessState.Run => "RUN",
        ProcessState.Ready => "READY",
        ProcessState.Block => "BLOCK",
        ProcessState.ReadySuspended => "READYS",
        ProcessState.BlockSuspended => "BLOCKS",
        _ => state.ToString()
    };
}
