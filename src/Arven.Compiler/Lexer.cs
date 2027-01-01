using System.Text;

namespace Arven.Compiler;

public static class Lexer
{
    public const int MaximumSourceLength = 65_536;
    public const int MaximumTokens = 16_384;

    public static LexResult Tokenize(string source)
    {
        if (source is null) return new([], [new("AV1000", "Source cannot be null.", new(0, 0, 1, 1))]);
        if (source.Length > MaximumSourceLength)
            return new([], [new("AV1000", $"Source exceeds {MaximumSourceLength} UTF-16 code units.", new(0, 0, 1, 1))]);
        return new Scanner(source).Run();
    }

    private sealed class Scanner(string source)
    {
        private readonly List<Token> _tokens = [];
        private readonly List<Diagnostic> _diagnostics = [];
        private int _position;
        private int _line = 1;
        private int _column = 1;

        public LexResult Run()
        {
            if (source.StartsWith('\uFEFF')) Advance();
            while (_position < source.Length && _diagnostics.Count == 0)
            {
                var c = Current;
                if (c is ' ' or '\t' or '\r' or '\n') { Advance(); continue; }
                if (c == '/' && Peek(1) == '/') { ReadComment(); continue; }
                var start = _position;
                var line = _line;
                var column = _column;
                if (IsIdentifierStart(c))
                {
                    Advance();
                    while (IsIdentifierPart(Current)) Advance();
                    var word = source[start.._position];
                    Add(Keyword(word), word, start, line, column);
                }
                else if (IsDigit(c))
                {
                    do { Advance(); } while (IsDigit(Current));
                    Add(TokenKind.Integer, source[start.._position], start, line, column);
                }
                else if (c == '"') ReadString(start, line, column);
                else ReadPunctuation(start, line, column);
            }
            _tokens.Add(new(TokenKind.End, "", new(_position, 0, _line, _column)));
            return new(_tokens, _diagnostics);
        }

        private char Current => Peek(0);
        private char Peek(int offset) => _position + offset < source.Length ? source[_position + offset] : '\0';

        private char Advance()
        {
            var c = source[_position++];
            if (c == '\r')
            {
                if (_position < source.Length && source[_position] == '\n') _position++;
                _line++;
                _column = 1;
            }
            else if (c == '\n') { _line++; _column = 1; }
            else _column++;
            return c;
        }

        private void ReadComment()
        {
            Advance();
            Advance();
            while (_position < source.Length && Current is not '\r' and not '\n')
            {
                if (char.IsControl(Current) && Current != '\t') { BadCharacter(); return; }
                if (!ConsumeUnicodeScalar(null)) return;
            }
        }

        private void ReadString(int start, int line, int column)
        {
            Advance();
            var value = new StringBuilder();
            while (_position < source.Length)
            {
                var c = Current;
                if (c == '"')
                {
                    Advance();
                    Add(TokenKind.String, value.ToString(), start, line, column);
                    return;
                }
                if (c is '\r' or '\n')
                {
                    Error("AV1003", "String literals cannot contain raw line breaks.", start, line, column);
                    return;
                }
                if (c == '\\')
                {
                    Advance();
                    if (_position == source.Length) break;
                    var escapeStart = _position;
                    var escapeColumn = _column;
                    var escaped = Current switch
                    {
                        'n' => '\n', 'r' => '\r', 't' => '\t', '\\' => '\\', '"' => '"', _ => '\0'
                    };
                    if (escaped == '\0')
                    {
                        Error("AV1004", "Unsupported escape; use \\n, \\r, \\t, \\\\ or \\\".", escapeStart, _line, escapeColumn);
                        return;
                    }
                    Advance();
                    value.Append(escaped);
                }
                else
                {
                    if (char.IsControl(c)) { BadCharacter(); return; }
                    if (!ConsumeUnicodeScalar(value)) return;
                }
            }
            Error("AV1003", "Unterminated string literal.", start, line, column);
        }

        private bool ConsumeUnicodeScalar(StringBuilder? value)
        {
            var c = Current;
            if (char.IsHighSurrogate(c))
            {
                if (!char.IsLowSurrogate(Peek(1))) { BadCharacter(); return false; }
                var high = Advance();
                var low = Advance();
                value?.Append(high);
                value?.Append(low);
                return true;
            }
            if (char.IsLowSurrogate(c)) { BadCharacter(); return false; }
            if (value is null) Advance(); else value.Append(Advance());
            return true;
        }

        private void ReadPunctuation(int start, int line, int column)
        {
            var c = Current;
            var next = Peek(1);
            var pair = (c, next) switch
            {
                ('-', '>') => TokenKind.Arrow, ('=', '=') => TokenKind.EqualEqual,
                ('!', '=') => TokenKind.BangEqual, ('<', '=') => TokenKind.LessEqual,
                ('>', '=') => TokenKind.GreaterEqual, ('&', '&') => TokenKind.AndAnd,
                ('|', '|') => TokenKind.OrOr, _ => TokenKind.End
            };
            if (pair != TokenKind.End)
            {
                Advance();
                Advance();
                Add(pair, source[start.._position], start, line, column);
                return;
            }
            var single = c switch
            {
                '(' => TokenKind.LeftParen, ')' => TokenKind.RightParen, '{' => TokenKind.LeftBrace,
                '}' => TokenKind.RightBrace, ',' => TokenKind.Comma, ':' => TokenKind.Colon,
                ';' => TokenKind.Semicolon, '+' => TokenKind.Plus, '-' => TokenKind.Minus,
                '*' => TokenKind.Star, '/' => TokenKind.Slash, '%' => TokenKind.Percent,
                '!' => TokenKind.Bang, '=' => TokenKind.Equal, '<' => TokenKind.Less,
                '>' => TokenKind.Greater, _ => TokenKind.End
            };
            if (single == TokenKind.End) { BadCharacter(); return; }
            Advance();
            Add(single, source[start.._position], start, line, column);
        }

        private void Add(TokenKind kind, string text, int start, int line, int column)
        {
            if (_tokens.Count >= MaximumTokens - 1)
                Error("AV1005", $"Source exceeds {MaximumTokens - 1} tokens.", start, line, column);
            else _tokens.Add(new(kind, text, new(start, _position - start, line, column)));
        }

        private void BadCharacter() => Error("AV1002", $"Unexpected character U+{(int)Current:X4}.", _position, _line, _column);
        private void Error(string code, string message, int start, int line, int column) =>
            _diagnostics.Add(new(code, message, new(start, Math.Max(1, _position - start), line, column)));
        private static bool IsDigit(char c) => c is >= '0' and <= '9';
        private static bool IsIdentifierStart(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_';
        private static bool IsIdentifierPart(char c) => IsIdentifierStart(c) || IsDigit(c);
        private static TokenKind Keyword(string word) => word switch
        {
            "fn" => TokenKind.Fn, "let" => TokenKind.Let, "var" => TokenKind.Var, "return" => TokenKind.Return,
            "if" => TokenKind.If, "else" => TokenKind.Else, "while" => TokenKind.While, "test" => TokenKind.Test,
            "assert" => TokenKind.Assert, "true" => TokenKind.True, "false" => TokenKind.False,
            "int" => TokenKind.IntType, "bool" => TokenKind.BoolType, "string" => TokenKind.StringType,
            "void" => TokenKind.VoidType, _ => TokenKind.Identifier
        };
    }
}
