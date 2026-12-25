// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Mcp.Smoke;

// "dotnet run" puts the arguments that Directory.Build.props has for test projects before those of the caller, so the binary to test has a name of its own. Without it everything is for the test platform.
int binary = Array.IndexOf(args, "--binary");
return binary < 0 ? await MicrosoftTestingPlatformApplication.RunAsync(args) : BinarySmoke.Run(args.ElementAtOrDefault(binary + 1) ?? "");
