// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace PowerSharp.SmartArt;

/// <summary>
/// The token tables of the enumerations of the diagram definitions (ECMA-376 Part 1 section 21.4) and the XSD value forms
/// the definitions use. Tokens are case-sensitive; each table is indexed by the value of the member, and its length is the value
/// of <c>Unknown</c>.
/// </summary>
internal static class DiagramTokens
{
    private static readonly string[] s_algorithmType = ["composite", "conn", "cycle", "hierChild", "hierRoot", "pyra", "lin", "sp", "tx", "snake"];
    private static readonly string[] s_childOrder = ["b", "t"];
    private static readonly string[] s_outputShapeType = ["none", "conn"];
    private static readonly string[] s_parameterId = ["horzAlign", "vertAlign", "chDir", "chAlign", "secChAlign", "linDir", "secLinDir", "stElem", "bendPt", "connRout", "begSty", "endSty", "dim", "rotPath", "ctrShpMap", "nodeHorzAlign", "nodeVertAlign", "fallback", "txDir", "pyraAcctPos", "pyraAcctTxMar", "txBlDir", "txAnchorHorz", "txAnchorVert", "txAnchorHorzCh", "txAnchorVertCh", "parTxLTRAlign", "parTxRTLAlign", "shpTxLTRAlignCh", "shpTxRTLAlignCh", "autoTxRot", "grDir", "flowDir", "contDir", "bkpt", "off", "hierAlign", "bkPtFixedVal", "stBulletLvl", "stAng", "spanAng", "ar", "lnSpPar", "lnSpAfParP", "lnSpCh", "lnSpAfChP", "rtShortDist", "alignTx", "pyraLvlNode", "pyraAcctBkgdNode", "pyraAcctTxNode", "srcNode", "dstNode", "begPts", "endPts"];
    private static readonly string[] s_constraintType = ["none", "alignOff", "begMarg", "bendDist", "begPad", "b", "bMarg", "bOff", "ctrX", "ctrXOff", "ctrY", "ctrYOff", "connDist", "diam", "endMarg", "endPad", "h", "hArH", "hOff", "l", "lMarg", "lOff", "r", "rMarg", "rOff", "primFontSz", "pyraAcctRatio", "secFontSz", "sibSp", "secSibSp", "sp", "stemThick", "t", "tMarg", "tOff", "userA", "userB", "userC", "userD", "userE", "userF", "userG", "userH", "userI", "userJ", "userK", "userL", "userM", "userN", "userO", "userP", "userQ", "userR", "userS", "userT", "userU", "userV", "userW", "userX", "userY", "userZ", "w", "wArH", "wOff"];
    private static readonly string[] s_constraintRelationship = ["self", "ch", "des"];
    private static readonly string[] s_boolOperator = ["none", "equ", "gte", "lte"];
    private static readonly string[] s_axisType = ["self", "ch", "des", "desOrSelf", "par", "ancst", "ancstOrSelf", "followSib", "precedSib", "follow", "preced", "root", "none"];
    private static readonly string[] s_elementTypeFilter = ["all", "doc", "node", "norm", "nonNorm", "asst", "nonAsst", "parTrans", "pres", "sibTrans"];
    private static readonly string[] s_functionType = ["cnt", "pos", "revPos", "posEven", "posOdd", "var", "depth", "maxDepth"];
    private static readonly string[] s_functionOperator = ["equ", "neq", "gt", "lt", "gte", "lte"];
    private static readonly string[] s_layoutVariableKind = ["none", "orgChart", "chMax", "chPref", "bulEnabled", "dir", "hierBranch", "animOne", "animLvl", "resizeHandles"];
    private static readonly string[] s_layoutDirection = ["norm", "rev"];
    private static readonly string[] s_orgChartBranchStyle = ["std", "hang", "l", "r", "init"];
    private static readonly string[] s_animateOne = ["none", "one", "branch"];
    private static readonly string[] s_animateLevel = ["none", "lvl", "ctr"];
    private static readonly string[] s_resizeHandles = ["exact", "rel"];
    private static readonly string[] s_diagramHorizontalAlignment = ["l", "ctr", "r", "none"];
    private static readonly string[] s_diagramVerticalAlignment = ["t", "mid", "b", "none"];
    private static readonly string[] s_diagramChildDirection = ["horz", "vert"];
    private static readonly string[] s_diagramChildAlignment = ["t", "b", "l", "r"];
    private static readonly string[] s_diagramSecondaryChildAlignment = ["none", "t", "b", "l", "r"];
    private static readonly string[] s_diagramLinearDirection = ["fromL", "fromR", "fromT", "fromB"];
    private static readonly string[] s_diagramSecondaryLinearDirection = ["none", "fromL", "fromR", "fromT", "fromB"];
    private static readonly string[] s_diagramStartingElement = ["node", "trans"];
    private static readonly string[] s_diagramRotationPath = ["none", "alongPath"];
    private static readonly string[] s_diagramCenterShapeMapping = ["none", "fNode"];
    private static readonly string[] s_diagramBendPoint = ["beg", "def", "end"];
    private static readonly string[] s_diagramConnectorRouting = ["stra", "bend", "curve", "longCurve"];
    private static readonly string[] s_diagramArrowheadStyle = ["auto", "arr", "noArr"];
    private static readonly string[] s_diagramConnectorDimension = ["1D", "2D", "cust"];
    private static readonly string[] s_diagramConnectorPoint = ["auto", "bCtr", "ctr", "midL", "midR", "tCtr", "bL", "bR", "tL", "tR", "radial"];
    private static readonly string[] s_diagramNodeHorizontalAlignment = ["l", "ctr", "r"];
    private static readonly string[] s_diagramNodeVerticalAlignment = ["t", "mid", "b"];
    private static readonly string[] s_diagramFallbackDimension = ["1D", "2D"];
    private static readonly string[] s_diagramTextDirection = ["fromT", "fromB"];
    private static readonly string[] s_diagramPyramidAccentPosition = ["bef", "aft"];
    private static readonly string[] s_diagramPyramidAccentTextMargin = ["step", "stack"];
    private static readonly string[] s_diagramTextBlockDirection = ["horz", "vert"];
    private static readonly string[] s_diagramTextAnchorHorizontal = ["none", "ctr"];
    private static readonly string[] s_diagramTextAnchorVertical = ["t", "mid", "b"];
    private static readonly string[] s_diagramTextAlignment = ["l", "ctr", "r"];
    private static readonly string[] s_diagramAutoTextRotation = ["none", "upr", "grav"];
    private static readonly string[] s_diagramGrowDirection = ["tL", "tR", "bL", "bR"];
    private static readonly string[] s_diagramFlowDirection = ["row", "col"];
    private static readonly string[] s_diagramContinueDirection = ["revDir", "sameDir"];
    private static readonly string[] s_diagramBreakpoint = ["endCnv", "bal", "fixed"];
    private static readonly string[] s_diagramOffset = ["ctr", "off"];
    private static readonly string[] s_diagramHierarchyAlignment = ["tL", "tR", "tCtrCh", "tCtrDes", "bL", "bR", "bCtrCh", "bCtrDes", "lT", "lB", "lCtrCh", "lCtrDes", "rT", "rB", "rCtrCh", "rCtrDes"];
    private static readonly string[] s_colorApplicationMethod = ["span", "cycle", "repeat"];
    private static readonly string[] s_hueDirection = ["cw", "ccw"];

