using System;
using System.IO;

namespace CodexHighlighter
{
    internal static class HostTests
    {
        internal static void Run()
        {
            int summaries = 0;
            for (int failures = 2; failures <= 17280; failures++)
            {
                if (HighlighterHost.ShouldLogFailureSummary(failures)) summaries++;
            }
            // One day of 5-second failures: 10, 100 and one line per hour.
            if (summaries != 26) throw new Exception("Unexpected failure summary count: " + summaries);
            if (HighlighterHost.ShouldLogFailureSummary(1) || HighlighterHost.ShouldLogFailureSummary(11))
                throw new Exception("Failure summaries are too frequent");

            string described = HighlighterHost.DescribeFailure(new InvalidOperationException("outer",
                new IOException("line one\r\nline two")));
            if (described != "IOException: line one  line two")
                throw new Exception("Failure description is not a single root-cause line: " + described);

            string overridden = Environment.GetEnvironmentVariable(AppPaths.HomeOverrideVariable);
            if (string.IsNullOrEmpty(overridden))
                throw new Exception("Tests must run with " + AppPaths.HomeOverrideVariable + " set");
            if (!string.Equals(AppPaths.Root, Path.GetFullPath(overridden), StringComparison.OrdinalIgnoreCase))
                throw new Exception("Data directory override was ignored: " + AppPaths.Root);
            Console.WriteLine("PASS failure log throttling, root-cause summary, isolated data directory");
        }
    }
}
