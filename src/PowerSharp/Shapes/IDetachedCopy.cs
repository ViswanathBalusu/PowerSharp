

namespace PowerSharp.Shapes;

/// <summary>A shape that makes its own detached copy of the content of its kind, for the shape cloner (FR-SHP-253).</summary>
internal interface IDetachedCopy
{
    Shape CopyContent();
}
