namespace RealVirtualMachine.Tests;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Mos;
using static RealVirtualMachine.Supervisor.ProgramParser;

public sealed class JclTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
    private readonly Hdd _hdd;
    private readonly StringWriter _screen = new();
    private readonly StringWriter _trace = new();
    private readonly RealMachine _machine;

    public JclTests()
    {
        _hdd = new Hdd(_path);
        _machine = new RealMachine(_hdd, TextReader.Null, _screen);
    }

    public void Dispose() => File.Delete(_path);

    private static uint[] Program(int data, int code) =>
        [AmjTag, 0x54455354, DatTag, .. new uint[data], CodTag, .. Enumerable.Repeat(0xF000u, code), EndTag];

    private List<JobStatus> RunJobs(params string[] names)
    {
        var kernel = new MosKernel(_machine.Cpu, trace: _trace);
        var root = kernel.Processes.Add("Start_stop", StartStop.Priority, program: new StartStop(names, _machine));
        var collector = new CollectStatuses(kernel);
        // Inspect JCL's output before Main_proc consumes it and starts the VMs.
        kernel.ProcessManager.Create(root, "Collector", MainProc.Priority + 1, collector);
        Assert.True(kernel.Run(instructionLimit: 0));
        return collector.Statuses;
    }

    private sealed class CollectStatuses(MosKernel kernel) : SystemProcess
    {
        public List<JobStatus> Statuses { get; } = new();

        public override IEnumerable<Syscall> Body()
        {
            yield return new RequestResource(ResourceName.InputEnd);
            int count = ((InputEnd)Self.Received[0].Data!).JobCount;
            yield return new RequestResource(ResourceName.JobStatus, count);
            Statuses.AddRange(Self.Received.Select(e => Assert.IsType<JobStatus>(e.Data)));

            var jcl = kernel.Processes.All.Single(p => p.Name == "JCL");
            Assert.Equal(75, jcl.Priority);
            Assert.Equal(ResourceName.JobDescription, jcl.Waiting?.Resource.Name);
            Assert.Empty(jcl.Held);
            Assert.Empty(kernel.Resources.Get(ResourceName.JobStatus).Free);
            Assert.Single(kernel.Resources.Get(ResourceName.ChannelDevice).Free);
            Assert.Equal(16, kernel.Resources.Get(ResourceName.SupervisorMemory).Free.Count);
            yield return new ReleaseResource(ResourceName.MosEnd, new ResourceElement(Self.Id));
        }
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(5, 6)] // exactly one block
    [InlineData(19, 35)] // partial last block
    [InlineData(128, 128)] // 261 words
    public void CheckedDescriptionPreservesLocationAndAddsCounts(int data, int code)
    {
        _hdd.WriteProgram("PAD", [1]);
        var words = Program(data, code);
        _hdd.WriteProgram("TEST", words);

        var status = Assert.Single(RunJobs("TEST"));

        var description = new JobDescription(1, "TEST", 2, words.Length, data, code);
        Assert.Equal(new JobStatus(JobStatusKind.Checked, 1, description), status);
        Assert.Empty(_screen.ToString());
    }

    [Fact]
    public void RejectsOversizedJobWithoutRequestingTheChannel()
    {
        _hdd.WriteProgram("LONG", new uint[262]);

        Assert.Equal(new JobStatus(JobStatusKind.Finished, 1), Assert.Single(RunJobs("LONG")));
        Assert.Equal($"LONG: Program exceeds 261 words.{Environment.NewLine}", _screen.ToString());
        Assert.DoesNotContain(_trace.ToString().Split('\n'),
            line => line.StartsWith("[REQUEST] JCL#") && line.Contains("ChannelDevice"));
    }

    [Fact]
    public void InvalidJobPrintsErrorAndNextJobStillRunsThroughJcl()
    {
        _hdd.WriteProgram("TEST", Program(2, 1));
        _hdd.WriteProgram("BAD", [AmjTag, 0x42414400, DatTag, CodTag, 0xF000]);

        var statuses = RunJobs("TEST", "BAD", "TEST");

        Assert.Equal($"BAD: Missing $END.{Environment.NewLine}", _screen.ToString());
        var description = new JobDescription(1, "TEST", 1, 8, 2, 1);
        Assert.Equal(new JobStatus(JobStatusKind.Checked, 1, description), statuses[0]);
        Assert.Equal(new JobStatus(JobStatusKind.Finished, 2), statuses[1]);
        Assert.Equal(new JobStatus(JobStatusKind.Checked, 3, description with { JobNumber = 3 }), statuses[2]);
    }

    [Fact]
    public void WaitsForChannelThenReleasesBothResourcesBeforePublishingStatus()
    {
        _hdd.WriteProgram("TEST", Program(0, 1));
        var kernel = new MosKernel(_machine.Cpu);
        var owner = kernel.Processes.Add("Owner", 100);
        var resources = kernel.Resources;
        resources.Create(owner, ResourceName.JobDescription, false, new JobDescription(1, "TEST", 1, 6));
        resources.Create(owner, ResourceName.SupervisorMemory, true, new BlockData(7));
        resources.Create(owner, ResourceName.ChannelDevice, true, [null]);
        resources.Create(owner, ResourceName.JobStatus, false);
        resources.Request(owner, ResourceName.ChannelDevice);
        var jcl = kernel.Processes.Add("JCL", Jcl.Priority, program: new Jcl(_machine));

        void Step()
        {
            Assert.Equal(ProcessState.Ready, jcl.State);
            Assert.True(jcl.Steps!.MoveNext());
            jcl.Steps.Current.Execute(kernel, jcl);
        }

        Step(); // description
        Step(); // buffer
        Step(); // channel is busy
        Assert.Equal(ResourceName.ChannelDevice, jcl.Waiting?.Resource.Name);
        Assert.Empty(resources.Get(ResourceName.JobStatus).Free);
        resources.Release(owner, ResourceName.ChannelDevice, owner.Received[0]);
        Step(); // read, release channel
        Assert.Single(resources.Get(ResourceName.ChannelDevice).Free);
        Assert.Equal(AmjTag, _machine.SupervisorMemory.ReadWord(7 * Memory.WordsPerMemoryBlock));
        Step(); // release buffer
        Assert.Empty(jcl.Held);
        Assert.Empty(resources.Get(ResourceName.JobStatus).Free);
        Step(); // publish status
        Assert.Single(resources.Get(ResourceName.JobStatus).Free);
    }
}
