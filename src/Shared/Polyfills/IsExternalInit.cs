namespace System.Runtime.CompilerServices
{
    /// <summary>
    /// Marker type required by the compiler for <c>init</c> accessors and <c>record</c> types; it is part of the base class
    /// library from .NET 5, so it is compiled only for netstandard2.0 and net48 (see src/Directory.Build.props)
    /// </summary>
    internal static class IsExternalInit
    {
    }
}
