namespace RealVirtualMachine.Tests;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Mos;
using RealVirtualMachine.Supervisor;

public sealed class JobGovernorTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
    private readonly Hdd _hdd;
    private readonly StringWriter _screen = new();
    private readonly RealMachine _machine;
    private readonly MosKernel _kernel;
    private readonly ProcessDescriptor _parent;

    public JobGovernorTests()
    {
        _hdd = new Hdd(_path);
        _machine = new RealMachine(_hdd, TextReader.Null, _screen);
        _kernel = new MosKernel(_machine.Cpu, new Random(1));
        _parent = _kernel.Processes.Add("Main_proc", 70);
        _kernel.Resources.Create(_parent, ResourceName.UserMemory, true,
            Enumerable.Range(0, 64).Select(i => new BlockData(i)).ToArray());
        _kernel.Resources.Create(_parent, ResourceName.SupervisorMemory, true,
            new BlockData(7), new BlockData(3), new BlockData(9), new BlockData(4),
            new BlockData(8), new BlockData(1));
        _kernel.Resources.Create(_parent, ResourceName.ChannelDevice, true, [null]);
        foreach (var name in new[] { ResourceName.FromInterrupt, ResourceName.JobStatus,
                     ResourceName.IoRequest, ResourceName.Never })
            _kernel.Resources.Create(_parent, name, false);
    }

    public void Dispose() => File.Delete(_path);

    private JobDescription WriteJob(uint[] data, uint[] code)
    {
        _hdd.WriteProgram("TEST", [ProgramParser.AmjTag, 0x54455354, ProgramParser.DatTag,
            .. data, ProgramParser.CodTag, .. code, ProgramParser.EndTag]);
        var entry = _hdd.FindProgram("TEST")!;
        return new JobDescription(12, entry.Name, entry.StartBlock, entry.WordCount, data.Length, code.Length);
    }

    private ProcessDescriptor CreateGovernor(JobDescription job) =>
        _kernel.ProcessManager.Create(_parent, "Job_Governor", JobGovernor.Priority,
            new JobGovernor(job, _machine));

    private Syscall Step(ProcessDescriptor process)
    {
        Assert.Equal(ProcessState.Ready, process.State);
        Assert.True(process.Steps!.MoveNext());
        var call = process.Steps.Current;
        call.Execute(_kernel, process);
        return call;
    }

    private void RunUntilBlocked(ProcessDescriptor process, ResourceName expected)
    {
        while (process.State == ProcessState.Ready)
            Step(process);
        Assert.Equal(ProcessState.Block, process.State);
        Assert.Equal(expected, process.Waiting?.Resource.Name);
    }

    private List<ResourceElement> Free(ResourceName name) => _kernel.Resources.Get(name).Free;

    [Theory]
    [InlineData(0xF000, "OK", false)] // HALT
    [InlineData(0xF000, "OK", true)]
    [InlineData(0x7010, "OK\nTEST: division by zero", false)] // DIV AX, BX
    [InlineData(0x7010, "OK\nTEST: division by zero", true)]
    public void ScheduledVmResumesAfterOutputAndFinishes(int lastInstruction, string output, bool tracing)
    {
        var job = WriteJob([0x4F4B0000], [0xE000, (uint)lastInstruction]); // PD 00
        using var trace = new StringWriter();
        var kernel = new MosKernel(_machine.Cpu, trace: tracing ? trace : null);
        var mmu = new Mmu(_machine.Cpu, _machine.SupervisorMemory, _machine.UserMemory);
        kernel.RunVm = new VmRunner(kernel, mmu).Run;
        var root = kernel.Processes.Add("Start_stop", StartStop.Priority, program: new StartStop([], _machine));
        kernel.ProcessManager.Create(root, "CheckedJob", 70, new CheckedJob(job, _machine));

        Assert.True(kernel.Run(instructionLimit: 2));
        Assert.Equal(output.ReplaceLineEndings() + Environment.NewLine, _screen.ToString());
        Assert.Empty(kernel.Processes.All);
        if (tracing)
        {
            Assert.Contains("[CREATE]  VM#", trace.ToString());
            Assert.Contains("[DESTROY] VM#", trace.ToString());
            Assert.EndsWith($"[DESTROY] Start_stop#1{Environment.NewLine}", trace.ToString());
        }
    }

    // Supply one already checked job in place of the JCL/Main_proc pipeline.
    private sealed class CheckedJob(JobDescription job, RealMachine machine) : SystemProcess
    {
        public override IEnumerable<Syscall> Body()
        {
            yield return new CreateProcess("Job_Governor", JobGovernor.Priority, new JobGovernor(job, machine));
            yield return new RequestResource(ResourceName.JobStatus);
            var status = Assert.IsType<JobStatus>(Self.Received[0].Data);
            Assert.Equal(new JobStatus(JobStatusKind.Finished, job.JobNumber,
                GovernorId: Self.Children.Single().Id), status);
            yield return new DestroyProcess(status.GovernorId!.Value);
            yield return new ReleaseResource(ResourceName.MosEnd, new ResourceElement(Self.Id));
        }
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(12, 16)] // code starts on a disk block boundary
    [InlineData(19, 35)]
    [InlineData(128, 128)]
    public void LoadsOnlySectionWordsIntoMappedPages(int dataCount, int codeCount)
    {
        _hdd.WriteProgram("PAD", [1]); // TEST does not start in block 1
        var data = Enumerable.Range(1, dataCount).Select(i => (uint)i).ToArray();
        var code = Enumerable.Range(1001, codeCount).Select(i => (uint)i).ToArray();
        var governor = CreateGovernor(WriteJob(data, code));
        for (int i = 0; i < _machine.UserMemory.WordCount; i++)
            _machine.UserMemory.WriteWord(i, uint.MaxValue);

        Assert.Equal(60, governor.Priority);
        Assert.Equal(new RequestResource(ResourceName.UserMemory, 16), Step(governor));
        var pages = governor.Received.Select(e => (uint)((BlockData)e.Data!).Block).ToArray();
        Assert.Equal(new RequestResource(ResourceName.SupervisorMemory, 3), Step(governor));
        Assert.Equal(new RequestResource(ResourceName.ChannelDevice), Step(governor));
        Assert.Single(Assert.IsType<ReleaseResource>(Step(governor)).Elements);
        Assert.Single(Free(ResourceName.ChannelDevice));
        Assert.Equal(2, Assert.IsType<ReleaseResource>(Step(governor)).Elements.Length);
        Assert.Equal(5, Free(ResourceName.SupervisorMemory).Count);
        Assert.Empty(governor.Children);
        RunUntilBlocked(governor, ResourceName.FromInterrupt);

        var vm = Assert.Single(governor.Children);
        Assert.Equal("VM", vm.Name);
        Assert.Equal(50, vm.Priority);
        Assert.Null(vm.Steps);
        Assert.Equal(new CpuState { PTR = 7, IC = 0x80 }, vm.Cpu);
        Assert.Equal(17, governor.Held.Count);
        Assert.Equal(pages, _machine.SupervisorMemory.ReadBlock(7));
        var expected = new uint[256];
        data.CopyTo(expected, 0);
        code.CopyTo(expected, 0x80);
        Assert.Equal(expected, pages.SelectMany(p => _machine.UserMemory.ReadBlock((int)p)));
        Assert.All(Free(ResourceName.UserMemory), e =>
            Assert.All(_machine.UserMemory.ReadBlock(((BlockData)e.Data!).Block),
                word => Assert.Equal(uint.MaxValue, word)));
    }

    [Fact]
    public void HaltFinishesOnlyTheAddressedJobAndReturnsItsMemory()
    {
        var job = WriteJob([], [0xF000]);
        var first = CreateGovernor(job);
        var second = CreateGovernor(job with { JobNumber = 13 });
        RunUntilBlocked(first, ResourceName.FromInterrupt);
        RunUntilBlocked(second, ResourceName.FromInterrupt);
        var vm = Assert.Single(second.Children);

        _kernel.Resources.Release(_parent, ResourceName.FromInterrupt,
            new ResourceElement(_parent.Id, second.Id, new FromInterrupt(ProgramInterrupt.None)));
        RunUntilBlocked(second, ResourceName.Never);

        Assert.Equal(ProcessState.Block, first.State);
        Assert.Single(first.Children);
        Assert.Empty(second.Children);
        Assert.DoesNotContain(vm, _kernel.Processes.All);
        Assert.Empty(second.Held);
        Assert.Equal(48, Free(ResourceName.UserMemory).Count);
        Assert.Equal(5, Free(ResourceName.SupervisorMemory).Count);
        Assert.Empty(Free(ResourceName.IoRequest));
        Assert.Equal(new JobStatus(JobStatusKind.Finished, 13, GovernorId: second.Id),
            Assert.Single(Free(ResourceName.JobStatus)).Data);
    }

    [Fact]
    public void FifthGovernorWaitsForMemoryUntilOneVmFinishes()
    {
        var job = WriteJob([], [0xF000]);
        var governors = Enumerable.Range(1, 5).Select(i => CreateGovernor(job with { JobNumber = i })).ToArray();
        foreach (var governor in governors.Take(4))
            RunUntilBlocked(governor, ResourceName.FromInterrupt);
        var fifth = governors[4];
        RunUntilBlocked(fifth, ResourceName.UserMemory);
        Assert.Empty(fifth.Held);
        Assert.Empty(fifth.Children);

        _kernel.Resources.Release(_parent, ResourceName.FromInterrupt,
            new ResourceElement(_parent.Id, governors[0].Id, new FromInterrupt(ProgramInterrupt.None)));
        RunUntilBlocked(governors[0], ResourceName.Never);
        Assert.Equal(ProcessState.Ready, fifth.State);
        RunUntilBlocked(fifth, ResourceName.FromInterrupt);
        Assert.Single(fifth.Children);
        Assert.Empty(Free(ResourceName.UserMemory));
    }

    [Theory]
    [InlineData(1, "invalid address")]
    [InlineData(2, "invalid instruction")]
    [InlineData(3, "division by zero")]
    [InlineData(4, "overflow")]
    [InlineData(5, "privileged instruction")]
    public void PiPrintsMessageAndFinishesJob(int pi, string message)
    {
        var governor = CreateGovernor(WriteJob([], [0xF000]));
        RunUntilBlocked(governor, ResourceName.FromInterrupt);
        _kernel.Resources.Release(_parent, ResourceName.FromInterrupt,
            new ResourceElement(_parent.Id, governor.Id, new FromInterrupt((ProgramInterrupt)pi)));
        RunUntilBlocked(governor, ResourceName.Never);
        var io = _kernel.Processes.Add("Get_Put_Data", 85, program: new GetPutData(_machine));
        RunUntilBlocked(io, ResourceName.IoRequest);

        Assert.Equal($"TEST: {message}{Environment.NewLine}", _screen.ToString());
        Assert.Empty(governor.Children);
        Assert.Empty(governor.Held);
        Assert.Equal(64, Free(ResourceName.UserMemory).Count);
        Assert.Equal(6, Free(ResourceName.SupervisorMemory).Count);
        Assert.Single(Free(ResourceName.ChannelDevice));
        Assert.Equal(new JobStatus(JobStatusKind.Finished, 12, GovernorId: governor.Id),
            Assert.Single(Free(ResourceName.JobStatus)).Data);
    }
}
