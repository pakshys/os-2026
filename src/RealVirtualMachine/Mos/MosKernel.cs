namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Hardware;

public class MosKernel
{
    private readonly Scheduler _scheduler;

    public MosKernel(Cpu cpu, Random? random = null, TextWriter? trace = null)
    {
        Cpu = cpu;
        var tracer = trace == null ? null : new TraceOutput(trace);
        Processes = new ProcessTable(tracer);
        _scheduler = new Scheduler(Processes, cpu);
        Resources = new ResourceManager(Processes, random ?? Random.Shared, tracer);
        ProcessManager = new ProcessManager(Processes, Resources);
    }

    public Cpu Cpu { get; }
    public ProcessTable Processes { get; }
    public Action<ProcessDescriptor>? RunVm { get; set; }
    public ResourceManager Resources { get; }
    public ProcessManager ProcessManager { get; }

    public bool Run(int instructionLimit = int.MaxValue)
    {
        int executed = 0;
        while (Processes.All.Count > 0)
        {
            _scheduler.Schedule();
            var process = Processes.Current ?? throw new InvalidOperationException("No process is ready");

            if (process.Steps == null)
            {
                if (executed >= instructionLimit)
                    return false;
                if (RunVm == null)
                    throw new InvalidOperationException("RunVm is not set");
                RunVm(process);
                executed++;
            }
            else if (process.Steps.MoveNext())
                process.Steps.Current.Execute(this, process);
            else
                Processes.Remove(process);
        }
        return true;
    }    
}
