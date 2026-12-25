// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Mcp.Tool;

/// <summary>The program cannot start as it was asked to. The message is for the person who started it.</summary>
internal sealed class ToolException(string message) : Exception(message);
