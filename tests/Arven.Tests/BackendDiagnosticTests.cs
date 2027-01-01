using System.Text.Json;
using Arven.Cli;
using Arven.Compiler;

namespace Arven.Tests;

public sealed class BackendDiagnosticTests
{
    private const string SourcePath = "中文/example.arven";

    [Theory]
    [InlineData("assertion_failed: false")]
    [InlineData("assertion_failed: main.blood:999:1")]
    public void test_failed_test_when_detail_contains_plain_text_or_coordinates_returns_test_location(string detail)
    {
        var compilation = Compile("\ntest \"actual\" { assert false; }\n\nfn main() {}");
        var backend = Failure("arven_program.Arven test: actual", detail);

        var diagnostic = Assert.Single(Program.BackendDiagnostics(Result(), backend, compilation, SourcePath));

        Assert.Equal(2, diagnostic.Span.Line);
        Assert.Equal(SourcePath, diagnostic.FilePath);
        Assert.Contains(detail, diagnostic.Message);
    }

    [Fact]
    public void test_failed_test_when_name_extends_another_name_with_colon_returns_exact_test_location()
    {
        var compilation = Compile("test \"same\" { assert true; }\n\ntest \"same: extended\" { assert false; }");
        var backend = Failure("arven_program.Arven test: same: extended", "assertion_failed: false");

        var diagnostic = Assert.Single(Program.BackendDiagnostics(Result(), backend, compilation, SourcePath));

        Assert.Equal(3, diagnostic.Span.Line);
    }

    [Fact]
    public void test_failed_test_when_detail_mentions_another_test_returns_structured_test_location()
    {
        var compilation = Compile("test \"innocent\" { assert true; }\n\ntest \"actual\" { assert false; }");
        var backend = Failure("arven_program.Arven test: actual", "assertion_failed: arven_program.Arven test: innocent: false");

        var diagnostic = Assert.Single(Program.BackendDiagnostics(Result(), backend, compilation, SourcePath));

        Assert.Equal(3, diagnostic.Span.Line);
    }

    [Fact]
    public void test_failed_test_when_identity_unknown_does_not_use_detail_as_test_or_compiler_location()
    {
        var compilation = Compile("\ntest \"known\" { assert false; }\n\nfn main() {}");
        var backend = Failure("arven_program.Arven test: unknown", "arven_program.Arven test: known: main.blood:999:1");

        var diagnostic = Assert.Single(Program.BackendDiagnostics(Result(), backend, compilation, SourcePath));

        Assert.Equal(new SourceSpan(0, 0, 1, 1), diagnostic.Span);
    }

    [Fact]
    public void test_compiler_diagnostic_when_generated_coordinate_valid_returns_original_statement_location()
    {
        var compilation = Compile("fn answer() -> int {\n    return 42;\n}");
        var mapping = compilation.Mappings.First(item => item.OriginalSpan.Line == 2);
        var backend = JsonSerializer.SerializeToElement(new { diagnostics = new[] { $"main.blood:{mapping.GeneratedLine}:5: type mismatch" } });

        var diagnostic = Assert.Single(Program.BackendDiagnostics(Result(), backend, compilation, SourcePath));

        Assert.Equal(mapping.OriginalSpan, diagnostic.Span);
    }

    [Fact]
    public void test_backend_failure_when_json_absent_returns_stderr_and_default_location()
    {
        var compilation = Compile("fn main() {}");

        var diagnostic = Assert.Single(Program.BackendDiagnostics(Result("backend unavailable"), null, compilation, SourcePath));

        Assert.Equal("backend unavailable", diagnostic.Message);
        Assert.Equal(new SourceSpan(0, 0, 1, 1), diagnostic.Span);
    }

    [Fact]
    public void test_backend_failure_when_diagnostics_empty_returns_exit_code_message()
    {
        var compilation = Compile("fn main() {}");
        var backend = JsonSerializer.SerializeToElement(new { diagnostics = Array.Empty<string>() });

        var diagnostic = Assert.Single(Program.BackendDiagnostics(Result(), backend, compilation, SourcePath));

        Assert.Equal("Blood exited with code 1.", diagnostic.Message);
    }

    private static CompilationResult Compile(string source)
    {
        var compilation = ArvenCompiler.Compile(source, SourcePath);
        Assert.True(compilation.Succeeded, string.Join(Environment.NewLine, compilation.Diagnostics.Select(item => item.Message)));
        return compilation;
    }

    private static ProcessResult Result(string stderr = "") => new(1, "", stderr, false, false, false);

    private static JsonElement Failure(string name, string detail) => JsonSerializer.SerializeToElement(new {
        choices = new[] { new { name, observation = new { stop = "Failed", detail } } }
    });
}
