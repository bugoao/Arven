using System.Globalization;
using System.Numerics;

namespace Arven.Compiler;

public static class SemanticAnalyzer
{
    public static SemanticResult Analyze(SyntaxTree tree) => new Analyzer(tree).Run();

    private sealed record Variable(ArvenType Type, bool Mutable);

    private sealed class Analyzer(SyntaxTree tree)
    {
        private readonly List<Diagnostic> diagnostics = [];
        private readonly Dictionary<string, FunctionDeclaration> functions = new(StringComparer.Ordinal);
        private readonly Dictionary<Expression, ArvenType> types = new(ReferenceEqualityComparer.Instance);
        private readonly List<Dictionary<string, Variable>> scopes = [];
        private readonly Dictionary<string, HashSet<string>> calls = new(StringComparer.Ordinal);
        private readonly HashSet<string> ioFunctions = new(StringComparer.Ordinal);
        private FunctionDeclaration? function;
        private bool inTest;
        private string owner = "";

        public SemanticResult Run()
        {
            var testNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var declaration in tree.Declarations)
            {
                if (declaration is FunctionDeclaration fn)
                {
                    if (fn.Name == "print") Error("AV2001", "'print' is a built-in function.", fn.Span);
                    if (!functions.TryAdd(fn.Name, fn)) Error("AV2001", $"Function '{fn.Name}' is already declared.", fn.Span);
                    if (fn.Name == "main" && (fn.Parameters.Count != 0 || fn.ReturnType != ArvenType.Void))
                        Error("AV2002", "main must have no parameters and return void.", fn.Span);
                }
                else if (declaration is TestDeclaration test)
                {
                    if (string.IsNullOrWhiteSpace(test.Name) || test.Name.Any(char.IsControl))
                        Error("AV2018", "A test name must contain visible text and no control characters.", test.Span);
                    if (!testNames.Add(test.Name)) Error("AV2001", $"Test '{test.Name}' is already declared.", test.Span);
                }
            }
            foreach (var declaration in tree.Declarations)
            {
                scopes.Clear();
                scopes.Add(new(StringComparer.Ordinal));
                if (declaration is FunctionDeclaration fn)
                {
                    function = fn;
                    inTest = false;
                    owner = fn.Name;
                    calls.TryAdd(owner, new(StringComparer.Ordinal));
                    foreach (var parameter in fn.Parameters)
                    {
                        if (parameter.Type == ArvenType.Void) Error("AV2003", "A parameter cannot have type void.", parameter.Span);
                        Declare(parameter.Name, new(parameter.Type, false), parameter.Span);
                    }
                    var returns = Block(fn.Body, 0);
                    if (fn.ReturnType != ArvenType.Void && !returns)
                        Error("AV2004", $"Function '{fn.Name}' must return a value on every path.", fn.Span);
                }
                else if (declaration is TestDeclaration test)
                {
                    function = null;
                    inTest = true;
                    owner = "$test:" + test.Name;
                    calls.TryAdd(owner, new(StringComparer.Ordinal));
                    Block(test.Body, 0);
                }
            }
            var changed = true;
            while (changed)
            {
                changed = false;
                foreach (var pair in calls)
                    if (!ioFunctions.Contains(pair.Key) && pair.Value.Any(ioFunctions.Contains))
                        changed |= ioFunctions.Add(pair.Key);
            }
            return new(diagnostics, ioFunctions, types);
        }

        private bool Block(BlockStatement block, int depth)
        {
            if (depth > 128) { Error("AV2020", "Statement nesting exceeds 128 levels.", block.Span); return false; }
            scopes.Add(new(StringComparer.Ordinal));
            var returns = false;
            foreach (var statement in block.Statements)
            {
                if (returns) Error("AV2005", "This statement is unreachable.", statement.Span);
                returns |= Statement(statement, depth + 1);
            }
            scopes.RemoveAt(scopes.Count - 1);
            return returns;
        }

        private bool Statement(Statement statement, int depth)
        {
            switch (statement)
            {
                case BlockStatement block: return Block(block, depth);
                case VariableDeclaration variable:
                {
                    var actual = Expr(variable.Initializer, 0);
                    var type = variable.DeclaredType ?? actual;
                    if (type == ArvenType.Void || actual == ArvenType.Void) Error("AV2006", "A variable must contain a value; void is not a value type.", variable.Span);
                    Match(type, actual, variable.Initializer.Span);
                    Declare(variable.Name, new(type, variable.Mutable), variable.Span);
                    return false;
                }
                case AssignmentStatement assignment:
                {
                    var actual = Expr(assignment.Value, 0);
                    var variable = Find(assignment.Name);
                    if (variable is null) Error("AV2007", $"Unknown variable '{assignment.Name}'.", assignment.Span);
                    else
                    {
                        if (!variable.Mutable) Error("AV2008", $"'{assignment.Name}' is immutable; use var to allow assignment.", assignment.Span);
                        Match(variable.Type, actual, assignment.Value.Span);
                    }
                    return false;
                }
                case ReturnStatement ret:
                {
                    var actual = ret.Value is null ? ArvenType.Void : Expr(ret.Value, 0);
                    if (inTest) Error("AV2009", "return is not permitted in a test.", ret.Span);
                    else if (ret.Value is not null && function!.ReturnType == ArvenType.Void)
                        Error("AV2017", "A void function must use return without a value.", ret.Span);
                    else Match(function!.ReturnType, actual, ret.Span);
                    return true;
                }
                case IfStatement conditional:
                    Match(ArvenType.Bool, Expr(conditional.Condition, 0), conditional.Condition.Span);
                    var thenReturns = Block(conditional.Then, depth);
                    var elseReturns = conditional.Else is not null && Block(conditional.Else, depth);
                    return thenReturns && elseReturns;
                case WhileStatement loop:
                    Match(ArvenType.Bool, Expr(loop.Condition, 0), loop.Condition.Span);
                    Block(loop.Body, depth);
                    return false;
                case AssertStatement assertion:
                    if (!inTest) Error("AV2010", "assert is permitted only inside a test.", assertion.Span);
                    Match(ArvenType.Bool, Expr(assertion.Condition, 0), assertion.Condition.Span);
                    return false;
                case ExpressionStatement expression:
                    Expr(expression.Expression, 0);
                    if (expression.Expression is not CallExpression) Error("AV2011", "Only a function call may be used as an expression statement.", expression.Span);
                    return false;
                default: throw new InvalidOperationException("Unknown statement node.");
            }
        }

