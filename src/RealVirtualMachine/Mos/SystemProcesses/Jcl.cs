namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Supervisor;

public sealed class Jcl(RealMachine machine) : SystemProcess
{
    public const int Priority = 75;

    public override IEnumerable<Syscall> Body()
    {
        while (true)
        {
            yield return new RequestResource(ResourceName.JobDescription);
            var job = (JobDescription)Self.Received[0].Data!;
            string? error = null;

            if (job.Length > ProgramParser.MaximumProgramWords)
                error = $"Program exceeds {ProgramParser.MaximumProgramWords} words.";
            else
            {
                yield return new RequestResource(ResourceName.SupervisorMemory);
                var buffer = Self.Received[0];
                int block = ((BlockData)buffer.Data!).Block;

                yield return new RequestResource(ResourceName.ChannelDevice);
                var device = Self.Received[0];
                var words = ReadProgram(job, block);
                yield return new ReleaseResource(ResourceName.ChannelDevice, device);
                yield return new ReleaseResource(ResourceName.SupervisorMemory, buffer);

                try
                {
                    var program = ProgramParser.Parse(words);
                    job = job with { DataCount = program.Data.Length, CodeCount = program.Code.Length };
                }
                catch (FormatException ex)
                {
                    error = ex.Message;
                }
            }

            JobStatus status;
            if (error == null)
                status = new JobStatus(JobStatusKind.Checked, job.JobNumber, job);
            else
            {
                foreach (var call in SendMessage(machine, $"{job.Name}: {error}"))
                    yield return call;
                status = new JobStatus(JobStatusKind.Finished, job.JobNumber);
            }

            yield return new ReleaseResource(ResourceName.JobStatus,
                new ResourceElement(Self.Id, data: status));
        }
    }

    private List<uint> ReadProgram(JobDescription job, int buffer)
    {
        var words = new List<uint>(job.Length);
        const int size = Memory.WordsPerMemoryBlock;
        for (int offset = 0; offset < job.Length; offset += size)
        {
            machine.Transfer(ChannelTypeBasedOnDevice.HDD, job.StartBlock + offset / size,
                ChannelTypeBasedOnDevice.SupervisorMemory, buffer);

            // The final disk block may contain padding after $END.
            int count = Math.Min(size, job.Length - offset);
            words.AddRange(machine.SupervisorMemory.ReadBlock(buffer).Take(count));
        }
        return words;
    }
}
