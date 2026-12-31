namespace RealVirtualMachine.Tests;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Mos;
using static RealVirtualMachine.Supervisor.ProgramParser;

public sealed class MainProcTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
    private readonly Hdd _hdd;
    private readonly StringWriter _screen = new();
    private readonly RealMachine _machine;
    private readonly MosKernel _kernel;

    public MainProcTests()
    {
        _hdd = new Hdd(_path);
        _machine = new RealMachine(_hdd, TextReader.Null, _screen);
        _kernel = new MosKernel(_machine.Cpu, new Random(1));
    }

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void CountsOnlyFinishedJobsAndDestroysGovernorsInCompletionOrder()
    {
        var root = _kernel.Processes.Add("Start_stop", 100);
        var resources = _kernel.Resources;
        resources.Create(root, ResourceName.InputEnd, false);
        resources.Create(root, ResourceName.JobStatus, false);
        resources.Create(root, ResourceName.MosEnd, false);
        var main = _kernel.ProcessManager.Create(root, "Main_proc", MainProc.Priority, new MainProc(_machine));

        Syscall Step()
        {
            Assert.Equal(ProcessState.Ready, main.State);
            Assert.True(main.Steps!.MoveNext());
            var call = main.Steps.Current;
            call.Execute(_kernel, main);
            return call;
        }

        void Send(JobStatus status)
        {
            Assert.Equal(new RequestResource(ResourceName.JobStatus), Step());
            Assert.Empty(resources.Get(ResourceName.MosEnd).Free);
            resources.Release(root, ResourceName.JobStatus, new ResourceElement(root.Id, data: status));
        }

        Assert.Equal(70, main.Priority);
        Assert.Equal(new RequestResource(ResourceName.InputEnd), Step());
        Assert.Equal(ProcessState.Block, main.State);
        resources.Release(root, ResourceName.InputEnd, new ResourceElement(root.Id, data: new InputEnd(3)));

        var job = new JobDescription(1, "TEST", 1, 6, 0, 1);
        Send(new JobStatus(JobStatusKind.Checked, 1, job));
        var create = Assert.IsType<CreateProcess>(Step());
        Assert.IsType<JobGovernor>(create.Program);
        Assert.Equal(JobGovernor.Priority, create.Priority);
        var first = Assert.Single(main.Children);

        Send(new JobStatus(JobStatusKind.Finished, 2)); // rejected before VM creation
        Send(new JobStatus(JobStatusKind.Checked, 3, job with { JobNumber = 3 }));
        Assert.IsType<CreateProcess>(Step());
        var last = main.Children[1];

        Send(new JobStatus(JobStatusKind.Finished, 3, GovernorId: last.Id));
        Assert.Equal(new DestroyProcess(last.Id), Step());
        Assert.Same(first, Assert.Single(main.Children));
        Send(new JobStatus(JobStatusKind.Finished, 1, GovernorId: first.Id));
        Assert.Equal(new DestroyProcess(first.Id), Step());
        Assert.Empty(main.Children);

        Assert.Equal(ResourceName.MosEnd, Assert.IsType<ReleaseResource>(Step()).Name);
        Assert.Equal(main.Id, Assert.Single(resources.Get(ResourceName.MosEnd).Free).SenderId);
        Assert.False(main.Steps!.MoveNext());
    }

    private void RunBatch(int limit, params string[] names)
    {
        var mmu = new Mmu(_machine.Cpu, _machine.SupervisorMemory, _machine.UserMemory);
        _kernel.RunVm = new VmRunner(_kernel, mmu).Run;
        _kernel.Processes.Add("Start_stop", StartStop.Priority, program: new StartStop(names, _machine));
        Assert.True(_kernel.Run(instructionLimit: limit));
        Assert.Empty(_kernel.Processes.All);
        Assert.Empty(_kernel.Resources.All);
    }

    [Fact]
    public void EmptyBatchShutsDownWithoutWaitingForAStatus()
    {
        RunBatch(0);
        Assert.Empty(_screen.ToString());
    }

    [Fact]
    public void MixedBatchHandlesMissingMalformedFaultingAndSuccessfulJobs()
    {
        string programs = Path.Combine(AppContext.BaseDirectory, "programs");
        _hdd.WriteProgram("BAD", [AmjTag, 0x42414400, DatTag, CodTag, 0xF000]);
        _hdd.WriteProgram("DIV0", Cli.ReadProgramFile(Path.Combine(programs, "div0.txt")));
        _hdd.WriteProgram("HELO", Cli.ReadProgramFile(Path.Combine(programs, "hello.txt")));

        RunBatch(5, "NONE", "BAD", "DIV0", "HELO");

        var lines = _screen.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(4, lines.Length);
        Assert.Contains("NONE: program not found", lines);
        Assert.Contains("BAD: Missing $END.", lines);
        Assert.Contains("DIV0: division by zero", lines);
        Assert.Contains("HELLO, WORLD!", lines);
    }

    [Fact]
    public void FifthJobRunsAfterAnotherGovernorReturnsMemory()
    {
        _hdd.WriteProgram("TEST", [AmjTag, 0x54455354, DatTag, 0x4F4B0000, CodTag, 0xE000, 0xF000, EndTag]);

        RunBatch(10, "TEST", "TEST", "TEST", "TEST", "TEST");

        Assert.Equal(string.Concat(Enumerable.Repeat($"OK{Environment.NewLine}", 5)), _screen.ToString());
    }
}
