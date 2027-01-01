using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Arven.Cli;
using Arven.Compiler;

namespace Arven.Tests;

public sealed class CliInfrastructureTests
{
    private static string PowerShell => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");

    [Fact]
    public async Task test_process_when_both_output_streams_exceed_pipe_capacity_returns_both_complete()
    {
        using var directory = new TemporaryDirectory();
        var result = await RunPowerShell(directory.Path,
            "[Console]::Out.Write(('o' * 131072)); [Console]::Error.Write(('e' * 131072)); exit 0");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(new string('o', 131072), result.StandardOutput);
        Assert.Equal(new string('e', 131072), result.StandardError);
        Assert.False(result.OutputLimitExceeded);
    }

    [Fact]
    public async Task test_process_when_child_exits_nonzero_preserves_exit_and_error()
    {
        using var directory = new TemporaryDirectory();
        var result = await RunPowerShell(directory.Path,
            "[Console]::Out.Write('ready'); [Console]::Error.Write('expected failure'); exit 37");

        Assert.Equal(37, result.ExitCode);
        Assert.Equal("ready", result.StandardOutput);
        Assert.Equal("expected failure", result.StandardError);
    }

    [Fact]
    public async Task test_process_when_deadline_expires_reports_timeout_without_cancellation()
    {
        var result = await RunPowerShell(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "[System.Threading.Thread]::Sleep(10000)", timeoutSeconds: 1);

        Assert.True(result.TimedOut);
        Assert.False(result.Cancelled);
    }

