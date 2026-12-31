namespace System.Runtime.CompilerServices;

/// <summary>
///     Marker type the compiler needs for <c>record</c>/<c>init</c>; netstandard2.1 doesn't ship it and
///     the core SDK's own copy is internal to that assembly.
/// </summary>
internal static class IsExternalInit;
