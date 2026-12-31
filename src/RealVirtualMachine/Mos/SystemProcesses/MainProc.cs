namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;

public sealed class MainProc(RealMachine machine) : SystemProcess
{
    public const int Priority = 70;

    public override IEnumerable<Syscall> Body()
    {
        yield return new RequestResource(ResourceName.InputEnd);
        int remaining = ((InputEnd)Self.Received[0].Data!).JobCount;

        while (remaining > 0)
        {
            yield return new RequestResource(ResourceName.JobStatus);
            var status = (JobStatus)Self.Received[0].Data!;

            switch (status.Kind)
            {
                case JobStatusKind.Checked:
                    var job = status.Description
                        ?? throw new InvalidOperationException("Checked job is missing its description.");
                    yield return new CreateProcess("Job_Governor", JobGovernor.Priority,
                        new JobGovernor(job, machine));
                    break;

                case JobStatusKind.Finished:
                    // Read_in and JCL can reject a job before a governor exists.
                    if (status.GovernorId is int id)
                        yield return new DestroyProcess(id);
                    remaining--;
                    break;
            }
        }

        yield return new ReleaseResource(ResourceName.MosEnd, new ResourceElement(Self.Id));
    }
}
