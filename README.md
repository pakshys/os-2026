# os-2026

## Team members

- Gediminas Pakšys
- Danielius Starkutis
- Augustas Nevardauskas

## Starting the project

Run the command:

`dotnet run --project src/RealVirtualMachine`

## Running tests

Run the command:

`dotnet test`

Run just the nine acceptance cases from Table 19 with `dotnet test --filter FullyQualifiedName~AcceptanceTests`. Each test uses a temporary HDD.

## Commands

`dotnet run --project src/RealVirtualMachine -- <command>`

- `hdd import <name> <file>` - import a program (one 8 hex digit word per line, text after the word and lines starting with `;` are comments)
- `hdd list` - list programs on the HDD
- `hdd read <name>` - print program words
- `run [--trace] <name> [<name>...]` - submit one or more jobs to MOS. Up to four VMs run at once. Additional jobs wait for memory. The batch stops after 100,000 VM instructions.

MOS reports missing or malformed programs and VM errors on standard output and continues with the remaining jobs. Use `--trace` to print process and resource events to standard error. Tracing is off by default.

## Test programs

Test programs are in the `programs` folder:

| File | Name | What it does |
|---|---|---|
| `hello.txt` | `HELO` | prints `HELLO, WORLD!` |
| `add.txt` | `ADD` | 5 + 10, prints `OK` if result is 15 |
| `echo.txt` | `ECHO` | reads a line and prints it |
| `div0.txt` | `DIV0` | division by zero error |
| `invalid.txt` | `ADDR` | executes the instruction at FF, then fetches from 100 and raises PI = 1 |
| `overflow.txt` | `OVFL` | overflow error |
| `loop.txt` | `LOOP` | never halts, tests the timer |

Run a program and save a separate trace for a five-job batch.

```
dotnet run --project src/RealVirtualMachine -- hdd import HELO programs/hello.txt
dotnet run --project src/RealVirtualMachine -- run HELO
dotnet run --project src/RealVirtualMachine -- run --trace HELO HELO HELO HELO HELO 2> trace.txt
```
