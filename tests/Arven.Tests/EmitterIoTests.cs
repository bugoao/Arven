using Arven.Compiler;

namespace Arven.Tests;

public sealed class EmitterIoTests
{
    [Theory]
    [InlineData("test \"prints\" { print(\"hello\"); assert true; }")]
    [InlineData("fn leaf() { print(\"hello\"); } fn middle() { leaf(); } test \"prints\" { middle(); }")]
    public void test_test_when_print_called_directly_or_transitively_provides_vm_compatible_output(string source)
    {
        var compilation = ArvenCompiler.Compile(source);

        Assert.True(compilation.Succeeded);
        var testDeclaration = Assert.Single(compilation.BloodSource!.Split('\n'), line => line.StartsWith("test ", StringComparison.Ordinal));
        Assert.Contains("provide { std.sys.Stdio.Null }", testDeclaration);
    }

    [Fact]
    public void test_test_when_only_unrelated_function_prints_keeps_pure_test_without_provider()
    {
        var compilation = ArvenCompiler.Compile("fn unused() { print(\"hello\"); } test \"pure\" { assert true; }");

        Assert.True(compilation.Succeeded);
        var testDeclaration = Assert.Single(compilation.BloodSource!.Split('\n'), line => line.StartsWith("test ", StringComparison.Ordinal));
        Assert.DoesNotContain("provide", testDeclaration);
    }
}
