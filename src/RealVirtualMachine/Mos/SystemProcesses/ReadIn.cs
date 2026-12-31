namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;

public sealed class ReadIn(IReadOnlyList<string> programNames, RealMachine machine) : SystemProcess
{
    public override IEnumerable<Syscall> Body()
    {
        yield return new RequestResource(ResourceName.SupervisorMemory);
        var buffer = Self.Received[0];
        int block = ((BlockData)buffer.Data!).Block;

        //HDD block 0 is the directory
        yield return new RequestResource(ResourceName.ChannelDevice);
        var device = Self.Received[0];
        machine.Transfer(ChannelTypeBasedOnDevice.HDD, 0, ChannelTypeBasedOnDevice.SupervisorMemory, block);
        yield return new ReleaseResource(ResourceName.ChannelDevice, device);

        var directory = Hdd.ReadDirectory(machine.SupervisorMemory.ReadBlock(block));

        for (int i = 0; i < programNames.Count; i++)
        {
            int job = i + 1;
            string name = programNames[i];
            var entry = directory.FirstOrDefault(p => p.Name == name);

            if (entry != null)
            {
                var description = new JobDescription(job, name, entry.StartBlock, entry.WordCount);
                yield return new ReleaseResource(ResourceName.JobDescription,
                    new ResourceElement(Self.Id, data: description));
                continue;
            }

            foreach (var call in SendMessage(machine, $"{name}: program not found"))
                yield return call;
            yield return new ReleaseResource(ResourceName.JobStatus,
                new ResourceElement(Self.Id, data: new JobStatus(JobStatusKind.Finished, job)));
        }

        yield return new ReleaseResource(ResourceName.SupervisorMemory, buffer);
        yield return new ReleaseResource(ResourceName.InputEnd,
            new ResourceElement(Self.Id, data: new InputEnd(programNames.Count)));
        yield return new RequestResource(ResourceName.Never);
    }
}