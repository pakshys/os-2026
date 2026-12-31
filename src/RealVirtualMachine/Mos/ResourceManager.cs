namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;

public class ResourceManager(ProcessTable processes, Random random, TraceOutput? trace = null)
{
    private readonly Dictionary<ResourceName, ResourceDescriptor> _resources = new();
    private int _nextId = 1;

    public IEnumerable<ResourceDescriptor> All => _resources.Values;

    public ResourceDescriptor Get(ResourceName name) => _resources[name];

    public void Create(ProcessDescriptor creator, ResourceName name, bool reusable, params ResourceData?[] initial)
    {
        var elements = initial.Select(data => new ResourceElement(creator.Id, data: data));
        var resource = new ResourceDescriptor(_nextId++, name, creator.Id, reusable, elements);
        resource.Allocator = Distribute;
        _resources.Add(name, resource);
        creator.Created.Add(resource);
    }

    public void Destroy(ResourceName name)
    {
        var resource = Get(name);
        resource.Free.Clear();
        _resources.Remove(name);
        processes.All.FirstOrDefault(p => p.Id == resource.CreatorId)?.Created.Remove(resource);
    }

    public void Request(ProcessDescriptor process, ResourceName name, int count = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        var resource = Get(name);

        trace?.Requested(process, name, count);
        process.Received.Clear();
        processes.SetState(process, ProcessState.Block);
        process.Waiting = (resource, count);
        resource.Waiting.Add((process, count));
        resource.Allocator!(resource);
    }

    public void Release(ProcessDescriptor process, ResourceName name, params ResourceElement[] elements)
    {
        var resource = Get(name);
        foreach (var element in elements)
        {
            process.Held.RemoveAll(h => h.Element == element);
            resource.Free.Add(element);
        }
        trace?.Released(process, name, elements.Length);
        resource.Allocator!(resource);
    }

    public void CancelWait(ProcessDescriptor process)
    {
        process.Waiting?.Resource.Waiting.RemoveAll(w => w.Process == process);
        process.Waiting = null;
    }

    public void ReturnHeld(ProcessDescriptor process)
    {
        var held = process.Held
            .GroupBy(h => h.Resource)
            .Select(g => (g.Key.Name, Elements: g.Select(h => h.Element).ToArray()))
            .ToList();

        foreach (var (name, elements) in held)
            Release(process, name, elements);
    }

    private void Distribute(ResourceDescriptor resource)
    {
        foreach (var waiter in resource.Waiting.ToList())
        {
            var (process, count) = waiter;
            var matching = resource.Free
                .Where(e => e.ReceiverId == null || e.ReceiverId == process.Id)
                .ToList();
            if (matching.Count < count)
                continue;

            if (resource.Name == ResourceName.UserMemory)
                matching = matching.OrderBy(_ => random.Next()).ToList();

            foreach (var element in matching.Take(count))
            {
                resource.Free.Remove(element);
                process.Received.Add(element);
                if (resource.Reusable)
                    process.Held.Add((resource, element));
            }

            resource.Waiting.Remove(waiter);
            process.Waiting = null;
            trace?.Granted(process, resource.Name, count);
            processes.SetState(process, process.State == ProcessState.BlockSuspended
                ? ProcessState.ReadySuspended
                : ProcessState.Ready);
        }
    } 
}
