namespace Arven.Compiler;

public readonly record struct SourceSpan(int Start, int Length, int Line, int Column);
public sealed record Diagnostic(string Code, string Message, SourceSpan Span, string FilePath = "");
public enum ArvenType { Error, Void, Int, Bool, String }

public enum TokenKind
{
    End, Identifier, Integer, String, Fn, Let, Var, Return, If, Else, While, Test, Assert,
    True, False, IntType, BoolType, StringType, VoidType,
    LeftParen, RightParen, LeftBrace, RightBrace, Comma, Colon, Semicolon, Arrow,
    Plus, Minus, Star, Slash, Percent, Bang, Equal, EqualEqual, BangEqual,
    Less, LessEqual, Greater, GreaterEqual, AndAnd, OrOr
}
public sealed record Token(TokenKind Kind, string Text, SourceSpan Span);
public sealed record LexResult(IReadOnlyList<Token> Tokens, IReadOnlyList<Diagnostic> Diagnostics);
public sealed record ParseResult(SyntaxTree? Tree, IReadOnlyList<Diagnostic> Diagnostics);

public abstract record Node(SourceSpan Span);
public sealed record SyntaxTree(IReadOnlyList<Declaration> Declarations);
public abstract record Declaration(SourceSpan Span) : Node(Span);
public sealed record Parameter(string Name, ArvenType Type, SourceSpan Span) : Node(Span);
public sealed record FunctionDeclaration(string Name, IReadOnlyList<Parameter> Parameters, ArvenType ReturnType, BlockStatement Body, SourceSpan Span) : Declaration(Span);
public sealed record TestDeclaration(string Name, BlockStatement Body, SourceSpan Span) : Declaration(Span);

public abstract record Statement(SourceSpan Span) : Node(Span);
public sealed record BlockStatement(IReadOnlyList<Statement> Statements, SourceSpan Span) : Statement(Span);
public sealed record VariableDeclaration(string Name, ArvenType? DeclaredType, bool Mutable, Expression Initializer, SourceSpan Span) : Statement(Span);
public sealed record AssignmentStatement(string Name, Expression Value, SourceSpan Span) : Statement(Span);
public sealed record ReturnStatement(Expression? Value, SourceSpan Span) : Statement(Span);
public sealed record IfStatement(Expression Condition, BlockStatement Then, BlockStatement? Else, SourceSpan Span) : Statement(Span);
public sealed record WhileStatement(Expression Condition, BlockStatement Body, SourceSpan Span) : Statement(Span);
public sealed record AssertStatement(Expression Condition, SourceSpan Span) : Statement(Span);
public sealed record ExpressionStatement(Expression Expression, SourceSpan Span) : Statement(Span);

public abstract record Expression(SourceSpan Span) : Node(Span);
public sealed record IntegerLiteral(string Text, SourceSpan Span) : Expression(Span);
public sealed record BooleanLiteral(bool Value, SourceSpan Span) : Expression(Span);
public sealed record StringLiteral(string Value, SourceSpan Span) : Expression(Span);
public sealed record NameExpression(string Name, SourceSpan Span) : Expression(Span);
public sealed record UnaryExpression(string Operator, Expression Operand, SourceSpan Span) : Expression(Span);
public sealed record BinaryExpression(Expression Left, string Operator, Expression Right, SourceSpan Span) : Expression(Span);
public sealed record CallExpression(string Name, IReadOnlyList<Expression> Arguments, SourceSpan Span) : Expression(Span);

public sealed record SemanticResult(IReadOnlyList<Diagnostic> Diagnostics, IReadOnlySet<string> IoFunctions, IReadOnlyDictionary<Expression, ArvenType> ExpressionTypes);
public sealed record SourceMapping(int GeneratedLine, SourceSpan OriginalSpan);
public sealed record GeneratedCode(string BloodSource, IReadOnlyList<SourceMapping> Mappings);
public sealed record CompilationResult(SyntaxTree? Tree, string? BloodSource, IReadOnlyList<Diagnostic> Diagnostics, IReadOnlyList<SourceMapping> Mappings)
{
    public bool Succeeded => BloodSource is not null && Diagnostics.Count == 0;
}
