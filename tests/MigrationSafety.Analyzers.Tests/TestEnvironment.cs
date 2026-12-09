using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace MigrationSafety.Analyzers.Tests
{
    /// <summary>
    /// Makes sure the process has a home directory before any test runs. The Roslyn testing
    /// harness resolves NuGet reference assemblies through the user profile and throws
    /// "Required environment variable 'HOME' is not set" when it is missing (common in
    /// minimal CI shells and service accounts). Only fills the variable in when it is absent;
    /// an existing value is never overwritten.
    /// </summary>
    internal static class TestEnvironment
    {
        /// <summary>
        /// Runs once when the test assembly is loaded, before any test executes.
        /// </summary>
        // RS1035 (banned APIs for analyzers) is enabled repo-wide via EnforceExtendedAnalyzerRules.
        // It targets analyzer code; this is test-harness setup, which is allowed to touch the
        // environment and the file system.
#pragma warning disable RS1035
        [ModuleInitializer]
        internal static void EnsureHomeDirectory()
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HOME")))
            {
                return;
            }

            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrEmpty(home))
            {
                home = Path.Combine(Path.GetTempPath(), "migration-safety-tests-home");
                Directory.CreateDirectory(home);
            }

            Environment.SetEnvironmentVariable("HOME", home);
        }
#pragma warning restore RS1035
    }
}
