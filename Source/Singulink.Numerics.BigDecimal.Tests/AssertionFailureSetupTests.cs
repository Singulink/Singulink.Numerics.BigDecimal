using System.Diagnostics;
using System.Linq;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests that <see cref="AssertionFailureSetup"/> is in effect, so a failed assert in the library fails the test instead of showing a dialog (.NET
/// Framework) or terminating the test host (modern .NET).
/// </summary>
[PrefixTestClass]
public class AssertionFailureSetupTests
{
    [TestMethod]
    public void DefaultListenerIsReplaced()
    {
        var listeners = Trace.Listeners.Cast<TraceListener>().ToList();

        Assert.IsFalse(listeners.Any(l => l is DefaultTraceListener), "The default listener shows a dialog or fails fast for failed asserts.");
        Assert.AreEqual(1, listeners.Count(l => l.GetType().DeclaringType == typeof(AssertionFailureSetup)));
    }

    [TestMethod]
    public void FailedAssertThrows()
    {
        // Debug.Assert in this assembly is only compiled into Debug builds, so Trace.Assert (which uses the same listeners) checks every configuration.
        var ex = Assert.ThrowsExactly<AssertionFailureSetup.DebugAssertFailedException>(() => Trace.Assert(false, "planted failure"));
        StringAssert.Contains(ex.Message, "planted failure");

#if DEBUG
        Assert.ThrowsExactly<AssertionFailureSetup.DebugAssertFailedException>(() => Debug.Assert(false, "planted failure"));
#endif
    }

#if NETFRAMEWORK
    [TestMethod]
    public void AssertDialogIsDisabledByConfiguration()
    {
        // A new default listener reads the setting from app.config, which keeps the dialog away even if an assert fails before the assembly initializer runs.
        Assert.IsFalse(new DefaultTraceListener().AssertUiEnabled);
    }
#endif
}
