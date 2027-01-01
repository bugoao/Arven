using Arven.Compiler;

namespace Arven.Tests;

public sealed class CompilerTests
{
    [Fact]
    public void test_empty_main_when_compiled_returns_success() =>
        AssertAccepted("fn main() {}");

    [Fact]
    public void test_integer_function_when_called_returns_typed_program() =>
        AssertAccepted("fn add(a: int, b: int) -> int { return a + b; } test \"sum\" { assert add(20, 22) == 42; }");

    [Fact]
    public void test_forward_call_when_callee_declared_later_returns_success() =>
        AssertAccepted("fn answer() -> int { return double(21); } fn double(n: int) -> int { return n * 2; }");

    [Fact]
    public void test_recursion_when_base_case_returns_success() =>
        AssertAccepted("fn factorial(n: int) -> int { if n <= 1 { return 1; } else { return n * factorial(n - 1); } }");

    [Fact]
    public void test_boolean_operators_when_typed_returns_success() =>
        AssertAccepted("test \"boolean\" { assert !false && (true || false); }");

    [Fact]
    public void test_arithmetic_precedence_when_parsed_returns_success() =>
        AssertAccepted("test \"precedence\" { assert 2 + 3 * 4 == 14; }");

    [Fact]
    public void test_mutable_local_when_assigned_returns_success() =>
        AssertAccepted("fn count() -> int { var value = 1; value = value + 1; return value; }");

    [Fact]
    public void test_explicit_local_type_when_matching_returns_success() =>
        AssertAccepted("fn value() -> int { let answer: int = 42; return answer; }");

    [Fact]
    public void test_while_when_condition_boolean_returns_success() =>
        AssertAccepted("fn sum() -> int { var i = 0; var total = 0; while i < 4 { total = total + i; i = i + 1; } return total; }");

    [Fact]
    public void test_if_else_when_both_paths_return_returns_success() =>
        AssertAccepted("fn absolute(n: int) -> int { if n < 0 { return -n; } else { return n; } }");

    [Fact]
    public void test_else_if_when_all_paths_return_returns_success() =>
        AssertAccepted("fn sign(n: int) -> int { if n < 0 { return -1; } else if n > 0 { return 1; } else { return 0; } }");

    [Fact]
    public void test_string_parameter_when_returned_returns_success() =>
        AssertAccepted("fn echo(value: string) -> string { return value; } test \"echo\" { assert echo(\"你好\") == \"你好\"; }");

    [Fact]
    public void test_print_when_given_string_returns_success() =>
        AssertAccepted("fn main() { print(\"Hello Arven\"); }");

    [Fact]
    public void test_io_helper_when_called_returns_success() =>
        AssertAccepted("fn greet() { print(\"hello\"); } fn main() { greet(); }");

    [Fact]
    public void test_zero_when_integer_returns_success() =>
        AssertAccepted("fn zero() -> int { return 0; }");

    [Fact]
    public void test_signed_maximum_when_literal_returns_success() =>
        AssertAccepted("fn maximum() -> int { return 9223372036854775807; }");

    [Fact]
    public void test_signed_minimum_when_literal_returns_success() =>
        AssertAccepted("fn minimum() -> int { return -9223372036854775808; }");

    [Fact]
    public void test_negative_zero_when_literal_returns_success() =>
        AssertAccepted("fn zero() -> int { return -0; }");

    [Fact]
    public void test_comments_when_crlf_returns_success() =>
        AssertAccepted("// 中文说明\r\nfn answer() -> int {\r\n  // 注释\r\n  return 42;\r\n}\r\n");

    [Fact]
    public void test_blood_keyword_when_used_as_identifier_returns_success() =>
        AssertAccepted("fn move(value: int) -> int { return value; } test \"keyword\" { assert move(7) == 7; }");

    [Fact]
    public void test_nested_block_when_local_stays_inside_returns_success() =>
        AssertAccepted("fn main() { { let inside = 42; } }");

    [Fact]
    public void test_void_return_when_function_void_returns_success() =>
        AssertAccepted("fn main() { return; }");

