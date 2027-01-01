namespace Arven.Compiler;

public static class ArvenCompiler
{
    public static CompilationResult Compile(string source, string filePath = "<memory>")
    {
        var lexed = Lexer.Tokenize(source);
        if (lexed.Diagnostics.Count != 0) return Failure(null, lexed.Diagnostics);
        var parsed = Parser.Parse(lexed.Tokens);
        if (parsed.Diagnostics.Count != 0 || parsed.Tree is null) return Failure(parsed.Tree, parsed.Diagnostics);
        var semantics = SemanticAnalyzer.Analyze(parsed.Tree);
        if (semantics.Diagnostics.Count != 0) return Failure(parsed.Tree, semantics.Diagnostics);
        var generated = BloodEmitter.Emit(parsed.Tree, semantics);
        return new(parsed.Tree, generated.BloodSource, [], generated.Mappings);

        CompilationResult Failure(SyntaxTree? tree, IReadOnlyList<Diagnostic> diagnostics) =>
            new(tree, null, diagnostics.Select(d => d with { FilePath = filePath }).ToArray(), []);
    }
}
