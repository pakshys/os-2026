namespace RealVirtualMachine.Mos;

using RealVirtualMachine.Enums;
using RealVirtualMachine.Hardware;
using RealVirtualMachine.Supervisor;

public sealed class JobGovernor(JobDescription job, RealMachine machine) : SystemProcess
{
    public const int Priority = 60;

    public override IEnumerable<Syscall> Body()
    {
        yield return new RequestResource(ResourceName.UserMemory, 16);
        var userBlocks = Self.Received.ToArray();

        yield return new RequestResource(ResourceName.SupervisorMemory, 3);
        var pageTable = Self.Received[0];
        var input = Self.Received[1];
        var staging = Self.Received[2];

        yield return new RequestResource(ResourceName.ChannelDevice);
        var device = Self.Received[0];
        var pages = userBlocks.Select(e => (uint)Block(e)).ToArray();
        InitializeMemory(pages, Block(pageTable), Block(staging));
        LoadProgram(pages, Block(input), Block(staging));
        yield return new ReleaseResource(ResourceName.ChannelDevice, device);
        yield return new ReleaseResource(ResourceName.SupervisorMemory, input, staging);

        yield return new CreateProcess("VM", 50, State: new CpuState
        {
            IC = ProgramParser.CodeStartAddress,
            PTR = (uint)Block(pageTable),
            Mode = (byte)CpuMode.User
        });
        var vm = Self.Children.Single();

        yield return new RequestResource(ResourceName.FromInterrupt);
        var interrupt = (FromInterrupt)Self.Received[0].Data!;
        if (interrupt.Error != ProgramInterrupt.None)
        {
            foreach (var call in SendMessage(machine, $"{job.Name}: {Describe(interrupt.Error)}"))
                yield return call;
        }

        yield return new DestroyProcess(vm.Id);
        yield return new ReleaseResource(ResourceName.UserMemory, userBlocks);
        yield return new ReleaseResource(ResourceName.SupervisorMemory, pageTable);
        yield return new ReleaseResource(ResourceName.JobStatus,
            new ResourceElement(Self.Id, data: new JobStatus(JobStatusKind.Finished,
                job.JobNumber, GovernorId: Self.Id)));
        yield return new RequestResource(ResourceName.Never);
    }

    private static int Block(ResourceElement element) => ((BlockData)element.Data!).Block;

    private void InitializeMemory(uint[] pages, int pageTable, int staging)
    {
        machine.SupervisorMemory.WriteBlock(staging, new uint[Memory.WordsPerMemoryBlock]);
        foreach (uint block in pages)
            machine.Transfer(ChannelTypeBasedOnDevice.SupervisorMemory, staging,
                ChannelTypeBasedOnDevice.UserMemory, (int)block);
        machine.SupervisorMemory.WriteBlock(pageTable, pages);
    }

    private void LoadProgram(uint[] pages, int input, int staging)
    {
        const int size = Memory.WordsPerMemoryBlock;
        int loadedBlock = -1;

        // JCL checked the layout: $AMJ, name, $DAT, data, $COD, code, $END.
        LoadSection(3, job.DataCount, 0);
        LoadSection(4 + job.DataCount, job.CodeCount, ProgramParser.CodeStartAddress / size);

        uint ReadProgramWord(int offset)
        {
            int diskBlock = job.StartBlock + offset / size;
            if (diskBlock != loadedBlock)
            {
                machine.Transfer(ChannelTypeBasedOnDevice.HDD, diskBlock,
                    ChannelTypeBasedOnDevice.SupervisorMemory, input);
                loadedBlock = diskBlock;
            }
            return machine.SupervisorMemory.ReadWord(input * size + offset % size);
        }

        void LoadSection(int offset, int count, int virtualBlock)
        {
            for (int i = 0; i < count; i += size)
            {
                for (int j = 0; j < size; j++)
                {
                    uint word = i + j < count ? ReadProgramWord(offset + i + j) : 0;
                    machine.SupervisorMemory.WriteWord(staging * size + j, word);
                }
                machine.Transfer(ChannelTypeBasedOnDevice.SupervisorMemory, staging,
                    ChannelTypeBasedOnDevice.UserMemory, (int)pages[virtualBlock++]);
            }
        }
    }

    private static string Describe(ProgramInterrupt error) => error switch
    {
        ProgramInterrupt.InvalidAddress => "invalid address",
        ProgramInterrupt.InvalidOpcode => "invalid instruction",
        ProgramInterrupt.DivisionByZero => "division by zero",
        ProgramInterrupt.Overflow => "overflow",
        (ProgramInterrupt)5 => "privileged instruction",
        _ => $"program interrupt {(int)error}"
    };
}
