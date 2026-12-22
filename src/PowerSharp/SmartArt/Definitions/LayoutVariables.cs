// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>
/// The layout variables of a <c>dgm:varLst</c> (FR-SMA-074, SR-SMA-061). A member is <see langword="null"/> when the variable is
/// not declared; a declared element without <c>val</c> has the schema default.
/// </summary>
/// <param name="OrgChart">The <c>orgChart</c> variable.</param>
/// <param name="ChildMax">The <c>chMax</c> variable; -1 means unlimited.</param>
/// <param name="ChildPreferred">The <c>chPref</c> variable; -1 means unlimited.</param>
/// <param name="BulletEnabled">The <c>bulletEnabled</c> variable.</param>
/// <param name="Direction">The <c>dir</c> variable.</param>
/// <param name="HierarchyBranch">The <c>hierBranch</c> variable.</param>
/// <param name="AnimateOne">The <c>animOne</c> variable.</param>
/// <param name="AnimateLevel">The <c>animLvl</c> variable.</param>
/// <param name="ResizeHandles">The <c>resizeHandles</c> variable.</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record LayoutVariables(
    bool? OrgChart = null,
    int? ChildMax = null,
    int? ChildPreferred = null,
    bool? BulletEnabled = null,
    LayoutDirection? Direction = null,
    OrgChartBranchStyle? HierarchyBranch = null,
    AnimateOne? AnimateOne = null,
    AnimateLevel? AnimateLevel = null,
    ResizeHandles? ResizeHandles = null);

/// <summary>The variables that a layout node declares (<c>dgm:varLst</c>).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class VariableListElement : LayoutElement
{
    internal VariableListElement()
    {
    }

    /// <summary>Gets the declared variables.</summary>
    public LayoutVariables Variables { get; internal init; } = new();
}
