#!/usr/bin/env dotnet
// CompareHashes: compares the output hashes that the Tier 1 legs of the weekly determinism job uploaded (T36.16.03; FR-TST-280).
//
//   dotnet run tools/determinism/CompareHashes.cs -- <folder> <rid> [<rid> ...]
//
// <folder> holds one <rid>.tsv per leg, at any depth; the RIDs are those that must be there. Exit codes: 0 all the same, 1 a difference or a
// missing hash (the message names the subject and the RID pair), 2 usage error.
//
// PublishAot is off, as for the other tools (spec 02 section 2).
#:property PublishAot=false
#:property InvariantGlobalization=true
#:include HashComparison.cs

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Tools.Determinism;

if (args.Length < 2 || !Directory.Exists(args[0]))
{
    Console.Error.WriteLine("usage: CompareHashes <folder> <rid> [<rid> ...]");
    return 2;
}

List<string> failures = HashComparison.Compare(HashComparison.Read(args[0]), args[1..]);
if (failures.Count == 0)
{
    Console.WriteLine("The outputs of the RIDs are the same.");
    return 0;
}

// The summary comes first and every line is an error line: eng/ci/annotate.sh shows the first ones of a failed step to those who cannot read the log.
Console.WriteLine("error: " + HashComparison.Summarize(failures));
foreach (string failure in failures)
{
    Console.WriteLine("error: " + failure);
}

return 1;
