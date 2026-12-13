using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace Automation.Lint.Shared;

internal static class NamedArguments
{
    /// <summary>
    /// 指定プロジェクトで値リテラルの引数が連続する呼び出しを検査する。修正時は元のコンパイルと波括弧・引数名を
    /// 反映したコンパイルを比べる。確認が終わるまで変更候補をメモリに保持する。
    /// </summary>
    internal static void Analyze(
        string repoRoot,
        string projectPath,
        IReadOnlyDictionary<string, string> sources,
        List<LintViolation> violations,
        bool externalArguments,
        bool explicitPaths,
        Dictionary<string, string>? changes)
    {
        string project = Path.GetFullPath(projectPath, repoRoot);
        StringComparer comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var targets = sources.Keys.ToDictionary(path => Path.GetFullPath(path, repoRoot), comparer);
        XElement xml = XElement.Load(project);
        bool sdk = xml.Attribute("Sdk") != null;
        var args = sdk ? SdkArguments(project, configuration: "Release") : UnityArguments(xml);
        CSharpCompilation original = LoadProject(project, args, targets, sources);
        var included = original.SyntaxTrees.Select(tree => tree.FilePath).ToHashSet(comparer);
        foreach ((string fullPath, string path) in targets)
        {
            if (included.Contains(fullPath))
            {
                continue;
            }

            if (explicitPaths)
            {
                throw new InvalidDataException($"{path} は {projectPath} のコンパイル対象外です。");
            }

            // 全体検査には別プロジェクトのファイルも含まれる。型を確認できないファイルは保存しない。
            changes?.Remove(path);
        }

        RequireNoErrors(original.GetDiagnostics());
        CSharpCompilation braced = original;
        if (changes != null)
        {
            braced = ApplyChanges(original, targets, changes);
        }

        foreach (SyntaxTree tree in braced.SyntaxTrees)
        {
            if (!targets.TryGetValue(tree.FilePath, out string? path))
            {
                continue;
            }

            var insertions = FindNames(braced.GetSemanticModel(tree), path, violations, externalArguments);
            if (changes != null && insertions.Count > 0)
            {
                changes[path] = tree.GetText().WithChanges(insertions).ToString();
            }
        }

        if (changes == null || changes.Count == 0)
        {
            return;
        }

        VerifyChanges(original, targets, changes, sdk ? "Release" : projectPath);
        if (sdk)
        {
            // Debug 用の名前を作り直さず、実際に保存する同じソースを両構成で検証する。
            var debugArgs = SdkArguments(project, configuration: "Debug");
            CSharpCompilation debug = LoadProject(project, debugArgs, targets, sources);
            VerifyChanges(debug, targets, changes, "Debug");
        }
    }

    private static CSharpCompilation ApplyChanges(
        CSharpCompilation original,
        Dictionary<string, string> targets,
        IReadOnlyDictionary<string, string> changes)
    {
        CSharpCompilation revised = original;
        foreach (SyntaxTree tree in original.SyntaxTrees)
        {
            if (targets.TryGetValue(tree.FilePath, out string? path) && changes.TryGetValue(path, out string? source))
            {
                revised = revised.ReplaceSyntaxTree(tree, tree.WithChangedText(SourceText.From(source)));
            }
        }

        return revised;
    }

