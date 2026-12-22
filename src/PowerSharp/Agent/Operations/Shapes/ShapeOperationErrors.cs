// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>
/// One problem of a shape operation (spec 09 section 12.4, FR-SHP-402): a code of <c>PSA0901</c> to <c>PSA0918</c>, a message, the values that
/// would have been accepted, the value that was found and a hint that says how to fix the request.
/// </summary>
/// <param name="Code">The code.</param>
/// <param name="Message">The message: the text of the catalog entry and a sentence about this request; request text is sanitized and truncated (FR-DIA-007).</param>
/// <param name="Expected">What was expected, as the <c>expected</c> field of an operation error; empty when nothing more specific applies.</param>
/// <param name="Found">What was found, or <see langword="null"/>.</param>
/// <param name="Hint">How to fix the request, written for a model to act on; never empty.</param>
/// <param name="IsWarning">Whether the problem is a warning that lets the operation succeed (<c>PSA0907</c>, <c>PSA0911</c>, <c>PSA0912</c>, <c>PSA0918</c>) rather than an error.</param>
internal sealed record ShapeProblem(string Code, string Message, IReadOnlyList<string> Expected, string? Found, string Hint, bool IsWarning);

/// <summary>The range of one adjustment of a preset geometry, for the hint of <c>PSA0902</c>.</summary>
/// <param name="Name">The adjustment name, such as <c>adj</c> or <c>adj1</c>.</param>
/// <param name="Default">The default value.</param>
/// <param name="Minimum">The smallest accepted value.</param>
/// <param name="Maximum">The largest accepted value.</param>
internal readonly record struct AdjustmentRange(string Name, long Default, long Minimum, long Maximum);

/// <summary>
/// The error catalog of the shape operations (spec 09 section 12.4, FR-SHP-402, FR-AIX-091): the codes <c>PSA0901</c> to <c>PSA0918</c>, with one
/// builder for each that makes the message, the <c>expected</c> and <c>found</c> values and the hint from the facts the operation knows.
/// </summary>
/// <remarks>
/// <para>
/// The message starts with the text of the catalog entry (<c>eng/diagnostics/registry.json</c>, read through the embedded catalog) and adds a
/// sentence about the request, so the catalog and the messages cannot drift apart. The hint is specific to the request (the nearest preset
/// tokens, the number of connection sites, the supported locks) and every builder returns one; <see cref="PsaCodes.DefaultHint"/> is the
/// general remediation text that the catalog page <c>docs/agents/codes/PSA09xx.md</c> repeats.
/// </para>
/// <para>
/// An operation validator makes the problem with a builder and reports it with
/// <see cref="Report(ValidationContext, string, ShapeProblem, string?)"/>, with the pointer of the member that is wrong. The four warnings
/// (<see cref="ShapeProblem.IsWarning"/>) do not reject the operation: they land in <see cref="OperationResult.Diagnostics"/>. A warning that is
/// only known while the operation is applied goes through <see cref="Report(ApplyContext, string, ShapeProblem, string?)"/>.
/// </para>
/// <para>All members are safe to use from any thread, and independent of the current culture.</para>
/// </remarks>
internal static class ShapeOperationErrors
{
    /// <summary>The code of an unknown preset geometry name.</summary>
    public const string UnknownPresetCode = "PSA0901";

    /// <summary>The code of an unknown adjustment name or a value outside the preset's range.</summary>
    public const string UnknownAdjustmentCode = "PSA0902";

    /// <summary>The code of a parent that cannot contain shapes.</summary>
    public const string ParentCannotHoldShapesCode = "PSA0903";

    /// <summary>The code of a grouping with fewer than two shapes or shapes of different parents.</summary>
    public const string GroupingNeedsTwoCode = "PSA0904";

    /// <summary>The code of a shape that is locked against the change.</summary>
    public const string ShapeLockedCode = "PSA0905";

