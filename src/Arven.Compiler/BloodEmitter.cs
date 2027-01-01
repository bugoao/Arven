using System.Globalization;
using System.Numerics;
using System.Text;

namespace Arven.Compiler;

public static class BloodEmitter
{
    public static GeneratedCode Emit(SyntaxTree tree, SemanticResult semantics) => new Emitter(tree, semantics).Run();

    private sealed class Emitter(SyntaxTree tree, SemanticResult semantics)
    {
        private readonly StringBuilder output = new();
        private readonly List<SourceMapping> mappings = [];
        private int line = 1;
        private int indent;

        public GeneratedCode Run()
        {
            Write("namespace arven_program", new(0, 0, 1, 1));
            Write("", new(0, 0, 1, 1));
            foreach (var declaration in tree.Declarations)
            {
                if (declaration is FunctionDeclaration fn)
                {
                    var parameters = string.Join(", ", fn.Parameters.Select(p => $"{Variable(p.Name)}: {Type(p.Type)}"));
                    var result = fn.ReturnType == ArvenType.Void ? "" : " -> " + Type(fn.ReturnType);
                    Write($"priv fn {Function(fn.Name)}({parameters}){result}{Effects(fn.Name)} {{", fn.Span);
                    indent++;
                    Statements(fn.Body);
                    indent--;
                    Write("}", fn.Span);
                }
                else if (declaration is TestDeclaration test)
                {
                    var provider = semantics.IoFunctions.Contains("$test:" + test.Name) ? " provide { std.sys.Stdio.Null }" : "";
                    Write($"test {Quote("Arven test: " + test.Name)}{provider} {{", test.Span);
                    indent++;
                    Statements(test.Body);
                    indent--;
                    Write("}", test.Span);
                }
                Write("", declaration.Span);
            }
            if (tree.Declarations.OfType<FunctionDeclaration>().FirstOrDefault(f => f.Name == "main") is { } main)
            {
                Write($"pub fn main(){Effects(main.Name)} {{", main.Span);
                indent++;
                Write(Function(main.Name) + "()" + (semantics.IoFunctions.Contains(main.Name) ? "?" : ""), main.Span);
                indent--;
                Write("}", main.Span);
            }
            return new(output.ToString(), mappings);
        }

        private string Effects(string name) => semantics.IoFunctions.Contains(name) ? " needs { std.sys.Stdio } fails { std.sys.IoError }" : "";
        private void Statements(BlockStatement block)
        {
            foreach (var statement in block.Statements) Statement(statement);
        }
        private void Statement(Statement statement)
        {
            switch (statement)
            {
                case BlockStatement block:
                    Write("{", block.Span); indent++; Statements(block); indent--; Write("}", block.Span);
                    break;
                case VariableDeclaration variable:
                    var type = variable.DeclaredType ?? semantics.ExpressionTypes[variable.Initializer];
                    Write($"let {Variable(variable.Name)}: {Type(type)} = {Owned(variable.Initializer)}", variable.Span);
                    break;
                case AssignmentStatement assignment:
                    Write($"{Variable(assignment.Name)} = {Owned(assignment.Value)}", assignment.Span);
                    break;
                case ReturnStatement ret:
                    Write(ret.Value is null ? "return" : "return " + Owned(ret.Value), ret.Span);
                    break;
                case AssertStatement assertion:
                    Write("assert " + Expr(assertion.Condition), assertion.Span);
                    break;
                case ExpressionStatement { Expression: CallExpression { Name: "print" } print }:
                    Write("std.sys.Stdio.write_out(" + Expr(print.Arguments[0]) + ")?", statement.Span);
                    Write("std.sys.Stdio.write_out(\"\\n\")?", statement.Span);
                    break;
                case ExpressionStatement expression:
                    Write((semantics.ExpressionTypes[expression.Expression] == ArvenType.Void ? "" : "let _ = ") + Expr(expression.Expression), expression.Span);
                    break;
                case IfStatement conditional:
                    Write("if (" + Expr(conditional.Condition) + ") {", conditional.Span);
                    indent++; Statements(conditional.Then); indent--;
                    if (conditional.Else is null) Write("}", conditional.Span);
                    else { Write("} else {", conditional.Span); indent++; Statements(conditional.Else); indent--; Write("}", conditional.Span); }
                    break;
                case WhileStatement loop:
                    Write("while (" + Expr(loop.Condition) + ") {", loop.Span);
                    indent++; Statements(loop.Body); indent--; Write("}", loop.Span);
                    break;
                default: throw new InvalidOperationException("Unknown statement node.");
            }
        }
        private string Owned(Expression expression) => semantics.ExpressionTypes[expression] == ArvenType.String ? "(" + Expr(expression) + ").clone()" : Expr(expression);
        private string Expr(Expression expression) => expression switch
        {
            IntegerLiteral literal => BigInteger.Parse(literal.Text, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture) + "i64",
            BooleanLiteral literal => literal.Value ? "true" : "false",
            StringLiteral literal => Quote(literal.Value),
            NameExpression name => Variable(name.Name),
            UnaryExpression { Operator: "-", Operand: IntegerLiteral literal } when BigInteger.Parse(literal.Text, CultureInfo.InvariantCulture) == (BigInteger)long.MaxValue + 1 => "std.i64.MIN",
            UnaryExpression unary => "(" + unary.Operator + Expr(unary.Operand) + ")",
            BinaryExpression binary => "(" + Expr(binary.Left) + " " + binary.Operator + " " + Expr(binary.Right) + ")",
            CallExpression call => Function(call.Name) + "(" + string.Join(", ", call.Arguments.Select(Expr)) + ")" + (semantics.IoFunctions.Contains(call.Name) ? "?" : ""),
            _ => throw new InvalidOperationException("Unknown expression node.")
        };
        private static string Type(ArvenType type) => type switch { ArvenType.Int => "i64", ArvenType.Bool => "bool", ArvenType.String => "str", _ => throw new InvalidOperationException("A value requires a concrete type.") };
        private static string Function(string name) => "av_fn_" + name;
        private static string Variable(string name) => "av_v_" + name;
        private static string Quote(string value)
        {
            var result = new StringBuilder("\"");
            foreach (var c in value) result.Append(c switch { '\\' => "\\\\", '"' => "\\\"", '\n' => "\\n", '\r' => "\\r", '\t' => "\\t", '$' => "$$", _ => c.ToString() });
            return result.Append('"').ToString();
        }
        private void Write(string text, SourceSpan span)
        {
            output.Append(' ', indent * 4).Append(text).Append('\n');
            mappings.Add(new(line++, span));
        }
    }
}
