#!/usr/bin/env dotnet
// PptDump: prints the structure of a PowerPoint 97-2003 file as stable text (T22.01.05, TR-PPT-002).
//
//   dotnet run tools/PptDump/PptDump.cs -- <file.ppt|pps|pot> [--output <file>]
//
// The dump has the stream list of the compound file, the Current User atom, the user-edit chain with every persist directory and the merged
// persist directory, the record tree of the PowerPoint Document and Pictures streams (type name, offset, version, instance and length of every
// record) and the diagnostics of the reader. The output has no value that depends on the machine, the culture or the time, so round-trip tests and
// bug reports compare dumps as text; docs/dev/pptdump.md describes the format and shows an example.
//
// Exit codes: 0 dump written, 1 the file is not a readable presentation (the dump ends with an [error] section), 2 usage error or the file cannot be
// read. This tool reads one local file; it never uses the network and starts no process.
//
// The dump itself is PptDumper.cs, which tests/PowerSharp.Tests compiles too. It reads the internal record reader of the PowerSharp assembly, which
// makes its internals visible to this app (InternalsVisibleTo PptDump in src/PowerSharp/PowerSharp.csproj).
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository allows no packages beyond the
// .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:project ../../src/PowerSharp/PowerSharp.csproj
#:include PptDumper.cs
using PowerSharp.Tools;

return PptDumper.Run(args, Console.Out, Console.Error);
