using System;
using System.Reflection;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Guards the formatting tests that depend on the digit count fix of Singulink.Numerics.BigIntegerExtensions 2.4.2: with 2.4.1 the netstandard2.0 build
/// counts one digit too many for some mantissas (i.e. 10^964 - 1), so the precision of such values is one too high on .NET Framework and the formatter, which
/// sizes its output by the precision, writes wrong output or throws.
/// </summary>
/// <remarks>
/// This guard can be deleted (along with its calls) once the package reference is bumped to 2.4.2 or later.
/// </remarks>
internal static class FormattingDependencyGuard
{
    private const string AssemblyName = "Singulink.Numerics.BigIntegerExtensions";

    private static readonly Version FixedVersion = new(2, 4, 2);

    /// <summary>
    /// Gets the version of the Singulink.Numerics.BigIntegerExtensions assembly that the library loads.
    /// </summary>
    public static Version LoadedVersion { get; } = GetLoadedVersion();

    /// <summary>
    /// Reports the calling test as inconclusive if the loaded Singulink.Numerics.BigIntegerExtensions assembly does not have the digit count fix yet.
    /// </summary>
    public static void RequireDigitCountFix()
    {
        if (LoadedVersion < FixedVersion)
            Assert.Inconclusive($"{AssemblyName} {LoadedVersion} miscounts the digits of some mantissas on .NET Framework, the fix is in {FixedVersion}.");
    }

    private static Version GetLoadedVersion()
    {
        var reference = Array.Find(typeof(BigDecimal).Assembly.GetReferencedAssemblies(), name => name.Name == AssemblyName) ??
            throw new InvalidOperationException($"The library does not reference {AssemblyName}.");

        return Assembly.Load(reference).GetName().Version ?? throw new InvalidOperationException($"{AssemblyName} has no version.");
    }
}