    [Fact]
    public void test_literal_dollar_when_emitted_returns_escaped_blood_string()
    {
        var result = AssertAccepted("test \"dollar\" { assert \"$value\" == \"$value\"; }");
        Assert.Contains("$$value", result.BloodSource!);
    }

    [Fact]
    public void test_source_mapping_when_emitted_returns_original_file_lines()
    {
        var result = AssertAccepted("fn answer() -> int {\n    return 42;\n}", "中文路径/example.arven");
        Assert.Contains(result.Mappings, mapping => mapping.OriginalSpan.Line == 2 && mapping.GeneratedLine > 0);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t\r\n")]
    [InlineData("// no declaration")]
    public void test_empty_input_when_compiled_returns_diagnostic(string source) => AssertRejected(source);

    [Fact]
    public void test_null_input_when_compiled_returns_diagnostic() => AssertRejected(null!);

    [Fact]
    public void test_missing_semicolon_when_compiled_returns_diagnostic() =>
        AssertRejected("fn answer() -> int { return 42 }");

    [Fact]
    public void test_unterminated_string_when_compiled_returns_diagnostic() =>
        AssertRejected("fn main() { print(\"unfinished); }");

    [Fact]
    public void test_null_byte_when_compiled_returns_diagnostic() =>
        AssertRejected("fn main() { }\0");

    [Fact]
    public void test_unknown_character_when_crlf_preserves_diagnostic_line()
    {
        var result = AssertRejected("// 中文\r\nfn main() {\r\n    @\r\n}", "中文/example.arven");
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Span.Line == 3 && diagnostic.Span.Column == 5);
    }

    [Fact]
    public void test_unknown_escape_when_compiled_returns_diagnostic() =>
        AssertRejected("fn main() { print(\"bad\\q\"); }");

    [Fact]
    public void test_positive_integer_overflow_when_compiled_returns_diagnostic() =>
        AssertRejected("fn overflow() -> int { return 9223372036854775808; }");

    [Fact]
    public void test_negative_integer_overflow_when_compiled_returns_diagnostic() =>
        AssertRejected("fn overflow() -> int { return -9223372036854775809; }");

    [Fact]
    public void test_mismatched_return_when_compiled_returns_diagnostic() =>
        AssertRejected("fn wrong() -> int { return \"text\"; }");

    [Fact]
    public void test_nonvoid_function_without_return_when_compiled_returns_diagnostic() =>
        AssertRejected("fn wrong() -> int { let value = 42; }");

    [Fact]
    public void test_nonvoid_function_with_partial_return_when_compiled_returns_diagnostic() =>
        AssertRejected("fn wrong(value: bool) -> int { if value { return 1; } }");

    [Fact]
    public void test_void_function_with_value_return_when_compiled_returns_diagnostic() =>
        AssertRejected("fn main() { return 42; }");

    [Fact]
    public void test_void_call_when_returned_from_void_function_returns_diagnostic() =>
        AssertRejected("fn main() { return print(\"must not disappear\"); }");

    [Fact]
    public void test_test_title_matching_generated_function_name_when_compiled_returns_success() =>
        AssertAccepted("fn value() -> int { return 42; } test \"av_fn_value\" { assert value() == 42; }");

    [Fact]
    public void test_unreachable_statement_when_compiled_returns_diagnostic() =>
        AssertRejected("fn wrong() -> int { return 1; let value = 2; }");

    [Fact]
    public void test_immutable_assignment_when_compiled_returns_diagnostic() =>
        AssertRejected("fn main() { let value = 1; value = 2; }");

    [Fact]
    public void test_parameter_assignment_when_compiled_returns_diagnostic() =>
        AssertRejected("fn wrong(value: int) { value = 2; }");

    [Fact]
    public void test_local_shadowing_when_compiled_returns_diagnostic() =>
        AssertRejected("fn main() { let value = 1; { let value = 2; } }");

    [Fact]
    public void test_out_of_scope_local_when_compiled_returns_diagnostic() =>
        AssertRejected("fn wrong() -> int { { let value = 1; } return value; }");

    [Fact]
    public void test_unknown_function_when_called_returns_diagnostic() =>
        AssertRejected("fn main() { missing(); }");

