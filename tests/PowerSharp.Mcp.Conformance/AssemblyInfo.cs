// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Each of these tests runs a server and a client, which work at the same time. With a class on every processor they wait for each other until their time is over.
[assembly: Parallelize(Workers = 3, Scope = ExecutionScope.ClassLevel)]
