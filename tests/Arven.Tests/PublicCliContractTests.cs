using System.Text;
using System.Text.Json;
using Arven.Cli;

namespace Arven.Tests;

public sealed class PublicCliContractTests
{
    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("{}")]
    [InlineData("{\"ok\":\"true\"}")]
    [InlineData("{\"ok\":false,\"diagnostics\":{}}")]
    [InlineData("{\"ok\":false,\"refusals\":[null]}")]
    [InlineData("{\"ok\":false,\"refusals\":[{\"why\":false}]}")]
    [InlineData("{\"ok\":false,\"choices\":{}}")]
    [InlineData("{\"ok\":false,\"choices\":[{\"observation\":false}]}")]
    [InlineData("{\"ok\":false,\"choices\":[{\"observation\":{\"stop\":12}}]}")]
    [InlineData("{\"ok\":false,\"choices\":[{\"observation\":{\"stop\":\"Failed\"}}]}")]
    public void test_backend_response_when_json_schema_invalid_returns_parse_failure(string response)
    {
        Assert.Throws<JsonException>(() => Program.ParseBackendResponse("check", response));
    }

    [Theory]
    [InlineData("{\"ok\":true}")]
    [InlineData("{\"ok\":true,\"passed\":\"1\",\"executed\":1}")]
    [InlineData("{\"ok\":true,\"passed\":-1,\"executed\":1}")]
    [InlineData("{\"ok\":true,\"passed\":2,\"executed\":1}")]
    public void test_test_response_when_success_counts_invalid_returns_parse_failure(string response)
    {
        Assert.Throws<JsonException>(() => Program.ParseBackendResponse("test", response));
    }

    [Theory]
    [InlineData("check", "{\"ok\":true,\"diagnostics\":[]}")]
    [InlineData("test", "{\"ok\":true,\"passed\":1,\"executed\":1,\"choices\":[{\"name\":\"one\",\"observation\":{\"stop\":\"Complete\"}}]}")]
    [InlineData("test", "{\"ok\":false,\"refusals\":[{\"why\":\"host effects require native execution\"}],\"choices\":[{\"name\":\"one\",\"observation\":null}]}")]
    public void test_backend_response_when_schema_valid_preserves_original_payload(string command, string response)
    {
        var backend = Program.ParseBackendResponse(command, response);

        Assert.Equal(response, backend.GetRawText());
    }

    [Fact]
    public async Task test_backend_logs_when_command_cancelled_preserves_partial_output()
    {
        using var directory = new TemporaryDirectory();
        var result = new ProcessResult(1, "partial 中文 output", "partial failure", false, true, false);

        await Program.WriteBackendLogsAsync(directory.Path, result, new CancellationToken(canceled: true));

        Assert.Equal(result.StandardOutput, await File.ReadAllTextAsync(System.IO.Path.Combine(directory.Path, "backend.stdout.txt")));
        Assert.Equal(result.StandardError, await File.ReadAllTextAsync(System.IO.Path.Combine(directory.Path, "backend.stderr.txt")));
    }

    [Fact]
    public async Task test_backend_logs_when_command_completes_writes_both_streams()
    {
        using var directory = new TemporaryDirectory();
        var result = new ProcessResult(0, "中文 output", "", false, false, false);

        await Program.WriteBackendLogsAsync(directory.Path, result, CancellationToken.None);

        Assert.Equal(result.StandardOutput, await File.ReadAllTextAsync(System.IO.Path.Combine(directory.Path, "backend.stdout.txt"), Encoding.UTF8));
        Assert.Equal("", await File.ReadAllTextAsync(System.IO.Path.Combine(directory.Path, "backend.stderr.txt"), Encoding.UTF8));
    }

    [Fact]
    public async Task test_backend_logs_when_directory_missing_reports_io_failure()
    {
        using var directory = new TemporaryDirectory();
        var result = new ProcessResult(1, "output", "error", false, false, false);

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() =>
            Program.WriteBackendLogsAsync(System.IO.Path.Combine(directory.Path, "absent"), result, CancellationToken.None));
    }

    [Fact]
    public void test_blood_lookup_when_bootstrapped_in_repository_returns_pinned_executable()
    {
        using var directory = new TemporaryDirectory();
        File.WriteAllText(System.IO.Path.Combine(directory.Path, "Arven.sln"), "test repository marker");
        var blood = System.IO.Path.Combine(directory.Path, ".tools", "blood", "v0.0.30", "bin", "blood.exe");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(blood)!);
        File.WriteAllText(blood, "test backend marker");
        var assemblyDirectory = System.IO.Path.Combine(directory.Path, "src", "Arven.Cli", "bin");
        Directory.CreateDirectory(assemblyDirectory);

        Assert.Equal(blood, Program.FindRepositoryBlood(assemblyDirectory));
    }

    [Fact]
    public void test_blood_lookup_when_repository_has_no_toolchain_returns_no_candidate()
    {
        using var directory = new TemporaryDirectory();
        File.WriteAllText(System.IO.Path.Combine(directory.Path, "Arven.sln"), "test repository marker");

        Assert.Null(Program.FindRepositoryBlood(directory.Path));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        private static readonly string Parent = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Arven.PublicCli.Tests"));
        private readonly string identifier = Guid.NewGuid().ToString("N");
        public string Path { get; }

        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(Parent, identifier);
            Directory.CreateDirectory(Path);
        }

        public void Dispose()
        {
            var resolved = System.IO.Path.GetFullPath(Path);
            if (!resolved.StartsWith(Parent + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                System.IO.Path.GetFileName(resolved) != identifier)
                throw new InvalidOperationException("Refusing to clean an unrelated directory.");
            if (Directory.Exists(resolved)) Directory.Delete(resolved, recursive: true);
        }
    }
}