    /// <summary>The code of placeholders in a group.</summary>
    public const string PlaceholdersCannotBeGroupedCode = "PSA0906";

    /// <summary>The code of the warning that ungrouping dropped group-level formatting or animations.</summary>
    public const string UngroupDroppedFormattingCode = "PSA0907";

    /// <summary>The code of a shape kind without rotation or flips.</summary>
    public const string KindWithoutRotationCode = "PSA0908";

    /// <summary>The code of invalid custom geometry.</summary>
    public const string InvalidCustomGeometryCode = "PSA0909";

    /// <summary>The code of a connection site index out of range.</summary>
    public const string SiteOutOfRangeCode = "PSA0910";

    /// <summary>The code of the warning for a decorative shape that has alternative text.</summary>
    public const string DecorativeWithAltTextCode = "PSA0911";

    /// <summary>The code of the warning for a shape name that another shape of the slide has.</summary>
    public const string DuplicateShapeNameCode = "PSA0912";

    /// <summary>The code of a lock that does not apply to the shape kind.</summary>
    public const string LockNotApplicableCode = "PSA0913";

    /// <summary>The code of too few shapes for an arrangement.</summary>
    public const string TooFewShapesCode = "PSA0914";

    /// <summary>The code of targets with different parents, trees or presentations.</summary>
    public const string DifferentParentsCode = "PSA0915";

    /// <summary>The code of an SVG path data error.</summary>
    public const string SvgPathErrorCode = "PSA0916";

    /// <summary>The code of a coordinate out of range.</summary>
    public const string CoordinateOutOfRangeCode = "PSA0917";

    /// <summary>The code of the warning that smart routing fell back to standard routing.</summary>
    public const string SmartRoutingFellBackCode = "PSA0918";

    /// <summary>The most preset tokens that the hint of <see cref="UnknownPresetCode"/> lists.</summary>
    public const int MaxSuggestedPresets = 5;

    private const int MaxListed = 8;

    private static readonly string[] s_codes =
    [
        UnknownPresetCode, UnknownAdjustmentCode, ParentCannotHoldShapesCode, GroupingNeedsTwoCode, ShapeLockedCode,
        PlaceholdersCannotBeGroupedCode, UngroupDroppedFormattingCode, KindWithoutRotationCode, InvalidCustomGeometryCode, SiteOutOfRangeCode,
        DecorativeWithAltTextCode, DuplicateShapeNameCode, LockNotApplicableCode, TooFewShapesCode, DifferentParentsCode,
        SvgPathErrorCode, CoordinateOutOfRangeCode, SmartRoutingFellBackCode,
    ];

    /// <summary>Gets the codes of the catalog, <c>PSA0901</c> to <c>PSA0918</c>, in order.</summary>
    public static IReadOnlyList<string> Codes => s_codes;

    /// <summary>Returns whether a code of the catalog is a warning that lets the operation succeed.</summary>
    /// <param name="code">The code.</param>
    /// <returns><see langword="true"/> for <c>PSA0907</c>, <c>PSA0911</c>, <c>PSA0912</c> and <c>PSA0918</c>.</returns>
    public static bool IsWarningCode(string code)
    {
        return code is UngroupDroppedFormattingCode or DecorativeWithAltTextCode or DuplicateShapeNameCode or SmartRoutingFellBackCode;
    }

