namespace RealVirtualMachine.Tests;

using RealVirtualMachine;
using RealVirtualMachine.Hardware;
using static RealVirtualMachine.Supervisor.ProgramParser;

public sealed class CliTests : IDisposable
{
    //each test gets its own disk image
    private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
    //test programs are copied next to the test dll
    private static readonly string Programs = Path.Combine(AppContext.BaseDirectory, "programs");

    public void Dispose() { if (File.Exists(_path)) File.Delete(_path); }

    private (int Code, string Output, string Error) Run(string input, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        int code = Cli.Run(args, new StringReader(input), output, error, _path);
        return (code, output.ToString(), error.ToString());
    }

    private void Import(string name, string file) =>
        Assert.Equal(0, Run("", "hdd", "import", name, Path.Combine(Programs, file)).Code);

    private static string Lines(params string[] lines) =>
        string.Concat(lines.Select(line => line + Environment.NewLine));

    [Theory]
    [InlineData("HELO", "hello.txt", "HELLO, WORLD!")]
    [InlineData("ADD", "add.txt", "OK")]
    [InlineData("DIV0", "div0.txt", "DIV0: division by zero")]
    [InlineData("OVFL", "overflow.txt", "OVFL: overflow")]
    public void Run_TestProgram_PrintsExpectedOutput(string name, string file, string expected)
    {
        Import(name, file);

        var result = Run("", "run", name);

        Assert.Equal(0, result.Code);
        Assert.Equal(Lines(expected), result.Output);
        Assert.Empty(result.Error);
    }

    [Fact]
    public void Run_TraceGoesToStandardErrorAndDoesNotChangeProgramOutput()
    {
        Import("HELO", "hello.txt");
        var result = Run("", "run", "--trace", "HELO");

        Assert.Equal(0, result.Code);
        Assert.Equal(Lines("HELLO, WORLD!"), result.Output);
        Assert.StartsWith("[CREATE]  Start_stop#", result.Error);
        Assert.Contains("[REQUEST] Main_proc#", result.Error);
        Assert.Contains("[GRANT]   Job_Governor#", result.Error);
        Assert.Contains("[STATE]   VM#", result.Error);
        Assert.Contains("[RELEASE] Main_proc#", result.Error);
        Assert.EndsWith(Lines("[DESTROY] Start_stop#1"), result.Error);
    }

    [Fact]
    public void Run_MoreThanFourJobsWaitForMemoryAndAllFinish()
    {
        Import("HELO", "hello.txt");
        var result = Run("", "run", "HELO", "HELO", "HELO", "HELO", "HELO");

        Assert.Equal(0, result.Code);
        Assert.Equal(string.Concat(Enumerable.Repeat(Lines("HELLO, WORLD!"), 5)), result.Output);
        Assert.Empty(result.Error);
    }

    [Fact]
    public void Run_JobErrorsDoNotAbortTheBatch()
    {
        var hdd = new Hdd(_path);
        hdd.WriteProgram("BAD", [AmjTag, 0x42414400, DatTag, CodTag, 0xF000]);
        hdd.WriteProgram("OP", [AmjTag, 0x4F500000, DatTag, CodTag, 0x0000, EndTag]);
        Import("HELO", "hello.txt");

        var result = Run("", "run", "NONE", "BAD", "OP", "HELO");

        Assert.Equal(0, result.Code);
        Assert.Equal(Lines("NONE: program not found", "BAD: Missing $END.",
            "OP: invalid instruction", "HELLO, WORLD!"), result.Output);
        Assert.Empty(result.Error);
    }

    [Fact]
    public void Run_Echo_PrintsKeyboardLine()
    {
        Import("ECHO", "echo.txt");

        var result = Run("labas\n", "run", "ECHO");

        Assert.Equal(Lines("labas" + new string(' ', 59)), result.Output);
    }

    [Theory]
    [InlineData("abc", "abc")]
    [InlineData("ąčę", "???")]
    public void Run_KeyboardAndScreenUseTheWholeAddressedBlock(string input, string expected)
    {
        // GD 1F and PD 10 both refer to virtual block 1.
        new Hdd(_path).WriteProgram("ECHO", [AmjTag, 0x4543484F, DatTag, CodTag,
            0xD01F, 0xE010, 0xF000, EndTag]);

        var result = Run(Lines(input), "run", "ECHO");

        Assert.Equal(0, result.Code);
        Assert.Equal(Lines(expected.PadRight(64)), result.Output);
    }

    //LOOP never halts, timer still lets HELO finish
    [Fact]
    public void Run_LoopWithOtherProgram_StopsAtLimit()
    {
        Import("LOOP", "loop.txt");
        Import("HELO", "hello.txt");

        var result = Run("", "run", "LOOP", "HELO");

        Assert.Equal(0, result.Code);
        Assert.Equal(Lines("HELLO, WORLD!", $"Stopped after {Cli.InstructionLimit} instructions."), result.Output);
    }

    [Fact]
    public void Import_SkipsCommentsAndEmptyLines()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(file, ["; comment", "", "  0000F000 ; HALT", "00000001"]);
            Assert.Equal([0xF000u, 1u], Cli.ReadProgramFile(file));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void List_ShowsImportedPrograms()
    {
        Import("HELO", "hello.txt");
        Import("ECHO", "echo.txt");

        var result = Run("", "hdd", "list");

        Assert.Equal(Lines("HELO: block 01, 11 words", "ECHO: block 02, 8 words"), result.Output);
    }

    [Fact]
    public void MissingImportFile_ReturnsExitCodeOne()
    {
        var result = Run("", "hdd", "import", "X", Path.Combine(Programs, "missing.txt"));
        Assert.Equal(1, result.Code);
        Assert.NotEmpty(result.Error);
    }

    [Theory]
    [InlineData("hello")]
    [InlineData("run")]
    [InlineData("run", "--trace")]
    public void UnknownCommandOrMissingJob_PrintsUsage(params string[] args)
    {
        var result = Run("", args);

        Assert.Equal(0, result.Code);
        Assert.Equal(Lines(Cli.Usage), result.Output);
        Assert.Empty(result.Error);
    }
}
