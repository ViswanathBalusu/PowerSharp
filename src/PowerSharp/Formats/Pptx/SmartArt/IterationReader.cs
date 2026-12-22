// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>Reads the iteration attributes of <c>dgm:presOf</c>, <c>dgm:forEach</c> and <c>dgm:if</c> (SR-SMA-056).</summary>
internal static class IterationReader
{
    /// <summary>Reads the attributes of the element the reader is on.</summary>
    public static Iteration Read(DefinitionElementReader element)
    {
        return Iteration.Parse(
            element.Text("axis"),
            element.Text("ptType"),
            element.Text("hideLastTrans"),
            element.Text("st"),
            element.Text("cnt"),
            element.Text("step"),
            element.Raw);
    }
}
