using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Arven.Compiler;

namespace Arven.Cli;

internal static class Program
{
    private const string Version = "0.1.0-dev";
    private const string BloodVersion = "0.0.30";
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var json = args.Contains("--json", StringComparer.Ordinal);
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += handler;
        try {
            var options = Options.Parse(args);
            if (options.Command == "help") { Help(); return 0; }
            if (options.Command == "version") return Report(options, true, [], null, new { version = Version, bloodVersion = BloodVersion });
            if (options.Command == "new") return Create(options);
            if (options.Command == "doctor") return await Doctor(options, cancellation.Token);
            return await CompileAndExecute(options, cancellation.Token);
        }
        catch (CliException exception) { return Error(json, exception.Code, exception.Message, 2); }
        catch (DecoderFallbackException) { return Error(json, "AV3003", "Source must be valid UTF-8.", 1); }
        catch (OperationCanceledException) { return Error(json, "AV4008", "Command cancelled.", 130); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception or ArgumentException or NotSupportedException) {
            return Error(json, "AV4000", exception.Message, 2);
        }
        finally { Console.CancelKeyPress -= handler; }
    }

    private static async Task<int> CompileAndExecute(Options options, CancellationToken cancellation)
    {
        var source = Path.GetFullPath(options.Operand ?? "main.arven");
        if (Directory.Exists(source)) source = Path.Combine(source, "main.arven");
        if (!Path.GetExtension(source).Equals(".arven", StringComparison.OrdinalIgnoreCase))
            throw new CliException("AV3000", "Arven source files must use the .arven extension.");
        var info = new FileInfo(source);
        if (!info.Exists) throw new CliException("AV3001", $"Source file does not exist: {source}");
        if (info.Length > 262_144) throw new CliException("AV3002", "Source file exceeds the 256 KiB UTF-8 limit.");
        var bytes = await File.ReadAllBytesAsync(source, cancellation);
        if (bytes.Length > 262_144) throw new CliException("AV3002", "Source file exceeds the 256 KiB UTF-8 limit.");
        var offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        var text = new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset);
        var compiled = ArvenCompiler.Compile(text, source);
        if (!compiled.Succeeded) return Report(options, false, compiled.Diagnostics, source, null, exit: 1);
        if (options.Command is "build" or "run" && !compiled.Tree!.Declarations.OfType<FunctionDeclaration>().Any(f => f.Name == "main"))
            return Report(options, false, [new("AV3004", "A main() function is required to build or run a program.", new(0, 0, 1, 1), source)], source, null, exit: 1);
        if (options.Command == "test" && !compiled.Tree!.Declarations.OfType<TestDeclaration>().Any())
            return Report(options, false, [new("AV3005", "No test blocks were found.", new(0, 0, 1, 1), source)], source, null, exit: 1);

        using var workspace = Workspace.Open(source, options.Command == "emit" ? options.Output : null);
        workspace.Write(compiled, source);
        if (options.Command == "emit")
            return Report(options, true, [], source, new { directory = workspace.DirectoryPath, bloodVersion = BloodVersion }, message: $"Generated Blood package: {workspace.DirectoryPath}");
        var executable = ResolveBlood(options.Blood);
        await VerifyBlood(executable, cancellation);
        var arguments = new List<string>();
        string? output = null;
        switch (options.Command) {
            case "check": arguments.AddRange(["check", "--json"]); break;
            case "test":
                arguments.AddRange(["test", "--engine", options.Native || options.Release ? "native" : "vm", "--json"]);
                if (options.Release) arguments.Add("--release");
                break;
            case "build":
                output = Path.GetFullPath(options.Output ?? (options.EmitIr ? Path.Combine("artifacts", Path.GetFileNameWithoutExtension(source) + "-ir") : Path.GetFileNameWithoutExtension(source) + ".exe"));
                if (string.Equals(output, source, StringComparison.OrdinalIgnoreCase)) throw new CliException("AV3006", "Output must not overwrite the source file.");
                if (!options.EmitIr && !Path.GetExtension(output).Equals(".exe", StringComparison.OrdinalIgnoreCase))
                    throw new CliException("AV3007", "Windows executable output must use the .exe extension.");
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                arguments.AddRange(["build", "arven_program.main", "--target", "x86_64-pc-windows-msvc", "-o", output, "--json"]);
                if (options.EmitIr) arguments.AddRange(["--emit", "ir"]);
                if (options.Release) arguments.Add("--release");
                break;
            case "run":
                arguments.AddRange(["run", "arven_program.main"]);
                if (options.Release) arguments.Add("--release");
                if (options.ProgramArguments.Count > 0) { arguments.Add("--"); arguments.AddRange(options.ProgramArguments); }
                break;
        }
        var result = await ProcessRunner.RunAsync(executable, arguments, workspace.DirectoryPath, cancellation);
        await WriteBackendLogsAsync(workspace.DirectoryPath, result, cancellation);
        if (result.TimedOut || result.Cancelled || result.OutputLimitExceeded) {
            var reason = result.Cancelled ? "Command cancelled." : result.TimedOut ? "Blood exceeded the 60 second timeout." : "Backend output exceeded the 1,048,576 character per-stream limit.";
            return Report(options, false, [new("AV4008", reason, new(0, 0, 1, 1), source)], source, result, exit: result.Cancelled ? 130 : 2);
        }
        JsonElement? backend = null;
        if (options.Command != "run") {
            try { backend = ParseBackendResponse(options.Command, result.StandardOutput); }
            catch (JsonException) {
                return Report(options, false, [new("AV4010", "Blood did not return the expected JSON response. See the workspace backend logs.", new(0, 0, 1, 1), source)], source, result, exit: 2);
            }
        }
        var ok = result.ExitCode == 0 && (backend is null || backend.Value.TryGetProperty("ok", out var valid) && valid.ValueKind == JsonValueKind.True);
        if (!ok) {
            var diagnostics = BackendDiagnostics(result, backend, compiled, source);
            return Report(options, false, diagnostics, source, new { workspace = workspace.DirectoryPath, backend, result.StandardOutput, result.StandardError, output }, exit: 1);
        }
        if (options.Command == "run" && !options.Json) {
            Console.Write(result.StandardOutput); Console.Error.Write(result.StandardError); return 0;
        }
        var message = options.Command == "test" && backend.HasValue
            ? $"{backend.Value.GetProperty("passed").GetInt32()} tests passed ({(options.Native || options.Release ? "native" : "vm")}), {backend.Value.GetProperty("executed").GetInt32()} executed."
            : options.Command == "check" ? "Arven and Blood checks passed." : $"Built: {output}";
        return Report(options, true, [], source, new { workspace = workspace.DirectoryPath, backend, output, result.StandardOutput, result.StandardError }, message: message);
    }

    internal static JsonElement ParseBackendResponse(string command, string text)
    {
        using var document = JsonDocument.Parse(text);
        var backend = document.RootElement;
        Require(backend.ValueKind == JsonValueKind.Object);
        Require(backend.TryGetProperty("ok", out var ok) && ok.ValueKind is JsonValueKind.True or JsonValueKind.False);
        if (backend.TryGetProperty("diagnostics", out var diagnostics)) {
            Require(diagnostics.ValueKind == JsonValueKind.Array);
            foreach (var diagnostic in diagnostics.EnumerateArray())
                Require(diagnostic.ValueKind is JsonValueKind.String or JsonValueKind.Object);
        }
        if (backend.TryGetProperty("message", out var message)) Require(message.ValueKind == JsonValueKind.String);
        if (backend.TryGetProperty("refusals", out var refusals)) {
            Require(refusals.ValueKind == JsonValueKind.Array);
            foreach (var refusal in refusals.EnumerateArray()) {
                Require(refusal.ValueKind == JsonValueKind.Object);
                if (refusal.TryGetProperty("why", out var why)) Require(why.ValueKind == JsonValueKind.String);
            }
        }
        if (backend.TryGetProperty("choices", out var choices)) {
            Require(choices.ValueKind == JsonValueKind.Array);
            foreach (var choice in choices.EnumerateArray()) {
                Require(choice.ValueKind == JsonValueKind.Object);
                if (choice.TryGetProperty("name", out var name)) Require(name.ValueKind == JsonValueKind.String);
                if (!choice.TryGetProperty("observation", out var observation) || observation.ValueKind == JsonValueKind.Null) continue;
                Require(observation.ValueKind == JsonValueKind.Object);
                Require(observation.TryGetProperty("stop", out var stop) && stop.ValueKind == JsonValueKind.String);
                if (stop.GetString() == "Failed")
                    Require(observation.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String);
            }
        }
        if (command == "test" && ok.ValueKind == JsonValueKind.True) {
            Require(backend.TryGetProperty("passed", out var passed) && passed.ValueKind == JsonValueKind.Number && passed.TryGetInt32(out _));
            Require(backend.TryGetProperty("executed", out var executed) && executed.ValueKind == JsonValueKind.Number && executed.TryGetInt32(out _));
            Require(passed.GetInt32() >= 0 && executed.GetInt32() >= passed.GetInt32());
        }
        return backend.Clone();

        static void Require(bool condition)
        {
            if (!condition) throw new JsonException("Blood returned an unexpected response schema.");
        }
    }

    internal static async Task WriteBackendLogsAsync(string directory, ProcessResult result, CancellationToken cancellation)
    {
        using var logTimeout = result.Cancelled ? new CancellationTokenSource(TimeSpan.FromSeconds(5)) : null;
        var logCancellation = logTimeout?.Token ?? cancellation;
        await File.WriteAllTextAsync(Path.Combine(directory, "backend.stdout.txt"), result.StandardOutput, logCancellation);
        await File.WriteAllTextAsync(Path.Combine(directory, "backend.stderr.txt"), result.StandardError, logCancellation);
    }

    internal static IReadOnlyList<Diagnostic> BackendDiagnostics(ProcessResult result, JsonElement? backend, CompilationResult compilation, string source)
    {
        var messages = new List<(string Message, SourceSpan? Span)>();
        if (backend.HasValue) {
            var data = backend.Value;
            if (data.TryGetProperty("diagnostics", out var items) && items.ValueKind == JsonValueKind.Array)
                foreach (var item in items.EnumerateArray()) messages.Add((item.ValueKind == JsonValueKind.String ? item.GetString()! : item.ToString(), null));
            if (data.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String) messages.Add((message.GetString()!, null));
            if (data.TryGetProperty("refusals", out var refusals))
                foreach (var item in refusals.EnumerateArray()) if (item.TryGetProperty("why", out var why)) messages.Add((why.GetString() ?? why.ToString(), null));
            if (data.TryGetProperty("choices", out var choices))
                foreach (var choice in choices.EnumerateArray())
                    if (choice.TryGetProperty("observation", out var observation) && observation.ValueKind == JsonValueKind.Object &&
                        observation.TryGetProperty("stop", out var stop) && stop.GetString() == "Failed")
                    {
                        var name = choice.TryGetProperty("name", out var identity) ? identity.GetString() : null;
                        var test = compilation.Tree!.Declarations.OfType<TestDeclaration>()
                            .FirstOrDefault(test => string.Equals(name, "arven_program.Arven test: " + test.Name, StringComparison.Ordinal));
                        messages.Add(((name is null ? "" : name + ": ") + observation.GetProperty("detail").GetString(), test?.Span ?? new SourceSpan(0, 0, 1, 1)));
                    }
        }
        if (messages.Count == 0) messages.Add((string.IsNullOrWhiteSpace(result.StandardError) ? $"Blood exited with code {result.ExitCode}." : result.StandardError.Trim(), null));
        return messages.Distinct().Take(20).Select(item => {
            var span = item.Span ?? new SourceSpan(0, 0, 1, 1);
            if (item.Span is null) {
                var location = Regex.Match(item.Message, @"main[.]blood:([0-9]+):([0-9]+)", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
                if (location.Success && int.TryParse(location.Groups[1].Value, out var line))
                    span = compilation.Mappings.LastOrDefault(m => m.GeneratedLine <= line)?.OriginalSpan ?? span;
            }
            return new Diagnostic("AV4006", item.Message.Length > 4096 ? item.Message[..4096] + " [see backend logs]" : item.Message, span, source);
        }).ToArray();
    }

    private static int Create(Options options)
    {
        if (options.Operand is null) throw new CliException("AV3008", "Usage: arven new <directory>");
        var directory = Path.GetFullPath(options.Operand);
        if (Directory.Exists(directory) || File.Exists(directory)) throw new CliException("AV3009", "The destination already exists. Choose a new directory.");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "main.arven"), "fn add(a: int, b: int) -> int {\n    return a + b;\n}\n\nfn main() {\n    print(\"Hello from Arven!\");\n}\n\ntest \"addition is exact\" {\n    assert add(20, 22) == 42;\n}\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(directory, "arven.json"), JsonSerializer.Serialize(new { name = Path.GetFileName(directory), languageVersion = Version, entry = "main.arven", bloodVersion = BloodVersion }, Json), new UTF8Encoding(false));
        return Report(options, true, [], null, new { directory }, message: $"Created Arven project: {directory}\nNext: arven check \"{directory}\"; arven test \"{directory}\"; arven run \"{directory}\"");
    }

    private static async Task<int> Doctor(Options options, CancellationToken cancellation)
    {
        string? blood = null; string? banner = null; string? bloodError = null;
        try { blood = ResolveBlood(options.Blood); banner = await VerifyBlood(blood, cancellation); }
        catch (Exception exception) when (exception is IOException or Win32Exception or CliException) { bloodError = exception.Message; }
        var clang = ResolveExecutable(Environment.GetEnvironmentVariable("BLOOD_CC") ?? "clang") ?? Existing(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "LLVM/bin/clang.exe"));
        var linker = ResolveExecutable("lld-link") ?? (clang is null ? null : Existing(Path.Combine(Path.GetDirectoryName(clang)!, "lld-link.exe")));
        var sdkRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Windows Kits/10/Lib");
        var sdk = Directory.Exists(sdkRoot) && Directory.EnumerateDirectories(sdkRoot).Any(d => File.Exists(Path.Combine(d, "um/x64/kernel32.lib")) && File.Exists(Path.Combine(d, "ucrt/x64/ucrt.lib")));
        var vswhere = Existing(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft Visual Studio/Installer/vswhere.exe"));
        var vcTools = Environment.GetEnvironmentVariable("VCToolsInstallDir");
        if (vswhere is not null) {
            var query = await ProcessRunner.RunAsync(vswhere, ["-latest", "-products", "*", "-requires", "Microsoft.VisualStudio.Component.VC.Tools.x86.x64", "-property", "installationPath"], Environment.CurrentDirectory, cancellation, 15);
            var installation = query.StandardOutput.Trim();
            if (query.ExitCode == 0 && installation.Length > 0 && Directory.Exists(Path.Combine(installation, "VC/Tools/MSVC"))) vcTools = Path.Combine(installation, "VC/Tools/MSVC");
        }
        var vm = banner is not null;
        var native = vm && clang is not null && linker is not null && sdk && vcTools is not null;
        return Report(options, native, [], null, new { status = native ? "native-ready" : vm ? "vm-ready" : "unavailable", runtime = RuntimeInformation.FrameworkDescription, blood, banner, bloodError, clang, linker, windowsSdk = sdk, vcTools },
            message: $"Arven {Version} — {RuntimeInformation.FrameworkDescription}\nBlood / VM: {(vm ? "ready" : bloodError)}\nClang: {clang ?? "missing"}\nlld-link: {linker ?? "missing"}\nWindows SDK libraries: {(sdk ? "found" : "missing")}\nMSVC C++ tools: {vcTools ?? "missing"}\nNative: {(native ? "ready" : "dependencies missing")}", exit: native ? 0 : 2);
    }

    private static async Task<string> VerifyBlood(string executable, CancellationToken cancellation)
    {
        var result = await ProcessRunner.RunAsync(executable, ["--version"], Environment.CurrentDirectory, cancellation, 15);
        if (result.Cancelled) throw new OperationCanceledException(cancellation);
        if (result.ExitCode != 0 || result.TimedOut || result.OutputLimitExceeded || !result.StandardOutput.StartsWith($"blood {BloodVersion} ", StringComparison.Ordinal))
            throw new CliException("AV4002", $"Arven requires Blood {BloodVersion}. Found: {result.StandardOutput.Trim()} {result.StandardError.Trim()}");
        return result.StandardOutput.Trim();
    }

    private static string ResolveBlood(string? option)
    {
        var configured = option ?? Environment.GetEnvironmentVariable("ARVEN_BLOOD");
        if (configured is not null) return ResolveExecutable(configured) ?? throw new CliException("AV4001", $"Blood executable was not found: {configured}");
        return FindRepositoryBlood(AppContext.BaseDirectory) ?? ResolveExecutable("blood") ?? throw new CliException("AV4001", "Blood 0.0.30 was not found. Run eng/setup.ps1 from a source checkout, pass --blood <blood.exe>, or set ARVEN_BLOOD.");
    }

    internal static string? FindRepositoryBlood(string baseDirectory)
    {
        for (var directory = new DirectoryInfo(baseDirectory); directory is not null; directory = directory.Parent) {
            if (!File.Exists(Path.Combine(directory.FullName, "Arven.sln"))) continue;
            var local = Existing(Path.Combine(directory.FullName, ".tools/blood/v0.0.30/bin/blood.exe"));
            if (local is not null) return local;
            var bundled = Existing(Path.GetFullPath(Path.Combine(directory.FullName, "../blood-toolchain/v0.0.30/bin/blood.exe")));
            if (bundled is not null) return bundled;
        }
        return null;
    }

    private static string? Existing(string path) => File.Exists(path) ? Path.GetFullPath(path) : null;
    private static string? ResolveExecutable(string value)
    {
        if (value.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar, ':']) >= 0) return Existing(value);
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)) {
            if (!Path.IsPathFullyQualified(directory)) continue;
            var match = Existing(Path.Combine(directory, OperatingSystem.IsWindows() && !value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? value + ".exe" : value));
            if (match is not null) return match;
        }
        return null;
    }

    private static int Error(bool json, string code, string message, int exit) =>
        Report(new("error", null, null, null, false, false, false, json, []), false, [new(code, message, new(0, 0, 1, 1))], null, null, exit: exit);

    private static int Report(Options options, bool ok, IReadOnlyList<Diagnostic> diagnostics, string? source, object? details, string? message = null, int exit = 0)
    {
        if (options.Json) Console.WriteLine(JsonSerializer.Serialize(new { ok, command = options.Command, version = Version, source, diagnostics, details }, Json));
        else {
            if (message is not null) Console.WriteLine(message);
            foreach (var diagnostic in diagnostics) Console.Error.WriteLine($"{(diagnostic.FilePath.Length > 0 ? diagnostic.FilePath : "arven")}({diagnostic.Span.Line},{diagnostic.Span.Column}): {diagnostic.Code}: {diagnostic.Message}");
            if (options.Command == "version") Console.WriteLine($"Arven {Version}; Blood {BloodVersion}");
        }
        return ok ? 0 : exit == 0 ? 1 : exit;
    }

    private static void Help() => Console.WriteLine("""
        Arven 0.1.0-dev — a small Windows-first language
        arven new DIRECTORY
        arven check [FILE.arven | DIRECTORY]
        arven emit [FILE.arven] [-o DIRECTORY]
        arven test [FILE.arven] [--native | --release]
        arven run [FILE.arven] [--release] [-- PROGRAM_ARGS...]
        arven build [FILE.arven] [-o OUTPUT.exe] [--emit-ir] [--release]
        arven doctor
        arven --version
        Global: --blood PATH, --json. Default source: main.arven.
        Source: UTF-8, at most 65,536 UTF-16 code units. Backend timeout: 60 seconds.
        """);

    private sealed class CliException(string code, string message) : Exception(message) { public string Code { get; } = code; }
    private sealed record Options(string Command, string? Operand, string? Output, string? Blood, bool Native, bool Release, bool EmitIr, bool Json, IReadOnlyList<string> ProgramArguments)
    {
        public static Options Parse(string[] args)
        {
            string? command = null, operand = null, output = null, blood = null;
            bool native = false, release = false, emitIr = false, json = false;
            var forwarded = new List<string>();
            for (var i = 0; i < args.Length; i++) {
                var value = args[i];
                string Next() => ++i < args.Length ? args[i] : throw new CliException("AV3010", $"{value} requires a value.");
                switch (value) {
                    case "--json": json = true; continue;
                    case "--blood": blood = Next(); continue;
                    case "-o": output = Next(); continue;
                    case "--native": native = true; continue;
                    case "--release": release = true; continue;
                    case "--emit-ir": emitIr = true; continue;
                    case "--version": case "-V":
                        if (command is not null && command != "version") throw new CliException("AV3014", "--version cannot be combined with another command.");
                        command = "version"; continue;
                    case "--help": case "-h": return new("help", null, null, null, false, false, false, false, []);
                    case "--": forwarded.AddRange(args[(i + 1)..]); i = args.Length; continue;
                }
                if (value.StartsWith('-')) throw new CliException("AV3011", $"Unknown option: {value}");
                if (command is null) command = value;
                else if (operand is null) operand = value;
                else throw new CliException("AV3012", "Only one source file is supported.");
            }
            command ??= "help";
            if (command is not ("help" or "version" or "new" or "check" or "emit" or "test" or "run" or "build" or "doctor")) throw new CliException("AV3013", $"Unknown command: {command}");
            if (native && command != "test" || release && command is not ("test" or "run" or "build") || emitIr && command != "build" ||
                output is not null && command is not ("emit" or "build") || forwarded.Count > 0 && command != "run" || operand is not null && command is "doctor" or "version")
                throw new CliException("AV3014", "One or more options are not supported by this command. Use --help.");
            return new(command, operand, output, blood, native, release, emitIr, json, forwarded);
        }
    }
}