    [Fact]
    public void test_wrong_argument_count_when_called_returns_diagnostic() =>
        AssertRejected("fn add(a: int, b: int) -> int { return a + b; } fn main() { add(1); }");

    [Fact]
    public void test_wrong_argument_type_when_called_returns_diagnostic() =>
        AssertRejected("fn twice(value: int) -> int { return value * 2; } fn main() { twice(true); }");

    [Fact]
    public void test_duplicate_function_when_compiled_returns_diagnostic() =>
        AssertRejected("fn value() {} fn value() {}");

    [Fact]
    public void test_duplicate_parameter_when_compiled_returns_diagnostic() =>
        AssertRejected("fn value(a: int, a: int) {}");

    [Fact]
    public void test_duplicate_test_name_when_compiled_returns_diagnostic() =>
        AssertRejected("test \"same\" { assert true; } test \"same\" { assert true; }");

    [Fact]
    public void test_main_parameter_when_compiled_returns_diagnostic() =>
        AssertRejected("fn main(value: int) {}");

    [Fact]
    public void test_main_value_return_type_when_compiled_returns_diagnostic() =>
        AssertRejected("fn main() -> int { return 0; }");

    [Fact]
    public void test_nonboolean_condition_when_compiled_returns_diagnostic() =>
        AssertRejected("fn main() { if 1 {} }");

    [Fact]
    public void test_nonboolean_assertion_when_compiled_returns_diagnostic() =>
        AssertRejected("test \"wrong\" { assert 42; }");

    [Fact]
    public void test_assert_outside_test_when_compiled_returns_diagnostic() =>
        AssertRejected("fn main() { assert true; }");

    [Fact]
    public void test_return_inside_test_when_compiled_returns_diagnostic() =>
        AssertRejected("test \"wrong\" { return; }");

    [Fact]
    public void test_void_value_when_bound_returns_diagnostic() =>
        AssertRejected("fn empty() {} fn main() { let value = empty(); }");

    [Fact]
    public void test_print_nonstring_when_called_returns_diagnostic() =>
        AssertRejected("fn main() { print(42); }");

    [Fact]
    public void test_overlong_source_when_compiled_returns_diagnostic() =>
        AssertRejected("//" + new string('x', 65536) + "\nfn main() {}");

    [Fact]
    public void test_maximum_source_length_when_compiled_returns_success()
    {
        const string prefix = "fn main() {}//";
        AssertAccepted(prefix + new string('x', 65536 - prefix.Length));
    }

    [Fact]
    public async Task test_independent_compilations_when_concurrent_preserve_each_file_diagnostic()
    {
        var runs = Enumerable.Range(0, 16).Select(index => Task.Run(() => {
            var filePath = $"source-{index}.arven";
            AssertRejected("fn wrong() -> int { return true; }", filePath);
        }));
        await Task.WhenAll(runs);
    }

    [Fact]
    public void test_deep_parentheses_when_compiled_returns_diagnostic() =>
        AssertRejected("fn value() -> int { return " + new string('(', 256) + "1" + new string(')', 256) + "; }");

    [Fact]
    public void test_deep_left_expression_when_compiled_returns_diagnostic() =>
        AssertRejected("fn value() -> int { return " + string.Join(" + ", Enumerable.Repeat("1", 512)) + "; }");

    private static CompilationResult AssertAccepted(string source, string filePath = "example.arven")
    {
        var result = ArvenCompiler.Compile(source, filePath);
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Diagnostics.Select(d => $"{d.Code}: {d.Message}")));
        return result;
    }

    private static CompilationResult AssertRejected(string source, string filePath = "example.arven")
    {
        var result = ArvenCompiler.Compile(source, filePath);
        Assert.False(result.Succeeded);
        Assert.NotEmpty(result.Diagnostics);
        Assert.All(result.Diagnostics, diagnostic => {
            Assert.StartsWith("AV", diagnostic.Code);
            Assert.NotEqual("AV0000", diagnostic.Code);
            Assert.Equal(filePath, diagnostic.FilePath);
        });
        Assert.Null(result.BloodSource);
        return result;
    }
}
