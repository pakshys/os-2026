namespace RealVirtualMachine.Tests;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Mos;

public sealed class ReadInTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void SendsDescriptionsErrorsAndJobCount()
    {
        var hdd = new Hdd(_path);
        hdd.WriteProgram("AB", [0xF000]);
        var machine = new RealMachine(hdd, TextReader.Null, TextWriter.Null);
        var kernel = new MosKernel(machine.Cpu);
        var owner = kernel.Processes.Add("Owner", 100);

        kernel.Resources.Create(owner, ResourceName.SupervisorMemory, true,
            new BlockData(0), new BlockData(1), new BlockData(2));
        kernel.Resources.Create(owner, ResourceName.ChannelDevice, true, [null]);
        foreach (var name in new[] { ResourceName.JobDescription, ResourceName.JobStatus,
                     ResourceName.InputEnd, ResourceName.IoRequest, ResourceName.Never })
            kernel.Resources.Create(owner, name, false);

        var readIn = kernel.Processes.Add("Read_in", 80,
            program: new ReadIn(["AB", "NOPE", "TOOLONG"], machine));
        Syscall call;
        do
        {
            Assert.True(readIn.Steps!.MoveNext());
            call = readIn.Steps.Current;
            call.Execute(kernel, readIn);
        } while (call is not RequestResource { Name: ResourceName.Never });

        List<ResourceElement> Free(ResourceName name) => kernel.Resources.Get(name).Free;

        var description = Assert.IsType<JobDescription>(Assert.Single(Free(ResourceName.JobDescription)).Data);
        Assert.Equal("AB", description.Name);
        Assert.Equal(2, Free(ResourceName.JobStatus).Count);
        Assert.Equal(2, Free(ResourceName.IoRequest).Count);
        Assert.Equal(new InputEnd(3), Assert.Single(Free(ResourceName.InputEnd)).Data);
        Assert.Equal(0x4E4F5045u, machine.SupervisorMemory.ReadWord(16)); //"NOPE" in block 1
        Assert.Single(Free(ResourceName.SupervisorMemory)); //only the buffer came back
        Assert.Empty(readIn.Held);
    }
}