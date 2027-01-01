namespace Arven.Compiler;

public static class Parser
{
    public const int MaximumNesting = 128;

    public static ParseResult Parse(IReadOnlyList<Token> tokens)
    {
        if (tokens is null || tokens.Count == 0 || tokens.Count > Lexer.MaximumTokens ||
            tokens.Any(t => t is null || t.Text is null || t.Span.Start < 0 || t.Span.Length < 0 || t.Span.Line < 1 || t.Span.Column < 1 ||
                (long)t.Span.Start + t.Span.Length > int.MaxValue) ||
            tokens[^1].Kind != TokenKind.End || tokens.Take(tokens.Count - 1).Any(t => t.Kind == TokenKind.End))
            return new(null, [new("AV1001", "Invalid or incomplete token stream.", new(0, 0, 1, 1))]);
        return new Reader(tokens).Run();
    }

    private sealed class ParseFailure(Diagnostic diagnostic) : Exception
    {
        public Diagnostic Diagnostic { get; } = diagnostic;
    }

    private sealed class Reader(IReadOnlyList<Token> tokens)
    {
        private readonly Dictionary<Expression, int> _expressionDepths = new(ReferenceEqualityComparer.Instance);
        private int _position;
        private int _nesting;

        public ParseResult Run()
        {
            try
            {
                var declarations = new List<Declaration>();
                while (!At(TokenKind.End)) declarations.Add(ParseDeclaration());
                if (declarations.Count == 0) Fail("Expected at least one function or test.");
                return new(new(declarations), []);
            }
            catch (ParseFailure failure) { return new(null, [failure.Diagnostic]); }
        }

        private Token Current => tokens[_position];
        private Token Previous => tokens[Math.Max(0, _position - 1)];
        private bool At(TokenKind kind) => Current.Kind == kind;
        private bool Match(TokenKind kind)
        {
            if (!At(kind)) return false;
            if (kind != TokenKind.End) _position++;
            return true;
        }
        private Token Expect(TokenKind kind, string message)
        {
            if (!Match(kind)) Fail(message);
            return Previous;
        }
        private void Fail(string message, string code = "AV1010") => throw new ParseFailure(new(code, message, Current.Span));
        private void Enter()
        {
            _nesting++;
            if (_nesting > MaximumNesting) Fail($"Nesting exceeds {MaximumNesting} levels.", "AV1011");
        }
        private static SourceSpan Cover(SourceSpan start, SourceSpan end) =>
            new(start.Start, Math.Max(start.Length, end.Start + end.Length - start.Start), start.Line, start.Column);

        private Declaration ParseDeclaration()
        {
            var start = Current.Span;
            if (Match(TokenKind.Test))
            {
                var name = Expect(TokenKind.String, "Expected a quoted test name.");
                var body = ParseBlock();
                return new TestDeclaration(name.Text, body, Cover(start, body.Span));
            }
            Expect(TokenKind.Fn, "Expected 'fn' or 'test'.");
            var functionName = Expect(TokenKind.Identifier, "Expected a function name.");
            Expect(TokenKind.LeftParen, "Expected '(' after function name.");
            var parameters = new List<Parameter>();
            if (!At(TokenKind.RightParen))
            {
                do
                {
                    var name = Expect(TokenKind.Identifier, "Expected a parameter name.");
                    Expect(TokenKind.Colon, "Expected ':' before parameter type.");
                    var type = ParseType();
                    parameters.Add(new(name.Text, type, Cover(name.Span, Previous.Span)));
                } while (Match(TokenKind.Comma));
            }
            Expect(TokenKind.RightParen, "Expected ')' after parameters.");
            var returnType = Match(TokenKind.Arrow) ? ParseType() : ArvenType.Void;
            var functionBody = ParseBlock();
            return new FunctionDeclaration(functionName.Text, parameters, returnType, functionBody, Cover(start, functionBody.Span));
        }

        private ArvenType ParseType()
        {
            var type = Current.Kind switch
            {
                TokenKind.IntType => ArvenType.Int, TokenKind.BoolType => ArvenType.Bool,
                TokenKind.StringType => ArvenType.String, TokenKind.VoidType => ArvenType.Void, _ => ArvenType.Error
            };
            if (type == ArvenType.Error) Fail("Expected type int, bool, string or void.");
            _position++;
            return type;
        }

        private BlockStatement ParseBlock()
        {
            Enter();
            var start = Expect(TokenKind.LeftBrace, "Expected '{'.").Span;
            var statements = new List<Statement>();
            while (!At(TokenKind.RightBrace) && !At(TokenKind.End)) statements.Add(ParseStatement());
            var end = Expect(TokenKind.RightBrace, "Expected '}' to close block.").Span;
            _nesting--;
            return new(statements, Cover(start, end));
        }

