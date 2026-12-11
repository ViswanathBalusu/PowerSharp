// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace GateTrimAnalysis;

internal static class Dump
{
    internal static string Write(object value)
    {
        return JsonSerializer.Serialize(value);
    }
}
