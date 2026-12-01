using System.Diagnostics;

// Isolate a deliberately failed WinForms run so a closing-handle regression
// cannot terminate the parent test process before its exit and cleanup are checked.
internal static class UiTimeoutTeardownTests
{
    internal static int Run()
    {
        string executable = Path.Combine(AppContext.BaseDirectory, "DiskAtlas.Tests.exe");
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = AppContext.BaseDirectory
        };
        start.ArgumentList.Add("--ui-timeout-teardown-child");
        using var child = Process.Start(start) ?? throw new InvalidOperationException("UI timeout child did not start.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        Task<string> stdout = child.StandardOutput.ReadToEndAsync(deadline.Token);
        Task<string> stderr = child.StandardError.ReadToEndAsync(deadline.Token);
        try
        {
            Task.WhenAll(stdout, stderr, child.WaitForExitAsync(deadline.Token)).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            try { if (!child.HasExited) child.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            child.WaitForExit(2000);
            Console.Error.WriteLine("FAIL UI timeout teardown: child deadline exceeded");
            return 1;
        }

        string transcript = stdout.Result + stderr.Result;
        string[] required =
        [
            "total_budget_exceeded=True",
            "worker_finished=True",
            "fixture_cleanup_deferred=False",
            "teardown_error=InvalidOperationException",
            "fixture_clean=True"
        ];
        string[] missing = required.Where(marker => !transcript.Contains(marker, StringComparison.Ordinal)).ToArray();
        bool unhandled = transcript.Contains("Unhandled exception", StringComparison.OrdinalIgnoreCase) ||
            transcript.Contains("未处理的异常", StringComparison.Ordinal);
        if (child.ExitCode != 1 || missing.Length != 0 || unhandled)
        {
            Console.Error.WriteLine($"FAIL UI timeout teardown: exit={child.ExitCode}; missing={string.Join(",", missing)}; unhandled={unhandled}");
            return 1;
        }
        Console.WriteLine("PASS UI timeout teardown: expected budget failure, captured close error, finished worker and clean fixture");
        return 0;
    }
}
