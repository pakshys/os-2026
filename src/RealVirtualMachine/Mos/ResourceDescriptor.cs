namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;

public class ResourceDescriptor(int id, ResourceName name, int creatorId, bool reusable,
    IEnumerable<ResourceElement>? elements = null)
{
    public int Id { get; } = id;
    public ResourceName Name { get; } = name;
    public int CreatorId { get; } = creatorId;
    public bool Reusable { get; } = reusable;

    public List<ResourceElement> Free { get; } = elements?.ToList() ?? new();
    public List<(ProcessDescriptor Process, int Count)> Waiting { get; } = new();
    public Action<ResourceDescriptor>? Allocator { get; set; }
}