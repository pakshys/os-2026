namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;

public sealed class StartStop(IReadOnlyList<string> programNames, RealMachine machine) : SystemProcess
{
    public const int Priority = 100;

    public override IEnumerable<Syscall> Body()
    {
        // reusable resources
        yield return new CreateResource(ResourceName.UserMemory, true, Blocks(64));
        yield return new CreateResource(ResourceName.SupervisorMemory, true, Blocks(16));
        yield return new CreateResource(ResourceName.ChannelDevice, true, [null]);

        // messages
        ResourceName[] messages =
        [
            ResourceName.MosEnd, ResourceName.JobDescription, ResourceName.InputEnd,
            ResourceName.JobStatus, ResourceName.Interrupt, ResourceName.FromInterrupt,
            ResourceName.IoRequest, ResourceName.Never
        ];
        foreach (var name in messages)
            yield return new CreateResource(name, false);

        //permanent processes
        yield return new CreateProcess("Read_in", 80, new ReadIn(programNames, machine));
        yield return new CreateProcess("JCL", Jcl.Priority, new Jcl(machine));
        yield return new CreateProcess("Main_proc", MainProc.Priority, new MainProc(machine));
        yield return new CreateProcess("Interrupt", 90, new InterruptProcess());
        yield return new CreateProcess("Get_Put_Data", 85, new GetPutData(machine));

        yield return new RequestResource(ResourceName.MosEnd);

        // shutdown: processes first, then resources
        foreach (var child in Self.Children.ToList())
            yield return new DestroyProcess(child.Id);
        foreach (var name in Self.Created.Select(r => r.Name).ToList())
            yield return new DestroyResource(name);
    }

    private static ResourceData?[] Blocks(int count) =>
        Enumerable.Range(0, count).Select(i => (ResourceData?)new BlockData(i)).ToArray();
}
