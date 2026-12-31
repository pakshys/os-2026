namespace RealVirtualMachine.Tests;

using RealVirtualMachine.Hardware;
using RealVirtualMachine.Mos;

public sealed class StartStopTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void MissingProgram_ShutsEverythingDownWithoutCreatingAVm()
    {
        using var screen = new StringWriter();
        var machine = new RealMachine(new Hdd(_path), TextReader.Null, screen);
        var kernel = new MosKernel(machine.Cpu, new Random(1));
        kernel.Processes.Add("Start_stop", StartStop.Priority,
            program: new StartStop(["A"], machine));

        Assert.True(kernel.Run(instructionLimit: 0));
        Assert.Equal($"A: program not found{Environment.NewLine}", screen.ToString());
        Assert.Empty(kernel.Processes.All);
        Assert.Empty(kernel.Resources.All);
    }
}