        private ArvenType Expr(Expression expression, int depth)
        {
            if (depth > 128) { Error("AV2020", "Expression nesting exceeds 128 levels.", expression.Span); return ArvenType.Error; }
            ArvenType type;
            switch (expression)
            {
                case IntegerLiteral literal:
                    type = Integer(literal, false);
                    break;
                case BooleanLiteral: type = ArvenType.Bool; break;
                case StringLiteral: type = ArvenType.String; break;
                case NameExpression name:
                    var variable = Find(name.Name);
                    if (variable is null) { Error("AV2007", $"Unknown variable '{name.Name}'.", name.Span); type = ArvenType.Error; }
                    else type = variable.Type;
                    break;
                case UnaryExpression unary:
                    var operand = unary is { Operator: "-", Operand: IntegerLiteral integer } ? Integer(integer, true) : Expr(unary.Operand, depth + 1);
                    var required = unary.Operator == "!" ? ArvenType.Bool : ArvenType.Int;
                    Match(required, operand, unary.Span);
                    type = required;
                    break;
                case BinaryExpression binary:
                    var left = Expr(binary.Left, depth + 1);
                    var right = Expr(binary.Right, depth + 1);
                    if (binary.Operator is "&&" or "||")
                    {
                        Match(ArvenType.Bool, left, binary.Left.Span);
                        Match(ArvenType.Bool, right, binary.Right.Span);
                        type = ArvenType.Bool;
                    }
                    else if (binary.Operator is "==" or "!=")
                    {
                        if (left == ArvenType.Void || right == ArvenType.Void) Error("AV2012", "void values cannot be compared.", binary.Span);
                        Match(left, right, binary.Span);
                        type = ArvenType.Bool;
                    }
                    else
                    {
                        Match(ArvenType.Int, left, binary.Left.Span);
                        Match(ArvenType.Int, right, binary.Right.Span);
                        type = binary.Operator is "<" or "<=" or ">" or ">=" ? ArvenType.Bool : ArvenType.Int;
                    }
                    break;
                case CallExpression call:
                    var arguments = call.Arguments.Select(a => Expr(a, depth + 1)).ToArray();
                    if (call.Name == "print")
                    {
                        ioFunctions.Add(owner);
                        if (arguments.Length != 1) Error("AV2013", "print expects exactly one string argument.", call.Span);
                        else Match(ArvenType.String, arguments[0], call.Arguments[0].Span);
                        type = ArvenType.Void;
                    }
                    else if (!functions.TryGetValue(call.Name, out var target))
                    {
                        Error("AV2014", $"Unknown function '{call.Name}'.", call.Span);
                        type = ArvenType.Error;
                    }
                    else
                    {
                        calls[owner].Add(call.Name);
                        if (arguments.Length != target.Parameters.Count) Error("AV2013", $"Function '{call.Name}' expects {target.Parameters.Count} arguments, got {arguments.Length}.", call.Span);
                        for (var i = 0; i < Math.Min(arguments.Length, target.Parameters.Count); i++) Match(target.Parameters[i].Type, arguments[i], call.Arguments[i].Span);
                        type = target.ReturnType;
                    }
                    break;
                default: throw new InvalidOperationException("Unknown expression node.");
            }
            types[expression] = type;
            return type;
        }

        private ArvenType Integer(IntegerLiteral literal, bool negated)
        {
            if (!BigInteger.TryParse(literal.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value < 0 || value > (BigInteger)long.MaxValue + (negated ? 1 : 0))
                Error("AV2015", "Integer literal is outside the signed 64-bit range.", literal.Span);
            types[literal] = ArvenType.Int;
            return ArvenType.Int;
        }

        private void Declare(string name, Variable variable, SourceSpan span)
        {
            if (Find(name) is not null) Error("AV2016", $"Variable '{name}' is already visible; shadowing is not supported.", span);
            else scopes[^1].Add(name, variable);
        }
        private Variable? Find(string name)
        {
            for (var i = scopes.Count - 1; i >= 0; i--) if (scopes[i].TryGetValue(name, out var value)) return value;
            return null;
        }
        private void Match(ArvenType expected, ArvenType actual, SourceSpan span)
        {
            if (expected != ArvenType.Error && actual != ArvenType.Error && expected != actual)
                Error("AV2017", $"Expected {TypeName(expected)}, found {TypeName(actual)}.", span);
        }
        private static string TypeName(ArvenType type) => type switch { ArvenType.Int => "int", ArvenType.Bool => "bool", ArvenType.String => "string", ArvenType.Void => "void", _ => "<error>" };
        private void Error(string code, string message, SourceSpan span) => diagnostics.Add(new(code, message, span));
    }
}