    [Fact]
    public async Task test_process_when_descendant_holds_pipe_enforces_deadline_after_parent_exit()
    {
        using var directory = new TemporaryDirectory();
        var script = "$info = New-Object System.Diagnostics.ProcessStartInfo; " +
            "$info.FileName = '" + PowerShell.Replace("'", "''", StringComparison.Ordinal) + "'; " +
            "$info.Arguments = '-NoProfile -NonInteractive -Command \"[System.Threading.Thread]::Sleep(4000)\"'; " +
            "$info.UseShellExecute = $false; $info.CreateNoWindow = $true; $info.WorkingDirectory = $env:WINDIR; " +
            "$descendant = [System.Diagnostics.Process]::Start($info); [Console]::Out.Write($descendant.Id); exit 0";
        var watch = Stopwatch.StartNew();
        var result = await RunPowerShell(directory.Path, script, timeoutSeconds: 1);

        Assert.True(result.TimedOut, $"Expected an overall deadline, observed {watch.Elapsed.TotalSeconds:F2}s with TimedOut=false.");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"Pipe draining exceeded the deadline: {watch.Elapsed.TotalSeconds:F2}s.");
        Assert.False(result.Cancelled);
        Assert.True(int.TryParse(result.StandardOutput, out var childId), "The controlled parent must report its descendant PID.");
        try {
            using var descendant = Process.GetProcessById(childId);
            try { Assert.True(descendant.WaitForExit(1000), "The descendant must be terminated with its backend process group."); }
            finally { if (!descendant.HasExited) descendant.Kill(entireProcessTree: true); }
        }
        catch (ArgumentException) { } // The job has already removed the exited process.
    }

    [Fact]
    public async Task test_process_when_caller_cancels_reports_cancellation_without_timeout()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var result = await RunPowerShell(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "[System.Threading.Thread]::Sleep(10000)", cancellation.Token);

        Assert.True(result.Cancelled);
        Assert.False(result.TimedOut);
    }

    [Theory]
    [InlineData(1_048_576, false)]
    [InlineData(1_048_577, true)]
    public async Task test_process_when_output_reaches_limit_preserves_boundary_and_reports_excess(int length, bool exceeded)
    {
        using var directory = new TemporaryDirectory();
        var result = await RunPowerShell(directory.Path, $"[Console]::Out.Write(('x' * {length})); exit 0");

        Assert.Equal(exceeded, result.OutputLimitExceeded);
        Assert.Equal(Math.Min(length, 1_048_576), result.StandardOutput.Length);
        Assert.False(result.TimedOut);
    }

    [Fact]
    public async Task test_process_when_executable_missing_throws_start_failure()
    {
        using var directory = new TemporaryDirectory();
        await Assert.ThrowsAsync<Win32Exception>(() => ProcessRunner.RunAsync(
            System.IO.Path.Combine(directory.Path, "missing-backend.exe"), [], directory.Path, CancellationToken.None));
    }

    [Fact]
    public void test_workspace_when_writing_unicode_source_preserves_utf8_and_original_mapping()
    {
        using var directory = new TemporaryDirectory();
        var sourcePath = System.IO.Path.Combine(directory.Path, "中文 文件.arven");
        var compilation = ArvenCompiler.Compile("fn echo(value: string) -> string {\n return value;\n}\ntest \"中文\" { assert echo(\"你好\") == \"你好\"; }", sourcePath);
        Assert.True(compilation.Succeeded);
        using var workspace = Workspace.Open(sourcePath, System.IO.Path.Combine(directory.Path, "生成 目录"));

        workspace.Write(compilation, sourcePath);

        var bloodBytes = File.ReadAllBytes(System.IO.Path.Combine(workspace.DirectoryPath, "main.blood"));
        Assert.Equal(compilation.BloodSource, new UTF8Encoding(false, true).GetString(bloodBytes));
        Assert.False(bloodBytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }));
        using var map = JsonDocument.Parse(File.ReadAllText(System.IO.Path.Combine(workspace.DirectoryPath, "source-map.json"), new UTF8Encoding(false, true)));
        Assert.Equal(sourcePath, map.RootElement.GetProperty("source").GetString());
        Assert.Contains(map.RootElement.GetProperty("mappings").EnumerateArray(), mapping =>
            mapping.GetProperty("OriginalSpan").GetProperty("Line").GetInt32() == 2);
    }

    [Fact]
    public void test_workspace_when_output_contains_foreign_files_rejects_without_overwriting()
    {
        using var directory = new TemporaryDirectory();
        var sourcePath = System.IO.Path.Combine(directory.Path, "source.arven");
        var output = System.IO.Path.Combine(directory.Path, "foreign");
        Directory.CreateDirectory(output);
        var existing = System.IO.Path.Combine(output, "main.blood");
        File.WriteAllText(existing, "belongs to the user");

        Assert.Throws<IOException>(() => Workspace.Open(sourcePath, output));

        Assert.Equal("belongs to the user", File.ReadAllText(existing));
        Assert.False(File.Exists(System.IO.Path.Combine(output, ".arven-generated")));
    }

    [Fact]
    public void test_workspace_when_already_open_rejects_second_owner_and_reopens_after_disposal()
    {
        using var directory = new TemporaryDirectory();
        var sourcePath = System.IO.Path.Combine(directory.Path, "source.arven");
        var output = System.IO.Path.Combine(directory.Path, "generated");
        var first = Workspace.Open(sourcePath, output);
        try { Assert.Throws<IOException>(() => Workspace.Open(sourcePath, output)); }
        finally { first.Dispose(); }

        using var reopened = Workspace.Open(sourcePath, output);
        Assert.Equal(System.IO.Path.GetFullPath(output), reopened.DirectoryPath);
    }

    private static Task<ProcessResult> RunPowerShell(string directory, string script, CancellationToken cancellation = default, int timeoutSeconds = 10) =>
        ProcessRunner.RunAsync(PowerShell, ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command", script], directory, cancellation, timeoutSeconds);

    private sealed class TemporaryDirectory : IDisposable
    {
        private static readonly string Parent = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Arven.Tests"));
        public string Path { get; } = System.IO.Path.Combine(Parent, "中文 with spaces " + Guid.NewGuid().ToString("N"));

        public TemporaryDirectory() => Directory.CreateDirectory(Path);

        public void Dispose()
        {
            var resolved = System.IO.Path.GetFullPath(Path);
            if (!resolved.StartsWith(Parent + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Temporary directory escaped its test root.");
            if (Directory.Exists(resolved)) Directory.Delete(resolved, recursive: true);
        }
    }
}
