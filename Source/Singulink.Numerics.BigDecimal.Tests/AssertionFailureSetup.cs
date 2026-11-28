using System;
using System.Diagnostics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Makes a failed <see cref="Debug.Assert(bool, string)"/> in the library (Debug builds) fail the test that triggered it on every target framework. By
/// default .NET Framework shows a modal assert dialog, which blocks the test run until someone closes it, and modern .NET terminates the whole test host
/// with a fail-fast instead of reporting a test failure.
/// </summary>
/// <remarks>
/// Both runtimes route failed asserts through <see cref="Trace.Listeners"/> once the collection has been accessed, and it is <see
/// cref="DefaultTraceListener"/> that shows the dialog or fails fast, so it is replaced with a listener that throws instead. The app.config of the test
/// project also disables the .NET Framework assert dialog in case an assert fails before this runs.
/// </remarks>
[PrefixTestClass]
public static class AssertionFailureSetup
{
    [AssemblyInitialize]
    public static void Initialize(TestContext context)
    {
        var listeners = Trace.Listeners;

        for (int i = listeners.Count - 1; i >= 0; i--)
        {
            if (listeners[i] is DefaultTraceListener)
                listeners.RemoveAt(i);
        }

        listeners.Add(new ThrowingTraceListener());
    }

    /// <summary>
    /// The exception thrown for a failed assert. It derives from <see cref="Exception"/> directly so that code that handles specific exception types (e.g.
    /// <see cref="OverflowException"/>) never mistakes it for an expected outcome.
    /// </summary>
    public sealed class DebugAssertFailedException : Exception
    {
        public DebugAssertFailedException()
        {
        }

        public DebugAssertFailedException(string message) : base(message)
        {
        }

        public DebugAssertFailedException(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    private sealed class ThrowingTraceListener : TraceListener
    {
        public override void Fail(string? message) => Fail(message, null);

        public override void Fail(string? message, string? detailMessage)
        {
            string text = string.IsNullOrEmpty(detailMessage) ? $"Debug.Assert failed: {message}" : $"Debug.Assert failed: {message} ({detailMessage})";
            throw new DebugAssertFailedException(text);
        }

        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message)
        {
        }
    }
}
