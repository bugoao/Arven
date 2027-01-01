using System.Text;
using System.Text.Json;
using CliProgram = Arven.Cli.Program;

namespace Arven.Tests;

[CollectionDefinition("CLI commands", DisableParallelization = true)]
public sealed class CliCommandCollection { }

[Collection("CLI commands")]
public sealed class CliCommandTests
{
    [Theory]
    [InlineData("unknown-command")]
    [InlineData("--unknown-option")]
    public async Task test_unknown_command_or_option_when_invoked_returns_usage_failure(string argument)
    {
        var status = await CliProgram.Main([argument, "--json"]);
        Assert.Equal(2, status);
    }

    [Fact]
    public async Task test_check_when_source_extension_wrong_returns_usage_failure()
    {
        using var project = new TemporaryProject();
        var source = project.WriteSource("fn main() {}", "main.txt");
        var status = await CliProgram.Main(["check", source, "--json"]);
        Assert.Equal(2, status);
    }

    [Fact]
    public async Task test_check_when_source_missing_returns_usage_failure()
    {
        using var project = new TemporaryProject();
        var status = await CliProgram.Main(["check", Path.Combine(project.Root, "absent.arven"), "--json"]);
        Assert.Equal(2, status);
    }

    [Fact]
    public async Task test_emit_when_source_invalid_utf8_returns_source_failure()
    {
        using var project = new TemporaryProject();
        var source = Path.Combine(project.Root, "invalid.arven");
        await File.WriteAllBytesAsync(source, [0xC3, 0x28]);
        var status = await CliProgram.Main(["emit", source, "--json"]);
        Assert.Equal(1, status);
    }

    [Fact]
    public async Task test_emit_when_syntax_invalid_returns_source_failure()
    {
        using var project = new TemporaryProject();
        var source = project.WriteSource("fn main() { let = ; }");
        var status = await CliProgram.Main(["emit", source, "--json"]);
        Assert.Equal(1, status);
    }

    [Fact]
    public async Task test_build_when_program_has_no_main_returns_source_failure()
    {
        using var project = new TemporaryProject();
        var source = project.WriteSource("fn value() -> int { return 42; }");
        var status = await CliProgram.Main(["build", source, "--blood", project.MissingBlood, "--json"]);
        Assert.Equal(1, status);
    }

    [Fact]
    public async Task test_test_when_program_has_no_tests_returns_source_failure()
    {
        using var project = new TemporaryProject();
        var source = project.WriteSource("fn main() {}");
        var status = await CliProgram.Main(["test", source, "--blood", project.MissingBlood, "--json"]);
        Assert.Equal(1, status);
    }

    [Fact]
    public async Task test_new_when_destination_exists_preserves_existing_source()
    {
        using var project = new TemporaryProject();
        const string sentinel = "user-owned content";
        var source = project.WriteSource(sentinel);
        var status = await CliProgram.Main(["new", project.Root, "--json"]);
        Assert.Equal(2, status);
        Assert.Equal(sentinel, await File.ReadAllTextAsync(source));
    }

    [Fact]
    public async Task test_new_when_destination_absent_creates_source_and_manifest()
    {
        using var project = new TemporaryProject();
        var destination = Path.Combine(project.Root, "new project");
        var status = await CliProgram.Main(["new", destination, "--json"]);
        Assert.Equal(0, status);
        Assert.True(File.Exists(Path.Combine(destination, "main.arven")));
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(destination, "arven.json")));
        Assert.Equal("main.arven", manifest.RootElement.GetProperty("entry").GetString());
    }

    [Fact]
    public async Task test_emit_when_source_valid_writes_utf8_blood_and_source_map_without_backend()
    {
        using var project = new TemporaryProject();
        var source = project.WriteSource("fn main() { print(\"你好，Arven\"); }");
        var output = Path.Combine(project.Root, "generated output");
        var status = await CliProgram.Main(["emit", source, "-o", output, "--blood", project.MissingBlood, "--json"]);
        Assert.Equal(0, status);
        var blood = await File.ReadAllTextAsync(Path.Combine(output, "main.blood"), new UTF8Encoding(false, true));
        Assert.Contains("你好，Arven", blood);
        using var mapping = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(output, "source-map.json"), new UTF8Encoding(false, true)));
        Assert.Equal(source, mapping.RootElement.GetProperty("source").GetString());
        Assert.NotEmpty(mapping.RootElement.GetProperty("mappings").EnumerateArray());
    }

    [Fact]
    public async Task test_emit_when_operand_directory_uses_its_main_source()
    {
        using var project = new TemporaryProject();
        project.WriteSource("fn main() {}");
        var output = Path.Combine(project.Root, "generated");
        var status = await CliProgram.Main(["emit", project.Root, "-o", output, "--blood", project.MissingBlood, "--json"]);
        Assert.Equal(0, status);
        Assert.True(File.Exists(Path.Combine(output, "main.blood")));
    }

    [Theory]
    [InlineData("emit", "--native")]
    [InlineData("check", "--release")]
    [InlineData("test", "--emit-ir")]
    public async Task test_command_when_option_combination_invalid_returns_usage_failure(string command, string option)
    {
        using var project = new TemporaryProject();
        var source = project.WriteSource("fn main() {}");
        var status = await CliProgram.Main([command, source, option, "--json"]);
        Assert.Equal(2, status);
    }

    [Fact]
    public async Task test_version_when_invoked_alone_returns_success()
    {
        var status = await CliProgram.Main(["--version", "--json"]);
        Assert.Equal(0, status);
    }

    [Fact]
    public async Task test_version_when_added_to_check_does_not_replace_requested_command()
    {
        var status = await CliProgram.Main(["check", "--version", "--json"]);
        Assert.Equal(2, status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task test_help_when_invoked_globally_or_for_check_returns_success_without_source(bool commandHelp)
    {
        var status = await CliProgram.Main(commandHelp ? ["check", "--help"] : []);
        Assert.Equal(0, status);
    }

    private sealed class TemporaryProject : IDisposable
    {
        private readonly string temporaryBase = Path.GetFullPath(Path.GetTempPath());
        private readonly string identifier = "Arven-CLI-" + Guid.NewGuid().ToString("N");
        public string Root { get; }
        public string MissingBlood => Path.Combine(Root, "not-installed-blood.exe");

        public TemporaryProject()
        {
            Root = Path.Combine(temporaryBase, identifier);
            Directory.CreateDirectory(Root);
        }

        public string WriteSource(string content, string filename = "main.arven")
        {
            var path = Path.Combine(Root, filename);
            File.WriteAllText(path, content, new UTF8Encoding(false));
            return path;
        }

        public void Dispose()
        {
            var resolved = Path.GetFullPath(Root);
            var expected = Path.GetFullPath(Path.Combine(temporaryBase, identifier));
            if (!resolved.Equals(expected, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(resolved) != identifier)
                throw new InvalidOperationException("Refusing to clean an unrelated directory.");
            if (Directory.Exists(resolved)) Directory.Delete(resolved, recursive: true);
        }
    }
}
