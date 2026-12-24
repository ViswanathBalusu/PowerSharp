// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet.Functions;

/// <summary>What the plan of spec 16 section 6.11.9 says about an unsupported function.</summary>
internal enum UnsupportedPlan : byte
{
    /// <summary>"P3 candidate": the function may be supported in a later phase (<c>INDIRECT</c>, <c>OFFSET</c>).</summary>
    P3Candidate = 0,

    /// <summary>"Never": the function needs network access, native code, inter-process access or another capability that formulas must not have (FR-CHM-903).</summary>
    Never,

    /// <summary>"Not planned": the function is outside the chart-workbook subset by design.</summary>
    NotPlanned,

    /// <summary>"Only by an owner decision": every other function.</summary>
    OwnerDecision,
}

/// <summary>Why a function is unsupported and what is planned for it (spec 16 section 6.11.9).</summary>
/// <param name="Reason">The reason, as the table of section 6.11.9 states it.</param>
/// <param name="Plan">The plan.</param>
internal readonly record struct UnsupportedReason(string Reason, UnsupportedPlan Plan);

/// <summary>
/// The functions outside the supported set (spec 16 section 6.11.9, FR-CHM-313 and FR-CHM-903): the entries that the section names with their reason
/// and plan, and the handling of a call to any function that is not in <see cref="FunctionTable"/>. Nothing here evaluates such a function, so no
/// formula can read a file, reach the network, start a process or load code. The call is <c>#NAME?</c>, <see cref="FunctionContext"/> keeps the
/// cell's cached value when it has one, and the function is recorded for the recalculation result and reported with PS1610 once per function name
/// and workbook (<see cref="UnsupportedFunctionLog"/>).
/// </summary>
internal static class UnsupportedFunctions
{
    private const string VolatileReason = "Volatile. Builds references at run time.";
    private const string NetworkReason = "Network access.";
    private const string NativeCodeReason = "Loads and calls native code.";
    private const string CubeReason = "Connections to OLAP data sources.";
    private const string HostInformationReason = "Returns information about the host environment and the file.";
    private const string UserDefinedReason = "User-defined functions.";
    private const string AddInReason = "VBA, XLL and automation add-in functions run code.";
    private const string OtherReason = "Outside the chart-workbook subset.";

    private static readonly Dictionary<string, UnsupportedReason> s_named = BuildNamed();

    /// <summary>Gets the reason for the unsupported function that a call names, and the plan.</summary>
    /// <param name="call">The call. A call with a <c>[n]!</c> workbook prefix is a function of another workbook, which is a VBA, XLL or add-in function.</param>
    /// <returns>The entry of section 6.11.9 for the function, or its last row, "every other function".</returns>
    /// <exception cref="ArgumentNullException"><paramref name="call"/> is <see langword="null"/>.</exception>
    internal static UnsupportedReason Classify(FormulaFunctionCallExpression call)
    {
        ArgumentNullException.ThrowIfNull(call);
        return call.Workbook is not null ? new UnsupportedReason(AddInReason, UnsupportedPlan.Never) : Classify(call.Name);
    }

