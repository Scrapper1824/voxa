using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace System.Runtime.CompilerServices
{
    // net48 lacks the attribute; the C# compiler only needs a type with this name.
    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    sealed class ModuleInitializerAttribute : Attribute { }
}

static class TestLog
{
    /// <summary>Runs before any test: the tests' log lines go to a temp file, never the user's native.log.</summary>
    [ModuleInitializer]
    internal static void Redirect()
    {
        Voxa.Log.SetPath(Path.Combine(Path.GetTempPath(), "voxa-tests-" + Guid.NewGuid().ToString("N") + ".log"));
    }
}
