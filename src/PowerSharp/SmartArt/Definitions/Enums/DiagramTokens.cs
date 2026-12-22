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
    private static readonly string[] s_AlgorithmType = ["composite", "conn", "cycle", "hierChild", "hierRoot", "pyra", "lin", "sp", "tx", "snake"];
    private static readonly string[] s_ChildOrder = ["b", "t"];
    private static readonly string[] s_OutputShapeType = ["none", "conn"];
    private static readonly string[] s_ParameterId = ["horzAlign", "vertAlign", "chDir", "chAlign", "secChAlign", "linDir", "secLinDir", "stElem", "bendPt", "connRout", "begSty", "endSty", "dim", "rotPath", "ctrShpMap", "nodeHorzAlign", "nodeVertAlign", "fallback", "txDir", "pyraAcctPos", "pyraAcctTxMar", "txBlDir", "txAnchorHorz", "txAnchorVert", "txAnchorHorzCh", "txAnchorVertCh", "parTxLTRAlign", "parTxRTLAlign", "shpTxLTRAlignCh", "shpTxRTLAlignCh", "autoTxRot", "grDir", "flowDir", "contDir", "bkpt", "off", "hierAlign", "bkPtFixedVal", "stBulletLvl", "stAng", "spanAng", "ar", "lnSpPar", "lnSpAfParP", "lnSpCh", "lnSpAfChP", "rtShortDist", "alignTx", "pyraLvlNode", "pyraAcctBkgdNode", "pyraAcctTxNode", "srcNode", "dstNode", "begPts", "endPts"];
    private static readonly string[] s_ConstraintType = ["none", "alignOff", "begMarg", "bendDist", "begPad", "b", "bMarg", "bOff", "ctrX", "ctrXOff", "ctrY", "ctrYOff", "connDist", "diam", "endMarg", "endPad", "h", "hArH", "hOff", "l", "lMarg", "lOff", "r", "rMarg", "rOff", "primFontSz", "pyraAcctRatio", "secFontSz", "sibSp", "secSibSp", "sp", "stemThick", "t", "tMarg", "tOff", "userA", "userB", "userC", "userD", "userE", "userF", "userG", "userH", "userI", "userJ", "userK", "userL", "userM", "userN", "userO", "userP", "userQ", "userR", "userS", "userT", "userU", "userV", "userW", "userX", "userY", "userZ", "w", "wArH", "wOff"];
    private static readonly string[] s_ConstraintRelationship = ["self", "ch", "des"];
    private static readonly string[] s_BoolOperator = ["none", "equ", "gte", "lte"];
    private static readonly string[] s_AxisType = ["self", "ch", "des", "desOrSelf", "par", "ancst", "ancstOrSelf", "followSib", "precedSib", "follow", "preced", "root", "none"];
    private static readonly string[] s_ElementTypeFilter = ["all", "doc", "node", "norm", "nonNorm", "asst", "nonAsst", "parTrans", "pres", "sibTrans"];
    private static readonly string[] s_FunctionType = ["cnt", "pos", "revPos", "posEven", "posOdd", "var", "depth", "maxDepth"];
    private static readonly string[] s_FunctionOperator = ["equ", "neq", "gt", "lt", "gte", "lte"];
    private static readonly string[] s_LayoutVariableKind = ["none", "orgChart", "chMax", "chPref", "bulEnabled", "dir", "hierBranch", "animOne", "animLvl", "resizeHandles"];
    private static readonly string[] s_LayoutDirection = ["norm", "rev"];
    private static readonly string[] s_OrgChartBranchStyle = ["std", "hang", "l", "r", "init"];
    private static readonly string[] s_AnimateOne = ["none", "one", "branch"];
    private static readonly string[] s_AnimateLevel = ["none", "lvl", "ctr"];
    private static readonly string[] s_ResizeHandles = ["exact", "rel"];
    private static readonly string[] s_DiagramHorizontalAlignment = ["l", "ctr", "r", "none"];
    private static readonly string[] s_DiagramVerticalAlignment = ["t", "mid", "b", "none"];
    private static readonly string[] s_DiagramChildDirection = ["horz", "vert"];
    private static readonly string[] s_DiagramChildAlignment = ["t", "b", "l", "r"];
    private static readonly string[] s_DiagramSecondaryChildAlignment = ["none", "t", "b", "l", "r"];
    private static readonly string[] s_DiagramLinearDirection = ["fromL", "fromR", "fromT", "fromB"];
    private static readonly string[] s_DiagramSecondaryLinearDirection = ["none", "fromL", "fromR", "fromT", "fromB"];
    private static readonly string[] s_DiagramStartingElement = ["node", "trans"];
    private static readonly string[] s_DiagramRotationPath = ["none", "alongPath"];
    private static readonly string[] s_DiagramCenterShapeMapping = ["none", "fNode"];
    private static readonly string[] s_DiagramBendPoint = ["beg", "def", "end"];
    private static readonly string[] s_DiagramConnectorRouting = ["stra", "bend", "curve", "longCurve"];
    private static readonly string[] s_DiagramArrowheadStyle = ["auto", "arr", "noArr"];
    private static readonly string[] s_DiagramConnectorDimension = ["1D", "2D", "cust"];
    private static readonly string[] s_DiagramConnectorPoint = ["auto", "bCtr", "ctr", "midL", "midR", "tCtr", "bL", "bR", "tL", "tR", "radial"];
    private static readonly string[] s_DiagramNodeHorizontalAlignment = ["l", "ctr", "r"];
    private static readonly string[] s_DiagramNodeVerticalAlignment = ["t", "mid", "b"];
    private static readonly string[] s_DiagramFallbackDimension = ["1D", "2D"];
    private static readonly string[] s_DiagramTextDirection = ["fromT", "fromB"];
    private static readonly string[] s_DiagramPyramidAccentPosition = ["bef", "aft"];
    private static readonly string[] s_DiagramPyramidAccentTextMargin = ["step", "stack"];
    private static readonly string[] s_DiagramTextBlockDirection = ["horz", "vert"];
    private static readonly string[] s_DiagramTextAnchorHorizontal = ["none", "ctr"];
    private static readonly string[] s_DiagramTextAnchorVertical = ["t", "mid", "b"];
    private static readonly string[] s_DiagramTextAlignment = ["l", "ctr", "r"];
    private static readonly string[] s_DiagramAutoTextRotation = ["none", "upr", "grav"];
    private static readonly string[] s_DiagramGrowDirection = ["tL", "tR", "bL", "bR"];
    private static readonly string[] s_DiagramFlowDirection = ["row", "col"];
    private static readonly string[] s_DiagramContinueDirection = ["revDir", "sameDir"];
    private static readonly string[] s_DiagramBreakpoint = ["endCnv", "bal", "fixed"];
    private static readonly string[] s_DiagramOffset = ["ctr", "off"];
    private static readonly string[] s_DiagramHierarchyAlignment = ["tL", "tR", "tCtrCh", "tCtrDes", "bL", "bR", "bCtrCh", "bCtrDes", "lT", "lB", "lCtrCh", "lCtrDes", "rT", "rB", "rCtrCh", "rCtrDes"];
    private static readonly string[] s_ColorApplicationMethod = ["span", "cycle", "repeat"];
    private static readonly string[] s_HueDirection = ["cw", "ccw"];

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
            return s_AlgorithmType;
        }

        if (type == typeof(ChildOrder))
        {
            return s_ChildOrder;
        }

        if (type == typeof(OutputShapeType))
        {
            return s_OutputShapeType;
        }

        if (type == typeof(ParameterId))
        {
            return s_ParameterId;
        }

        if (type == typeof(ConstraintType))
        {
            return s_ConstraintType;
        }

        if (type == typeof(ConstraintRelationship))
        {
            return s_ConstraintRelationship;
        }

        if (type == typeof(BoolOperator))
        {
            return s_BoolOperator;
        }

        if (type == typeof(AxisType))
        {
            return s_AxisType;
        }

        if (type == typeof(ElementTypeFilter))
        {
            return s_ElementTypeFilter;
        }

        if (type == typeof(FunctionType))
        {
            return s_FunctionType;
        }

        if (type == typeof(FunctionOperator))
        {
            return s_FunctionOperator;
        }

        if (type == typeof(LayoutVariableKind))
        {
            return s_LayoutVariableKind;
        }

        if (type == typeof(LayoutDirection))
        {
            return s_LayoutDirection;
        }

        if (type == typeof(OrgChartBranchStyle))
        {
            return s_OrgChartBranchStyle;
        }

        if (type == typeof(AnimateOne))
        {
            return s_AnimateOne;
        }

        if (type == typeof(AnimateLevel))
        {
            return s_AnimateLevel;
        }

        if (type == typeof(ResizeHandles))
        {
            return s_ResizeHandles;
        }

        if (type == typeof(DiagramHorizontalAlignment))
        {
            return s_DiagramHorizontalAlignment;
        }

        if (type == typeof(DiagramVerticalAlignment))
        {
            return s_DiagramVerticalAlignment;
        }

        if (type == typeof(DiagramChildDirection))
        {
            return s_DiagramChildDirection;
        }

        if (type == typeof(DiagramChildAlignment))
        {
            return s_DiagramChildAlignment;
        }

        if (type == typeof(DiagramSecondaryChildAlignment))
        {
            return s_DiagramSecondaryChildAlignment;
        }

        if (type == typeof(DiagramLinearDirection))
        {
            return s_DiagramLinearDirection;
        }

        if (type == typeof(DiagramSecondaryLinearDirection))
        {
            return s_DiagramSecondaryLinearDirection;
        }

        if (type == typeof(DiagramStartingElement))
        {
            return s_DiagramStartingElement;
        }

        if (type == typeof(DiagramRotationPath))
        {
            return s_DiagramRotationPath;
        }

        if (type == typeof(DiagramCenterShapeMapping))
        {
            return s_DiagramCenterShapeMapping;
        }

        if (type == typeof(DiagramBendPoint))
        {
            return s_DiagramBendPoint;
        }

        if (type == typeof(DiagramConnectorRouting))
        {
            return s_DiagramConnectorRouting;
        }

        if (type == typeof(DiagramArrowheadStyle))
        {
            return s_DiagramArrowheadStyle;
        }

        if (type == typeof(DiagramConnectorDimension))
        {
            return s_DiagramConnectorDimension;
        }

        if (type == typeof(DiagramConnectorPoint))
        {
            return s_DiagramConnectorPoint;
        }

        if (type == typeof(DiagramNodeHorizontalAlignment))
        {
            return s_DiagramNodeHorizontalAlignment;
        }

        if (type == typeof(DiagramNodeVerticalAlignment))
        {
            return s_DiagramNodeVerticalAlignment;
        }

        if (type == typeof(DiagramFallbackDimension))
        {
            return s_DiagramFallbackDimension;
        }

        if (type == typeof(DiagramTextDirection))
        {
            return s_DiagramTextDirection;
        }

        if (type == typeof(DiagramPyramidAccentPosition))
        {
            return s_DiagramPyramidAccentPosition;
        }

        if (type == typeof(DiagramPyramidAccentTextMargin))
        {
            return s_DiagramPyramidAccentTextMargin;
        }

        if (type == typeof(DiagramTextBlockDirection))
        {
            return s_DiagramTextBlockDirection;
        }

        if (type == typeof(DiagramTextAnchorHorizontal))
        {
            return s_DiagramTextAnchorHorizontal;
        }

        if (type == typeof(DiagramTextAnchorVertical))
        {
            return s_DiagramTextAnchorVertical;
        }

        if (type == typeof(DiagramTextAlignment))
        {
            return s_DiagramTextAlignment;
        }

        if (type == typeof(DiagramAutoTextRotation))
        {
            return s_DiagramAutoTextRotation;
        }

        if (type == typeof(DiagramGrowDirection))
        {
            return s_DiagramGrowDirection;
        }

        if (type == typeof(DiagramFlowDirection))
        {
            return s_DiagramFlowDirection;
        }

        if (type == typeof(DiagramContinueDirection))
        {
            return s_DiagramContinueDirection;
        }

        if (type == typeof(DiagramBreakpoint))
        {
            return s_DiagramBreakpoint;
        }

        if (type == typeof(DiagramOffset))
        {
            return s_DiagramOffset;
        }

        if (type == typeof(DiagramHierarchyAlignment))
        {
            return s_DiagramHierarchyAlignment;
        }

        if (type == typeof(ColorApplicationMethod))
        {
            return s_ColorApplicationMethod;
        }

        if (type == typeof(HueDirection))
        {
            return s_HueDirection;
        }

        throw new ArgumentException("The type has no token table.", nameof(type));
    }

    private static class Table<TEnum>
        where TEnum : unmanaged, Enum
    {
        internal static readonly string[] Tokens = TableOf(typeof(TEnum));
    }
}