    /// <summary>Gets the reason for an unsupported function and the plan.</summary>
    /// <param name="name">The function name without a future-function prefix, in any case.</param>
    /// <returns>The entry of section 6.11.9 for the function, or its last row, "every other function", for a name that the section does not list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    internal static UnsupportedReason Classify(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return s_named.TryGetValue(name, out UnsupportedReason reason) ? reason : new UnsupportedReason(OtherReason, UnsupportedPlan.OwnerDecision);
    }

    /// <summary>
    /// Handles a call to a function that cannot be evaluated: records it in the workbook's <see cref="UnsupportedFunctionLog"/>, which reports PS1610
    /// the first time the function is met in the workbook, and notes in <paramref name="context"/> that the cell keeps its cached value.
    /// </summary>
    /// <param name="context">The environment of the formula cell.</param>
    /// <param name="call">The call.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="call"/> is <see langword="null"/>.</exception>
    internal static void Handle(FunctionContext context, FormulaFunctionCallExpression call)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(call);
        context.MarkUnsupportedMet();
        string name = call.Workbook is null ? call.Name : "[" + (call.Workbook.WorkbookIndex ?? 0).ToString(CultureInfo.InvariantCulture) + "]!" + call.Name;
        context.Unsupported.Record(name, Classify(call), context);
    }

    private static Dictionary<string, UnsupportedReason> BuildNamed()
    {
        var table = new Dictionary<string, UnsupportedReason>(StringComparer.OrdinalIgnoreCase);
        Add(table, VolatileReason, UnsupportedPlan.P3Candidate, "INDIRECT", "OFFSET");
        Add(table, NetworkReason, UnsupportedPlan.Never, "WEBSERVICE", "FILTERXML", "IMAGE", "STOCKHISTORY", "TRANSLATE", "DETECTLANGUAGE");
        Add(table, NativeCodeReason, UnsupportedPlan.Never, "CALL", "REGISTER.ID");
        Add(table, "Real-time data servers.", UnsupportedPlan.Never, "RTD");
        Add(
            table,
            CubeReason,
            UnsupportedPlan.Never,
            "CUBEKPIMEMBER",
            "CUBEMEMBER",
            "CUBEMEMBERPROPERTY",
            "CUBERANKEDMEMBER",
            "CUBESET",
            "CUBESETCOUNT",
            "CUBEVALUE");
        Add(table, "Runs Python in a cloud service.", UnsupportedPlan.Never, "PY");
        Add(table, HostInformationReason, UnsupportedPlan.NotPlanned, "INFO", "CELL");
        Add(table, UserDefinedReason, UnsupportedPlan.NotPlanned, "LAMBDA", "MAP", "REDUCE", "SCAN", "BYROW", "BYCOL", "MAKEARRAY", "ISOMITTED");
        return table;
    }

    private static void Add(Dictionary<string, UnsupportedReason> table, string reason, UnsupportedPlan plan, params string[] names)
    {
        var entry = new UnsupportedReason(reason, plan);
        foreach (string name in names)
        {
            table.Add(name, entry);
        }
    }
}

/// <summary>
/// The record of the unsupported functions of one workbook (spec 16 sections 6.11.9 and 6.12.4, FR-CHM-313): the recalculation creates one per
/// workbook and shares it between the cells it evaluates. <see cref="Record"/> reports PS1610 the first time a function name is met in the workbook,
/// whatever the letter case and the future-function prefix, and keeps the names met since <see cref="BeginRun"/> for the
/// <c>RecalculationResult</c>.
/// </summary>
internal sealed class UnsupportedFunctionLog
{
    private readonly DiagnosticsReporter? _diagnostics;
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _met = new(StringComparer.Ordinal);

    /// <summary>Initializes the record of a workbook.</summary>
    /// <param name="diagnostics">Receives PS1610, or <see langword="null"/> to report nothing.</param>
    internal UnsupportedFunctionLog(DiagnosticsReporter? diagnostics)
    {
        _diagnostics = diagnostics;
    }

    /// <summary>Gets the names of the unsupported functions met since <see cref="BeginRun"/>, in upper case and in ordinal order, each once.</summary>
    internal IReadOnlyList<string> Met => [.. _met];

    /// <summary>Starts a recalculation: forgets the functions met so far for <see cref="Met"/>. The functions already reported stay reported.</summary>
    internal void BeginRun()
    {
        _met.Clear();
    }

    /// <summary>Records a call to an unsupported function.</summary>
    /// <param name="function">The function name as written, without a future-function prefix; <c>[n]!Name</c> for a function of another workbook.</param>
    /// <param name="reason">Why the function is unsupported.</param>
    /// <param name="context">The environment of the formula cell, whose place the report gives, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when PS1610 was raised now: the function had not been met in the workbook before.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <see langword="null"/>.</exception>
    internal bool Record(string function, UnsupportedReason reason, FunctionContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(function);
        string name = function.ToUpperInvariant();
        _met.Add(name);
        if (!_reported.Add(name))
        {
            return false;
        }

        _diagnostics?.Report(
            SpreadsheetDiagnostics.UnsupportedFunction,
            context?.Locate(),
            [
                new KeyValuePair<string, string>("function", MessageText.Sanitize(name)),
                new KeyValuePair<string, string>("reason", reason.Reason),
            ],
            deduplicationKey: "function:" + name);
        return true;
    }
}