    /// <summary>
    /// Reports a problem of the catalog on the validation context of the operation: an error rejects the operation, a warning lands in the
    /// diagnostics of its result (<see cref="ValidationContext.ReportWarning"/>).
    /// </summary>
    /// <param name="context">The validation context.</param>
    /// <param name="relativePointer">The pointer of the member that is wrong, relative to the operation, such as <c>/preset</c>.</param>
    /// <param name="problem">The problem made by one of the builders.</param>
    /// <param name="target">The canonical text of the target ref the problem is about, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when an error was reported; <see langword="false"/> when a warning was reported, which lets the operation go on.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="relativePointer"/> or <paramref name="problem"/> is <see langword="null"/>.</exception>
    public static bool Report(ValidationContext context, string relativePointer, ShapeProblem problem, string? target = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(relativePointer);
        ArgumentNullException.ThrowIfNull(problem);
        if (problem.IsWarning)
        {
            context.ReportWarning(problem.Code, relativePointer, problem.Message, target, problem.Expected, problem.Found, problem.Hint);
            return false;
        }

        context.Report(problem.Code, relativePointer, problem.Message, target, problem.Expected, problem.Found, problem.Hint);
        return true;
    }

    /// <summary>Reports a warning of the catalog that is only known while the operation is applied (<c>PSA0907</c>, <c>PSA0918</c>).</summary>
    /// <param name="context">The context of the applier.</param>
    /// <param name="relativePointer">The pointer of the member it is about, relative to the operation, such as <c>/target</c>.</param>
    /// <param name="problem">The warning made by one of the builders.</param>
    /// <param name="target">The canonical text of the target ref the warning is about, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="relativePointer"/> or <paramref name="problem"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="problem"/> is an error, which the validator must report.</exception>
    public static void Report(ApplyContext context, string relativePointer, ShapeProblem problem, string? target = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(relativePointer);
        ArgumentNullException.ThrowIfNull(problem);
        if (!problem.IsWarning)
        {
            throw new ArgumentException("The problem " + problem.Code + " is an error; an applier can only report warnings, and the validator must report this one.", nameof(problem));
        }

        context.ReportWarning(problem.Code, relativePointer, problem.Message, target, problem.Expected, problem.Found, problem.Hint);
    }

    /// <summary><c>PSA0901</c>: the preset geometry name is not an <c>ST_ShapeType</c> token.</summary>
    /// <param name="found">The name in the request.</param>
    /// <param name="nearest">The nearest preset tokens with their display names, closest first; the first five are used.</param>
    /// <returns>The problem.</returns>
    public static ShapeProblem UnknownPreset(string found, IReadOnlyList<(string Token, string DisplayName)> nearest)
    {
        ArgumentNullException.ThrowIfNull(nearest);
        var tokens = new List<string>();
        var listing = new StringBuilder();
        for (int i = 0; i < nearest.Count && i < MaxSuggestedPresets; i++)
        {
            tokens.Add(nearest[i].Token);
            _ = listing.Append(i == 0 ? string.Empty : ", ").Append(nearest[i].Token).Append(" (").Append(nearest[i].DisplayName).Append(')');
        }

        string hint = tokens.Count == 0
            ? "Use an ST_ShapeType token written exactly, such as rect, roundRect, ellipse or rightArrow."
            : "Did you mean one of: " + listing + "? Tokens are case-sensitive.";
        return Make(UnknownPresetCode, "The preset '" + MessageText.Sanitize(found) + "' is not an ST_ShapeType token.", tokens, MessageText.Sanitize(found), hint);
    }

    /// <summary><c>PSA0902</c>: the adjustment name is not one of the preset's adjustments.</summary>
    /// <param name="name">The name in the request.</param>
    /// <param name="preset">The preset token.</param>
    /// <param name="adjustments">The adjustments of the preset.</param>
    /// <returns>The problem.</returns>
    public static ShapeProblem UnknownAdjustment(string name, string preset, IReadOnlyList<AdjustmentRange> adjustments)
    {
        ArgumentNullException.ThrowIfNull(adjustments);
        var names = new List<string>();
        foreach (AdjustmentRange adjustment in adjustments)
        {
            names.Add(adjustment.Name);
        }

        string detail = "The preset '" + MessageText.Sanitize(preset) + "' has no adjustment '" + MessageText.Sanitize(name) + "'.";
        string hint = adjustments.Count == 0
            ? "The preset '" + MessageText.Sanitize(preset) + "' has no adjustments; leave adjustments out."
            : "Use one of these adjustments: " + Describe(adjustments) + ".";
        return Make(UnknownAdjustmentCode, detail, names, MessageText.Sanitize(name), hint);
    }

