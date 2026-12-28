namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;

public class ProcessDescriptor
{
    internal ProcessDescriptor(int id, string name, int priority, ProcessDescriptor? parent)
    {
        Id = id;
        Name = name;
        Priority = priority;
        Parent = parent;
    }

    public int Id { get; }
    public string Name { get; }
    public int Priority { get; set; }
    public ProcessDescriptor? Parent { get; }
    public List<ProcessDescriptor> Children { get; } = new();

    //changed only through ProcessTable.SetState
    public ProcessState State { get; internal set; }

    public CpuState Cpu { get; set; } = new();

    public List<(ResourceDescriptor Resource, ResourceElement Element)> Held { get; } = new();
    public List<ResourceDescriptor> Created { get; } = new();
    public (ResourceDescriptor Resource, int Count)? Waiting { get; set; }
    public List<ResourceElement> Received { get; } = new();

    //running body of a system process, null for VM
    public IEnumerator<Syscall>? Steps { get; internal set; }
}