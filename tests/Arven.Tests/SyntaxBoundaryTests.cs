using Arven.Compiler;

namespace Arven.Tests;

public sealed class SyntaxBoundaryTests
{
    [Fact]
    public void test_parser_when_token_stream_empty_returns_diagnostic()
    {
        var result = Parser.Parse([]);
        Assert.Null(result.Tree);
        Assert.NotEmpty(result.Diagnostics);
    }

    [Fact]
    public void test_parser_when_end_token_missing_returns_diagnostic()
    {
        var result = Parser.Parse([new Token(TokenKind.Fn, "fn", new(0, 2, 1, 1))]);
        Assert.Null(result.Tree);
        Assert.NotEmpty(result.Diagnostics);
    }

    [Fact]
    public void test_parser_when_token_span_invalid_returns_diagnostic()
    {
        var result = Parser.Parse([new Token(TokenKind.End, "", new(-1, 0, 1, 1))]);
        Assert.Null(result.Tree);
        Assert.NotEmpty(result.Diagnostics);
    }

    [Fact]
    public void test_lexer_when_crlf_precedes_identifier_returns_one_line_advance()
    {
        var result = Lexer.Tokenize("// 中文\r\nfn main() {}");
        Assert.Empty(result.Diagnostics);
        Assert.Equal(2, result.Tokens[0].Span.Line);
        Assert.Equal(1, result.Tokens[0].Span.Column);
    }
}