    /// <summary><c>PSA0902</c>: the adjustment value is outside the range of the preset.</summary>
    /// <param name="range">The adjustment with its range.</param>
    /// <param name="value">The value in the request.</param>
    /// <param name="preset">The preset token.</param>
    /// <returns>The problem.</returns>
    public static ShapeProblem AdjustmentOutOfRange(AdjustmentRange range, long value, string preset)
    {
        string allowed = Number(range.Minimum) + " to " + Number(range.Maximum);
        return Make(
            UnknownAdjustmentCode,
            "The adjustment '" + MessageText.Sanitize(range.Name) + "' of the preset '" + MessageText.Sanitize(preset) + "' is " + Number(value) + ", outside " + allowed + ".",
            [allowed],
            Number(value),
            "Use a value from " + allowed + " (the default is " + Number(range.Default) + "), or leave the adjustment out to keep the default.");
    }

    /// <summary><c>PSA0903</c>: the parent cannot contain shapes.</summary>
    /// <param name="parentKind">The kind of the parent, such as <c>table</c>.</param>
    /// <param name="validKinds">The kinds that can contain shapes for this operation, such as <c>slide</c>, <c>layout</c>, <c>master</c>, <c>notes</c>, <c>group</c>.</param>
    /// <returns>The problem.</returns>
    public static ShapeProblem ParentCannotHoldShapes(string parentKind, IReadOnlyList<string> validKinds)
    {
        ArgumentNullException.ThrowIfNull(validKinds);
        return Make(
            ParentCannotHoldShapesCode,
            "A parent of kind '" + MessageText.Sanitize(parentKind) + "' cannot contain shapes.",
            validKinds,
            MessageText.Sanitize(parentKind),
            "Use a parent of one of these kinds: " + Join(validKinds) + ".");
    }

