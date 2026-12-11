// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The tests start child processes (dotnet msbuild, dotnet format) in their own temporary folders or on
// read-only inputs, so test methods can run side by side.
[assembly: Parallelize(Workers = 0, Scope = ExecutionScope.MethodLevel)]
