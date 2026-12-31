namespace RealVirtualMachine;

using RealVirtualMachine.Hardware;
using RealVirtualMachine.Mos;

//command line: hdd commands and running programs
public static class Cli
{
    public const int InstructionLimit = 100_000;
    public const string Usage = "Usage: hdd import <name> <hex-file> | hdd list | hdd read <name> | run [--trace] <name> [<name>...]";

    //returns exit code: 0 ok, 1 error
    public static int Run(string[] args, TextReader input, TextWriter output, TextWriter error, string hddPath = "hdd.txt")
    {
        try
        {
            switch (args)
            {
                case ["hdd", "import", var name, var source]:
                    var program = ReadProgramFile(source);
                    new Hdd(hddPath).WriteProgram(name, program);
                    output.WriteLine($"Imported {name}: {program.Length} words.");
                    break;
                case ["hdd", "list"]:
                    foreach (var entry in new Hdd(hddPath).ListPrograms())
                        output.WriteLine($"{entry.Name}: block {entry.StartBlock:X2}, {entry.WordCount} words");
                    break;
                case ["hdd", "read", var name]:
                    foreach (uint word in new Hdd(hddPath).ReadProgram(name))
                        output.WriteLine($"{word:X8}");
                    break;
                case ["run", .. var arguments]:
                    var names = arguments.Where(arg => arg != "--trace").ToArray();
                    if (names.Length == 0)
                        goto default;
                    RunPrograms(names, input, output, hddPath, arguments.Contains("--trace") ? error : null);
                    break;
                default:
                    output.WriteLine(Usage);
                    break;
            }
            return 0;
        }
        catch (Exception ex) when (ex is IOException or FormatException or ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            error.WriteLine(ex.Message);
            return 1;
        }
    }

    //one word per line, text after the word is a comment, empty lines and lines starting with ; are skipped
    public static uint[] ReadProgramFile(string path) =>
        File.ReadAllLines(path)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith(';'))
            .Select(line => Hdd.ParseWord(line.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries)[0]))
            .ToArray();

    private static void RunPrograms(string[] names, TextReader input, TextWriter output,
        string hddPath, TextWriter? trace)
    {
        var machine = new RealMachine(new Hdd(hddPath), input, output);
        var kernel = new MosKernel(machine.Cpu, trace: trace);
        var mmu = new Mmu(machine.Cpu, machine.SupervisorMemory, machine.UserMemory);
        kernel.RunVm = new VmRunner(kernel, mmu).Run;
        kernel.Processes.Add("Start_stop", StartStop.Priority, program: new StartStop(names, machine));

        if (!kernel.Run(InstructionLimit))
            output.WriteLine($"Stopped after {InstructionLimit} instructions.");
    }
}