    /// <summary><c>PSA0904</c>: grouping needs two or more shapes with the same parent.</summary>
    /// <param name="targets">Each target with its parent, as canonical ref text.</param>
    /// <returns>The problem.</returns>
    public static ShapeProblem GroupingNeedsTwo(IReadOnlyList<(string Target, string Parent)> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);
        string detail = targets.Count < 2
            ? "Grouping needs two or more shapes; the request has " + Number(targets.Count) + "."
            : "The shapes to group do not have the same parent.";
        string hint = targets.Count < 2
            ? "List at least two shapes of one parent in targets."
            : "Group only shapes of one parent. Parents: " + Pairs(targets) + ".";
        return Make(GroupingNeedsTwoCode, detail, ["two or more targets with the same parent"], Number(targets.Count) + " targets", hint);
    }

    /// <summary><c>PSA0905</c>: the shape is locked against the change.</summary>
    /// <param name="lockName">The lock, such as <c>move</c>, <c>rotate</c> or <c>grouping</c>.</param>
    /// <param name="target">The canonical text of the shape ref.</param>
    /// <returns>The problem.</returns>
    public static ShapeProblem ShapeLocked(string lockName, string target)
    {
        string name = MessageText.Sanitize(lockName);
        return Make(
            ShapeLockedCode,
            "The shape " + MessageText.Sanitize(target) + " has the lock '" + name + "', which forbids this change.",
            ["overrideLocks: true"],
            name,
            "Repeat the operation with overrideLocks: true if the change is intended, or clear the lock first with setLocks ('" + name + "': false).");
    }

    /// <summary><c>PSA0906</c>: placeholders cannot be grouped.</summary>
    /// <param name="placeholderTargets">The canonical ref text of each placeholder in the targets.</param>
    /// <returns>The problem.</returns>
    public static ShapeProblem PlaceholdersCannotBeGrouped(IReadOnlyList<string> placeholderTargets)
    {
        ArgumentNullException.ThrowIfNull(placeholderTargets);
        return Make(
            PlaceholdersCannotBeGroupedCode,
            "The targets include placeholders: " + Join(placeholderTargets) + ".",
            [],
            Join(placeholderTargets),
            "Remove these placeholders from targets, or turn them into ordinary shapes before grouping.");
    }

    /// <summary><c>PSA0907</c> (warning): ungrouping dropped group-level formatting or animations.</summary>
    /// <param name="dropped">What was dropped, such as <c>fill</c>, <c>shadow</c> or <c>animation</c>.</param>
    /// <returns>The warning.</returns>
    public static ShapeProblem UngroupDropped(IReadOnlyList<string> dropped)
    {
        ArgumentNullException.ThrowIfNull(dropped);
        return new ShapeProblem(
            UngroupDroppedFormattingCode,
            PsaCodes.Format(UngroupDroppedFormattingCode, "Ungrouping dropped: " + Join(dropped) + "."),
            [],
            Join(dropped),
            "Apply the dropped formatting to the child shapes again if it is still wanted.",
            IsWarning: true);
    }

    /// <summary><c>PSA0908</c>: the shape kind does not support rotation or flips.</summary>
    /// <param name="kind">The kind of the shape, such as <c>table</c>.</param>
    /// <param name="flip">Whether the operation flips (otherwise it rotates).</param>
    /// <param name="kindsWithRotation">The kinds that do support it.</param>
    /// <returns>The problem.</returns>
    public static ShapeProblem KindWithoutRotation(string kind, bool flip, IReadOnlyList<string> kindsWithRotation)
    {
        ArgumentNullException.ThrowIfNull(kindsWithRotation);
        return Make(
            KindWithoutRotationCode,
            "A shape of kind '" + MessageText.Sanitize(kind) + "' cannot be " + (flip ? "flipped" : "rotated") + ".",
            kindsWithRotation,
            MessageText.Sanitize(kind),
            "Only shapes of these kinds can be " + (flip ? "flipped" : "rotated") + ": " + Join(kindsWithRotation) + ".");
    }

    /// <summary><c>PSA0909</c>: invalid custom geometry.</summary>
    /// <param name="pathIndex">The zero-based index of the path.</param>
    /// <param name="commandIndex">The zero-based index of the command in the path, or <see langword="null"/> when the path as a whole is wrong.</param>
    /// <param name="reason">What is wrong, for example <c>a path must start with M</c>.</param>
    /// <returns>The problem.</returns>
    public static ShapeProblem InvalidCustomGeometry(int pathIndex, int? commandIndex, string reason)
    {
        string where = "path " + Number(pathIndex) + (commandIndex is { } command ? ", command " + Number(command) : string.Empty);
        return Make(
            InvalidCustomGeometryCode,
            "The custom geometry is invalid at " + where + ": " + MessageText.Sanitize(reason) + ".",
            [],
            where,
            "Fix " + where + ": " + MessageText.Sanitize(reason) + ". Commands are [\"M\", x, y], [\"L\", x, y], [\"A\", wR, hR, startDeg, swingDeg], [\"Q\", x1, y1, x, y], [\"C\", x1, y1, x2, y2, x, y] and [\"Z\"].");
    }

    /// <summary><c>PSA0910</c>: the connection site index is out of range.</summary>
    /// <param name="site">The index in the request.</param>
    /// <param name="siteCount">The number of connection sites of the target shape.</param>
    /// <returns>The problem.</returns>
    public static ShapeProblem SiteOutOfRange(long site, int siteCount)
    {
        string range = siteCount <= 0 ? "none: the shape has no connection sites" : "0 to " + Number(siteCount - 1);
        return Make(
            SiteOutOfRangeCode,
            "The connection site " + Number(site) + " does not exist; the shape has " + Number(siteCount) + " sites.",
            [range],
            Number(site),
            siteCount <= 0
                ? "Connect to a shape that has connection sites, or give a point instead of a shape."
                : "Use a site from 0 to " + Number(siteCount - 1) + ", or \"auto\" to let PowerSharp pick the nearest site.");
    }

    /// <summary><c>PSA0911</c> (warning): a decorative shape was given alternative text.</summary>
    /// <returns>The warning.</returns>
    public static ShapeProblem DecorativeWithAltText()
    {
        return new ShapeProblem(
            DecorativeWithAltTextCode,
            PsaCodes.Format(DecorativeWithAltTextCode, "Decorative shapes are hidden from assistive technology, so the alternative text will not be read."),
            [],
            null,
            "Call setDecorative with false if the shape carries meaning, or remove the alternative text.",
            IsWarning: true);
    }

    /// <summary><c>PSA0912</c> (warning): another shape of the slide has the same name.</summary>
    /// <param name="name">The name.</param>
    /// <param name="suggestion">A unique name, such as the name with a number added.</param>
    /// <returns>The warning.</returns>
    public static ShapeProblem DuplicateShapeName(string name, string suggestion)
    {
        return new ShapeProblem(
            DuplicateShapeNameCode,
            PsaCodes.Format(DuplicateShapeNameCode, "Another shape on the slide is already named '" + MessageText.Sanitize(name) + "'."),
            [MessageText.Sanitize(suggestion)],
            MessageText.Sanitize(name),
            "Use a unique name such as '" + MessageText.Sanitize(suggestion) + "' with setShapeName, or refer to the shape by ref.",
            IsWarning: true);
    }

    /// <summary><c>PSA0913</c>: the lock does not apply to the shape kind.</summary>
    /// <param name="lockName">The lock in the request.</param>
    /// <param name="kind">The kind of the shape.</param>
    /// <param name="supported">The locks that the kind supports.</param>
    /// <returns>The problem.</returns>
    public static ShapeProblem LockNotApplicable(string lockName, string kind, IReadOnlyList<string> supported)
    {
        ArgumentNullException.ThrowIfNull(supported);
        return Make(
            LockNotApplicableCode,
            "The lock '" + MessageText.Sanitize(lockName) + "' does not apply to a shape of kind '" + MessageText.Sanitize(kind) + "'.",
            supported,
            MessageText.Sanitize(lockName),
            "This kind supports these locks: " + Join(supported) + ".");
    }

    /// <summary><c>PSA0914</c>: too few shapes for the arrangement.</summary>
    /// <param name="found">The number of targets.</param>
    /// <param name="minimum">The smallest number the arrangement needs.</param>
    /// <param name="arrangement">The operation, such as <c>distributeShapes</c>.</param>
    /// <returns>The problem.</returns>
    public static ShapeProblem TooFewShapes(int found, int minimum, string arrangement)
    {
        return Make(
            TooFewShapesCode,
            "'" + MessageText.Sanitize(arrangement) + "' needs at least " + Number(minimum) + " shapes; the request has " + Number(found) + ".",
            ["at least " + Number(minimum) + " targets"],
            Number(found),
            "Add targets until there are " + Number(minimum) + " or more, or give spacing so that fewer shapes are enough.");
    }

    /// <summary><c>PSA0915</c>: the targets have different parents, trees or presentations.</summary>
    /// <param name="targets">Each target with its parent, as canonical ref text.</param>
    /// <returns>The problem.</returns>
    public static ShapeProblem DifferentParents(IReadOnlyList<(string Target, string Parent)> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);
        return Make(
            DifferentParentsCode,
            "The targets do not all belong to one parent in one presentation.",
            ["targets with one parent"],
            null,
            "Choose targets with one parent, or run the operation once for each parent. Parents: " + Pairs(targets) + ".");
    }

    /// <summary><c>PSA0916</c>: SVG path data error.</summary>
    /// <param name="offset">The zero-based character offset of the problem in the path text.</param>
    /// <param name="expected">The token that was expected there, such as <c>a number</c> or <c>a command letter</c>.</param>
    /// <returns>The problem.</returns>
    public static ShapeProblem SvgPathError(int offset, string expected)
    {
        return Make(
            SvgPathErrorCode,
            "The SVG path data is invalid at character " + Number(offset) + ": expected " + MessageText.Sanitize(expected) + ".",
            [MessageText.Sanitize(expected)],
            "character " + Number(offset),
            "Fix the path text at character offset " + Number(offset) + " (zero-based); expected " + MessageText.Sanitize(expected) + ". The grammar is the SVG path d attribute: M, L, H, V, C, S, Q, T, A, Z.");
    }

    /// <summary><c>PSA0917</c>: a coordinate is out of range.</summary>
    /// <param name="emu">The coordinate in EMU.</param>
    /// <returns>The problem.</returns>
    public static ShapeProblem CoordinateOutOfRange(long emu)
    {
        string range = Number(Length.MinCoordinate.Emu) + " to " + Number(Length.MaxCoordinate.Emu) + " EMU";
        return Make(
            CoordinateOutOfRangeCode,
            "The coordinate " + Number(emu) + " EMU is outside " + range + ".",
            [range],
            Number(emu) + " EMU",
            "Use a coordinate from " + range + "; a shape on a slide is within a few million EMU (914400 EMU are one inch).");
    }

    /// <summary><c>PSA0918</c> (warning): smart routing fell back to standard routing.</summary>
    /// <param name="reason">The blocking reason, such as <c>no free route between the shapes</c>.</param>
    /// <returns>The warning.</returns>
    public static ShapeProblem SmartRoutingFellBack(string reason)
    {
        return new ShapeProblem(
            SmartRoutingFellBackCode,
            PsaCodes.Format(SmartRoutingFellBackCode, "Reason: " + MessageText.Sanitize(reason) + "."),
            [],
            MessageText.Sanitize(reason),
            "Remove the blocking reason, or set routing to straight, elbow or curved to avoid the warning.",
            IsWarning: true);
    }

    private static ShapeProblem Make(string code, string detail, IReadOnlyList<string> expected, string? found, string hint)
    {
        return new ShapeProblem(code, PsaCodes.Format(code, detail), expected, found, hint, IsWarning: false);
    }

    private static string Number(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string Join(IReadOnlyList<string> names)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < names.Count && i < MaxListed; i++)
        {
            _ = builder.Append(i == 0 ? string.Empty : ", ").Append(MessageText.Sanitize(names[i]));
        }

        if (names.Count > MaxListed)
        {
            _ = builder.Append(", and ").Append(Number(names.Count - MaxListed)).Append(" more");
        }

        return builder.ToString();
    }

    private static string Pairs(IReadOnlyList<(string Target, string Parent)> targets)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < targets.Count && i < MaxListed; i++)
        {
            _ = builder.Append(i == 0 ? string.Empty : ", ").Append(MessageText.Sanitize(targets[i].Target)).Append(" in ").Append(MessageText.Sanitize(targets[i].Parent));
        }

        if (targets.Count > MaxListed)
        {
            _ = builder.Append(", and ").Append(Number(targets.Count - MaxListed)).Append(" more");
        }

        return builder.ToString();
    }

    private static string Describe(IReadOnlyList<AdjustmentRange> adjustments)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < adjustments.Count && i < MaxListed; i++)
        {
            AdjustmentRange a = adjustments[i];
            _ = builder.Append(i == 0 ? string.Empty : "; ").Append(MessageText.Sanitize(a.Name)).Append(" (default ").Append(Number(a.Default))
                .Append(", from ").Append(Number(a.Minimum)).Append(" to ").Append(Number(a.Maximum)).Append(')');
        }

        return builder.ToString();
    }
}