        private Statement ParseStatement()
        {
            if (At(TokenKind.LeftBrace)) return ParseBlock();
            var start = Current.Span;
            if (At(TokenKind.Let) || At(TokenKind.Var))
            {
                var mutable = Match(TokenKind.Var);
                if (!mutable) Expect(TokenKind.Let, "Expected variable declaration.");
                var name = Expect(TokenKind.Identifier, "Expected a variable name.");
                ArvenType? type = Match(TokenKind.Colon) ? ParseType() : null;
                Expect(TokenKind.Equal, "Expected '=' and an initializer.");
                var initializer = ParseExpression();
                var end = Expect(TokenKind.Semicolon, "Expected ';' after variable declaration.");
                return new VariableDeclaration(name.Text, type, mutable, initializer, Cover(start, end.Span));
            }
            if (Match(TokenKind.Return))
            {
                var value = At(TokenKind.Semicolon) ? null : ParseExpression();
                var end = Expect(TokenKind.Semicolon, "Expected ';' after return.");
                return new ReturnStatement(value, Cover(start, end.Span));
            }
            if (Match(TokenKind.If)) return ParseIf(start);
            if (Match(TokenKind.While))
            {
                var condition = ParseExpression();
                var body = ParseBlock();
                return new WhileStatement(condition, body, Cover(start, body.Span));
            }
            if (Match(TokenKind.Assert))
            {
                var condition = ParseExpression();
                var end = Expect(TokenKind.Semicolon, "Expected ';' after assertion.");
                return new AssertStatement(condition, Cover(start, end.Span));
            }
            if (At(TokenKind.Identifier) && tokens[_position + 1].Kind == TokenKind.Equal)
            {
                var name = Current.Text;
                _position += 2;
                var value = ParseExpression();
                var end = Expect(TokenKind.Semicolon, "Expected ';' after assignment.");
                return new AssignmentStatement(name, value, Cover(start, end.Span));
            }
            var expression = ParseExpression();
            var terminator = Expect(TokenKind.Semicolon, "Expected ';' after expression.");
            return new ExpressionStatement(expression, Cover(start, terminator.Span));
        }

        private IfStatement ParseIf(SourceSpan start)
        {
            Enter();
            var condition = ParseExpression();
            var then = ParseBlock();
            BlockStatement? alternative = null;
            if (Match(TokenKind.Else))
            {
                if (Match(TokenKind.If))
                {
                    var nested = ParseIf(Previous.Span);
                    alternative = new([nested], nested.Span);
                }
                else alternative = ParseBlock();
            }
            _nesting--;
            return new(condition, then, alternative, Cover(start, alternative?.Span ?? then.Span));
        }

        private Expression ParseExpression(int minimumPrecedence = 1)
        {
            Enter();
            var left = ParseUnary();
            while (Precedence(Current.Kind) >= minimumPrecedence)
            {
                var operation = Current;
                _position++;
                var right = ParseExpression(Precedence(operation.Kind) + 1);
                left = Track(new BinaryExpression(left, operation.Text, right, Cover(left.Span, right.Span)),
                    Math.Max(_expressionDepths[left], _expressionDepths[right]) + 1);
            }
            _nesting--;
            return left;
        }

        private Expression ParseUnary()
        {
            if (At(TokenKind.Minus) || At(TokenKind.Bang))
            {
                Enter();
                var operation = Current;
                _position++;
                var operand = ParseUnary();
                _nesting--;
                return Track(new UnaryExpression(operation.Text, operand, Cover(operation.Span, operand.Span)), _expressionDepths[operand] + 1);
            }
            return ParsePrimary();
        }

        private Expression ParsePrimary()
        {
            var token = Current;
            if (Match(TokenKind.Integer)) return Track(new IntegerLiteral(token.Text, token.Span), 1);
            if (Match(TokenKind.String)) return Track(new StringLiteral(token.Text, token.Span), 1);
            if (Match(TokenKind.True)) return Track(new BooleanLiteral(true, token.Span), 1);
            if (Match(TokenKind.False)) return Track(new BooleanLiteral(false, token.Span), 1);
            if (Match(TokenKind.Identifier))
            {
                if (!Match(TokenKind.LeftParen)) return Track(new NameExpression(token.Text, token.Span), 1);
                var arguments = new List<Expression>();
                if (!At(TokenKind.RightParen))
                {
                    do { arguments.Add(ParseExpression()); } while (Match(TokenKind.Comma));
                }
                var end = Expect(TokenKind.RightParen, "Expected ')' after arguments.");
                return Track(new CallExpression(token.Text, arguments, Cover(token.Span, end.Span)),
                    arguments.Count == 0 ? 1 : arguments.Max(a => _expressionDepths[a]) + 1);
            }
            if (Match(TokenKind.LeftParen))
            {
                var expression = ParseExpression();
                Expect(TokenKind.RightParen, "Expected ')' after expression.");
                return expression;
            }
            Fail("Expected an expression.");
            throw new InvalidOperationException("Unreachable parser state.");
        }

        private T Track<T>(T expression, int depth) where T : Expression
        {
            if (depth > MaximumNesting) Fail($"Expression depth exceeds {MaximumNesting} levels.", "AV1011");
            _expressionDepths.Add(expression, depth);
            return expression;
        }

        private static int Precedence(TokenKind kind) => kind switch
        {
            TokenKind.OrOr => 1, TokenKind.AndAnd => 2,
            TokenKind.EqualEqual or TokenKind.BangEqual => 3,
            TokenKind.Less or TokenKind.LessEqual or TokenKind.Greater or TokenKind.GreaterEqual => 4,
            TokenKind.Plus or TokenKind.Minus => 5, TokenKind.Star or TokenKind.Slash or TokenKind.Percent => 6, _ => 0
        };
    }
}