    /// <summary>Returns the member for a token, or <c>Unknown</c>.</summary>
    internal static TEnum Parse<TEnum>(string token)
        where TEnum : unmanaged, Enum
    {
        string[] tokens = Table<TEnum>.Tokens;
        int index = ModelProperty.IndexOfToken(tokens, token);
        int value = index < 0 ? tokens.Length : index;
        return Unsafe.As<int, TEnum>(ref value);
    }

    /// <summary>Returns the members of a space-separated list, one entry per token.</summary>
    internal static TEnum[] ParseList<TEnum>(string value)
        where TEnum : unmanaged, Enum
    {
        return Array.ConvertAll(Split(value), Parse<TEnum>);
    }

    /// <summary>Returns the token of a member; <c>Unknown</c> and undefined values have none.</summary>
    internal static string ToToken<TEnum>(TEnum value)
        where TEnum : unmanaged, Enum
    {
        string[] tokens = Table<TEnum>.Tokens;
        int index = Unsafe.As<TEnum, int>(ref value);
        return (uint)index < (uint)tokens.Length
            ? tokens[index]
            : throw new ArgumentOutOfRangeException(nameof(value), value, "The value has no schema token.");
    }

    /// <summary>Returns the tokens of an enumeration in the order of its values.</summary>
    internal static IReadOnlyList<string> Tokens<TEnum>()
        where TEnum : unmanaged, Enum
    {
        return Array.AsReadOnly(Table<TEnum>.Tokens);
    }

