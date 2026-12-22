// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations.Pictures;

namespace PowerSharp.Tests.Agent.Operations.Pictures;

internal static class Json
{
    public static FocalPointJson Focal(string json)
    {
        return new FocalPointJson(JsonElement.Parse(json));
    }

    public static AspectRatioJson Aspect(string json)
    {
        return new AspectRatioJson(JsonElement.Parse(json));
    }
}
