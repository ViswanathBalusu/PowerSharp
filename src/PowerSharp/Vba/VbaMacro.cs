// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Vba;

/// <summary>
/// A public procedure (<c>Sub</c> or <c>Function</c>) of a standard module that can be run as a macro, found by the
/// lightweight source scan of <see cref="MacroEnumerator"/> (FR-VBA-142). It is data about the source text: nothing
/// is compiled or run.
/// </summary>
public sealed class VbaMacro
{
    internal VbaMacro(string name, string moduleName, bool isFunction, int parameterCount, bool isAutoRun, int line)
    {
        Name = name;
        ModuleName = moduleName;
        IsFunction = isFunction;
        ParameterCount = parameterCount;
        IsAutoRun = isAutoRun;
        Line = line;
    }

    /// <summary>Gets the procedure name as written in the source, without a type-declaration suffix or brackets.</summary>
    public string Name { get; }

    /// <summary>Gets the name of the standard module that declares the procedure.</summary>
    public string ModuleName { get; }

    /// <summary>Gets a value indicating whether the procedure is a <c>Function</c> (<see langword="true"/>) or a <c>Sub</c>.</summary>
    public bool IsFunction { get; }

    /// <summary>Gets the number of declared parameters; a <c>ParamArray</c> parameter counts as one.</summary>
    public int ParameterCount { get; }

    /// <summary>
    /// Gets a value indicating whether the name is one that the host runs on its own: <c>Auto_Open</c>,
    /// <c>Auto_Close</c>, <c>Auto_Exec</c>, <c>AutoExec</c>, <c>OnSlideShowPageChange</c> or
    /// <c>OnSlideShowTerminate</c>, compared case-insensitively (FR-VBA-161).
    /// </summary>
    public bool IsAutoRun { get; }

    /// <summary>Gets the 1-based line of the module source on which the declaration starts.</summary>
    public int Line { get; }
}