    /// <summary>Returns whether an enumeration has a token.</summary>
    internal static bool IsKnown(Type enumeration, string token)
    {
        return ModelProperty.IndexOfToken(TableOf(enumeration), token) >= 0;
    }

    /// <summary>Splits an <c>xsd:list</c> value at XML white space.</summary>
    internal static string[] Split(string value)
    {
        return value.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>Parses an <c>xsd:double</c>, including <c>INF</c>, <c>-INF</c> and <c>NaN</c>.</summary>
    internal static bool TryParseDouble(string text, out double value)
    {
        string trimmed = text.Trim();
        switch (trimmed)
        {
            case "INF":
            case "+INF":
                value = double.PositiveInfinity;
                return true;
            case "-INF":
                value = double.NegativeInfinity;
                return true;
            case "NaN":
                value = double.NaN;
                return true;
            default:
                const NumberStyles Styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
                // .NET also accepts words such as Infinity, which XSD does not have; every such word contains an n.
                if (trimmed.AsSpan().IndexOfAny('n', 'N') < 0 && double.TryParse(trimmed, Styles, CultureInfo.InvariantCulture, out value))
                {
                    return true;
                }

                value = 0;
                return false;
        }
    }

    /// <summary>Parses an <c>xsd:int</c>.</summary>
    internal static bool TryParseInteger(string text, out int value)
    {
        return int.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Parses an <c>xsd:boolean</c>.</summary>
    internal static bool TryParseBoolean(string text, out bool value)
    {
        string trimmed = text.Trim();
        value = trimmed is "true" or "1";
        return value || trimmed is "false" or "0";
    }

    private static string[] TableOf(Type type)
    {
        if (type == typeof(AlgorithmType))
        {
            return s_algorithmType;
        }

        if (type == typeof(ChildOrder))
        {
            return s_childOrder;
        }

        if (type == typeof(OutputShapeType))
        {
            return s_outputShapeType;
        }

        if (type == typeof(ParameterId))
        {
            return s_parameterId;
        }

        if (type == typeof(ConstraintType))
        {
            return s_constraintType;
        }

        if (type == typeof(ConstraintRelationship))
        {
            return s_constraintRelationship;
        }

        if (type == typeof(BoolOperator))
        {
            return s_boolOperator;
        }

        if (type == typeof(AxisType))
        {
            return s_axisType;
        }

        if (type == typeof(ElementTypeFilter))
        {
            return s_elementTypeFilter;
        }

        if (type == typeof(FunctionType))
        {
            return s_functionType;
        }

        if (type == typeof(FunctionOperator))
        {
            return s_functionOperator;
        }

        if (type == typeof(LayoutVariableKind))
        {
            return s_layoutVariableKind;
        }

        if (type == typeof(LayoutDirection))
        {
            return s_layoutDirection;
        }

        if (type == typeof(OrgChartBranchStyle))
        {
            return s_orgChartBranchStyle;
        }

        if (type == typeof(AnimateOne))
        {
            return s_animateOne;
        }

        if (type == typeof(AnimateLevel))
        {
            return s_animateLevel;
        }

        if (type == typeof(ResizeHandles))
        {
            return s_resizeHandles;
        }

        if (type == typeof(DiagramHorizontalAlignment))
        {
            return s_diagramHorizontalAlignment;
        }

        if (type == typeof(DiagramVerticalAlignment))
        {
            return s_diagramVerticalAlignment;
        }

        if (type == typeof(DiagramChildDirection))
        {
            return s_diagramChildDirection;
        }

        if (type == typeof(DiagramChildAlignment))
        {
            return s_diagramChildAlignment;
        }

        if (type == typeof(DiagramSecondaryChildAlignment))
        {
            return s_diagramSecondaryChildAlignment;
        }

        if (type == typeof(DiagramLinearDirection))
        {
            return s_diagramLinearDirection;
        }

        if (type == typeof(DiagramSecondaryLinearDirection))
        {
            return s_diagramSecondaryLinearDirection;
        }

        if (type == typeof(DiagramStartingElement))
        {
            return s_diagramStartingElement;
        }

        if (type == typeof(DiagramRotationPath))
        {
            return s_diagramRotationPath;
        }

        if (type == typeof(DiagramCenterShapeMapping))
        {
            return s_diagramCenterShapeMapping;
        }

        if (type == typeof(DiagramBendPoint))
        {
            return s_diagramBendPoint;
        }

        if (type == typeof(DiagramConnectorRouting))
        {
            return s_diagramConnectorRouting;
        }

        if (type == typeof(DiagramArrowheadStyle))
        {
            return s_diagramArrowheadStyle;
        }

        if (type == typeof(DiagramConnectorDimension))
        {
            return s_diagramConnectorDimension;
        }

        if (type == typeof(DiagramConnectorPoint))
        {
            return s_diagramConnectorPoint;
        }

        if (type == typeof(DiagramNodeHorizontalAlignment))
        {
            return s_diagramNodeHorizontalAlignment;
        }

        if (type == typeof(DiagramNodeVerticalAlignment))
        {
            return s_diagramNodeVerticalAlignment;
        }

        if (type == typeof(DiagramFallbackDimension))
        {
            return s_diagramFallbackDimension;
        }

        if (type == typeof(DiagramTextDirection))
        {
            return s_diagramTextDirection;
        }

        if (type == typeof(DiagramPyramidAccentPosition))
        {
            return s_diagramPyramidAccentPosition;
        }

        if (type == typeof(DiagramPyramidAccentTextMargin))
        {
            return s_diagramPyramidAccentTextMargin;
        }

        if (type == typeof(DiagramTextBlockDirection))
        {
            return s_diagramTextBlockDirection;
        }

        if (type == typeof(DiagramTextAnchorHorizontal))
        {
            return s_diagramTextAnchorHorizontal;
        }

        if (type == typeof(DiagramTextAnchorVertical))
        {
            return s_diagramTextAnchorVertical;
        }

        if (type == typeof(DiagramTextAlignment))
        {
            return s_diagramTextAlignment;
        }

        if (type == typeof(DiagramAutoTextRotation))
        {
            return s_diagramAutoTextRotation;
        }

        if (type == typeof(DiagramGrowDirection))
        {
            return s_diagramGrowDirection;
        }

        if (type == typeof(DiagramFlowDirection))
        {
            return s_diagramFlowDirection;
        }

        if (type == typeof(DiagramContinueDirection))
        {
            return s_diagramContinueDirection;
        }

        if (type == typeof(DiagramBreakpoint))
        {
            return s_diagramBreakpoint;
        }

        if (type == typeof(DiagramOffset))
        {
            return s_diagramOffset;
        }

        if (type == typeof(DiagramHierarchyAlignment))
        {
            return s_diagramHierarchyAlignment;
        }

        if (type == typeof(ColorApplicationMethod))
        {
            return s_colorApplicationMethod;
        }

        if (type == typeof(HueDirection))
        {
            return s_hueDirection;
        }

        throw new ArgumentException("The type has no token table.", nameof(type));
    }

    private static class Table<TEnum>
        where TEnum : unmanaged, Enum
    {
        internal static readonly string[] Tokens = TableOf(typeof(TEnum));
    }
}