    private static void VerifyChanges(
        CSharpCompilation original,
        Dictionary<string, string> targets,
        IReadOnlyDictionary<string, string> changes,
        string configuration)
    {
        CSharpCompilation revised = ApplyChanges(original, targets, changes);
        if (ReferenceEquals(original, revised))
        {
            return;
        }

        try
        {
            RequireNoErrors(original.GetDiagnostics());
            RequireNoErrors(revised.GetDiagnostics());
            CallSafety.Verify(original, revised);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"{configuration} で自動修正を中止しました。{ex.Message}", ex);
        }
    }

    private static List<TextChange> FindNames(
        SemanticModel model,
        string path,
        List<LintViolation> violations,
        bool externalArguments)
    {
        var insertions = new List<TextChange>();
        foreach (ArgumentListSyntax list in model.SyntaxTree.GetRoot().DescendantNodes().OfType<ArgumentListSyntax>())
        {
            if (list.Parent is not (InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax)
                || list.Arguments.Count < 2 || list.Arguments.All(argument => argument.NameColon != null))
            {
                continue;
            }

            IMethodSymbol method;
            ImmutableArray<IArgumentOperation> arguments;
            switch (model.GetOperation(list.Parent))
            {
                case IInvocationOperation call:
                    method = call.TargetMethod;
                    arguments = call.Arguments;
                    break;
                case IObjectCreationOperation { Constructor: { } constructor } creation:
                    method = constructor;
                    arguments = creation.Arguments;
                    break;
                case IDynamicInvocationOperation or IDynamicObjectCreationOperation:
                    throw new InvalidDataException($"{path} の動的呼び出しで引数の型を確定できません。");
                default:
                    continue;
            }

            if (!externalArguments && !method.Locations.Any(location => location.IsInSource))
            {
                continue;
            }

            IParameterSymbol?[] literalParameters = BindNonParamsLiteralTargets(list, arguments);
            for (int i = 0; i < list.Arguments.Count; i++)
            {
                if (literalParameters[i] is not { } parameter
                    || list.Arguments[i] is not { NameColon: null } argument
                    || !((i > 0 && literalParameters[i - 1] != null) || (i + 1 < literalParameters.Length && literalParameters[i + 1] != null)))
                {
                    continue;
                }

                string name = parameter.Name;
                if (SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None)
                {
                    name = "@" + name;
                }

                int line = argument.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                violations.Add(new LintViolation(
                    path, line, RuleId: "CSharpNamedArguments", Message: $"リテラルの引数が続くため {name}: を付けてください。"));
                insertions.Add(new TextChange(new TextSpan(start: argument.SpanStart, length: 0), name + ": "));
            }
        }

        return insertions;
    }

    // 省略された既定値で仮引数番号が飛んでも読み手には連続して見えるため、呼び出しに書かれた順で判定する。
    private static IParameterSymbol?[] BindNonParamsLiteralTargets(
        ArgumentListSyntax list,
        ImmutableArray<IArgumentOperation> arguments)
    {
        var targets = new IParameterSymbol?[list.Arguments.Count];
        for (int i = 0; i < list.Arguments.Count; i++)
        {
            ArgumentSyntax argument = list.Arguments[i];
            if (!IsValueLiteral(argument.Expression))
            {
                continue;
            }

            // 丸括弧付きの引数は Roslyn が内側の式を Syntax にして IsImplicit を真にするため、ArgumentKind と Span 包含で照合する。
            foreach (IArgumentOperation bound in arguments)
            {
                if (bound.ArgumentKind == ArgumentKind.Explicit
                    && bound.Parameter is { IsParams: false } parameter
                    && argument.Span.Contains(bound.Syntax.Span))
                {
                    targets[i] = parameter;
                    break;
                }
            }
        }

        return targets;
    }

    private static bool IsValueLiteral(ExpressionSyntax expression)
    {
        ExpressionSyntax inner = UnwrapParentheses(expression);
        if (inner is PrefixUnaryExpressionSyntax
            {
                RawKind: (int)SyntaxKind.UnaryPlusExpression or (int)SyntaxKind.UnaryMinusExpression,
            } unary)
        {
            return UnwrapParentheses(unary.Operand).IsKind(SyntaxKind.NumericLiteralExpression);
        }

        return inner is DefaultExpressionSyntax
            || inner.Kind() is SyntaxKind.NumericLiteralExpression
                or SyntaxKind.TrueLiteralExpression
                or SyntaxKind.FalseLiteralExpression
                or SyntaxKind.NullLiteralExpression
                or SyntaxKind.DefaultLiteralExpression;
    }

    private static ExpressionSyntax UnwrapParentheses(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            expression = parenthesized.Expression;
        }

        return expression;
    }

    private static CSharpCompilation LoadProject(
        string project,
        IEnumerable<string> args,
        Dictionary<string, string> targets,
        IReadOnlyDictionary<string, string> sources)
    {
        string directory = Path.GetDirectoryName(project)!;
        var compiler = CSharpCommandLineParser.Default.Parse(args, baseDirectory: directory, sdkDirectory: null);
        RequireNoErrors(compiler.Errors);
        if (compiler.SourceFiles.IsEmpty || compiler.MetadataReferences.IsEmpty)
        {
            throw new InvalidDataException($"{project} からコンパイル対象または参照を取得できません。");
        }

        var trees = new List<SyntaxTree>();
        foreach (var file in compiler.SourceFiles)
        {
            string path = Path.GetFullPath(path: file.Path, basePath: directory);
            string source = targets.TryGetValue(path, out string? relative) ? sources[relative] : File.ReadAllText(path);
            trees.Add(CSharpSyntaxTree.ParseText(source, compiler.ParseOptions, path));
        }

        var references = compiler.MetadataReferences.Select(reference => MetadataReference.CreateFromFile(
            Path.GetFullPath(path: reference.Reference, basePath: directory), reference.Properties));
        return CSharpCompilation.Create(compiler.CompilationName, trees, references, compiler.CompilationOptions);
    }

    private static void RequireNoErrors(IEnumerable<Diagnostic> diagnostics)
    {
        Diagnostic? error = diagnostics.FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        if (error != null)
        {
            throw new InvalidDataException($"型情報を確定できません。{error}");
        }
    }

    private static IEnumerable<string> SdkArguments(string project, string configuration)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = Path.GetDirectoryName(project)!,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList =
            {
                "msbuild", project, "-nologo", "-t:Compile", "-p:BuildProjectReferences=false",
                "-p:Configuration=" + configuration, "-p:SkipCompilerExecution=true", "-p:ProvideCommandLineArgs=true",
                "-p:NonExistentFile=__never.cs", "-getItem:CscCommandLineArgs", "-v:q"
            }
        };
        using Process process = Process.Start(start) ?? throw new InvalidDataException("MSBuild を起動できません。");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(60_000))
        {
            process.Kill(entireProcessTree: true);
            throw new InvalidDataException($"{project} ({configuration}) のコンパイル引数の取得がタイムアウトしました。");
        }

        string stdout = output.GetAwaiter().GetResult();
        string stderr = error.GetAwaiter().GetResult();
        if (process.ExitCode != 0)
        {
            throw new InvalidDataException($"{project} ({configuration}) のコンパイル引数を取得できません。{stderr} {stdout}");
        }

        using JsonDocument result = JsonDocument.Parse(stdout);
        if (!result.RootElement.TryGetProperty("Items", out var items)
            || !items.TryGetProperty("CscCommandLineArgs", out var arguments))
        {
            throw new InvalidDataException($"{project} の CscCommandLineArgs がありません。");
        }

        return arguments.EnumerateArray().Select(item => item.GetProperty("Identity").GetString()!).ToArray();
    }

    private static IEnumerable<string> UnityArguments(XElement project)
    {
        XNamespace ns = project.Name.Namespace;
        yield return "/target:library";
        yield return "/nostdlib+";
        yield return "/unsafe+";
        foreach (var symbols in project.Descendants(ns + "DefineConstants"))
        {
            yield return "/define:" + symbols.Value;
        }

        foreach (var version in project.Descendants(ns + "LangVersion"))
        {
            yield return "/langversion:" + version.Value;
        }

        foreach (var file in project.Descendants(ns + "Compile").Attributes("Include"))
        {
            yield return file.Value.Replace('\\', '/');
        }

        foreach (var reference in project.Descendants(ns + "HintPath"))
        {
            yield return "/reference:" + reference.Value.Replace('\\', '/');
        }

        foreach (var reference in project.Descendants(ns + "ProjectReference"))
        {
            string? path = reference.Attribute("Include")?.Value.Replace('\\', '/');
            string? name = reference.Element(ns + "Name")?.Value ?? Path.GetFileNameWithoutExtension(path);
            yield return $"/reference:Library/ScriptAssemblies/{name}.dll";
        }
    }
}
