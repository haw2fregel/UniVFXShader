using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Automation.Lint.Shared;

internal static class CSharpStyle
{
    /// <summary>
    /// 単一ファイルで判断できる書き方を調べる。コメントと文字列の中身をコードとして扱わない。
    /// </summary>
    internal static IReadOnlyList<LintViolation> Inspect(
        string relativePath,
        string source,
        CSharpParseOptions? parseOptions = null)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(source, parseOptions);
        TextLineCollection lines = tree.GetText().Lines;
        List<LintViolation> violations = new();

        foreach (Diagnostic error in SyntaxErrors(tree))
        {
            Report(error.Location.SourceSpan.Start, ruleId: "CSharpSyntax", message: $"{error.Id} {error.GetMessage()}");
        }

        if (violations.Count > 0)
        {
            return violations;
        }

        CompilationUnitSyntax root = tree.GetCompilationUnitRoot();
        CheckStatements(root.Members.OfType<GlobalStatementSyntax>().Select(global => global.Statement));
        foreach (SyntaxNode node in root.DescendantNodes())
        {
            switch (node)
            {
                case BlockSyntax block:
                    CheckStatements(block.Statements);
                    break;
                case SwitchSectionSyntax section:
                    CheckStatements(section.Statements);
                    break;
                case StatementSyntax statement when NeedsBraces(statement):
                    Report(statement.Parent!.SpanStart, ruleId: "CSharpBraces", message: "制御文の本文を波括弧で囲んでください。");
                    break;
                case ConditionalExpressionSyntax conditional when IsNested(conditional):
                    Report(conditional.QuestionToken.SpanStart, ruleId: "CSharpConditional", message: "三項演算子を入れ子にせず、条件を分けてください。");
                    break;
                case SwitchExpressionSyntax expression:
                    Report(expression.SwitchKeyword.SpanStart, ruleId: "CSharpSwitch", message: "switch 式を switch 文に書き換えてください。");
                    break;
            }
        }

        return violations;

        void CheckStatements(IEnumerable<StatementSyntax> statements)
        {
            int previousEndLine = -1;
            foreach (StatementSyntax statement in statements)
            {
                if (lines.IndexOf(statement.SpanStart) == previousEndLine)
                {
                    Report(statement.SpanStart, ruleId: "CSharpStatements", message: "同じ行に並べた文を一文ずつ改行してください。");
                }

                previousEndLine = lines.IndexOf(statement.Span.End);
            }
        }

        void Report(int position, string ruleId, string message)
        {
            violations.Add(new LintViolation(relativePath, lines.IndexOf(position) + 1, RuleId: ruleId, Message: message));
        }
    }

    /// <summary>
    /// 波括弧のない制御文だけを直す。構文に問題がある場合や意味を保てない場合は書き戻さない。
    /// </summary>
    internal static string AddBraces(string source, CSharpParseOptions? parseOptions = null)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(source, parseOptions);
        Diagnostic? error = SyntaxErrors(tree).FirstOrDefault();
        if (error != null)
        {
            throw new InvalidDataException($"[CSharpSyntax] {error}");
        }

        SyntaxNode root = tree.GetRoot();
        StatementSyntax[] bodies = root.DescendantNodes().OfType<StatementSyntax>().Where(NeedsBraces).ToArray();
        if (bodies.Length == 0)
        {
            return source;
        }

        TextLineCollection lines = tree.GetText().Lines;
        string newline = source[lines[0].End..lines[0].EndIncludingLineBreak];
        if (newline.Length == 0)
        {
            newline = "\n";
        }

        Dictionary<SyntaxNode, string> indents = new();
        Stack<TextChange> innerFirst = new();
        foreach (StatementSyntax body in bodies)
        {
            if (body.ContainsDirectives || HasConditionalElseAfter(body))
            {
                throw new InvalidDataException($"{lines.IndexOf(body.SpanStart) + 1} 行目の周辺にディレクティブがあるため、波括弧を手動で追加してください。");
            }

            SyntaxNode owner = body.Parent!;
            while (owner is ElseClauseSyntax or IfStatementSyntax { Parent: ElseClauseSyntax })
            {
                owner = owner.Parent!;
            }

            if (!indents.TryGetValue(owner, out string? indent))
            {
                TextLine line = lines.GetLineFromPosition(owner.SpanStart);
                string prefix = source[line.Start..owner.SpanStart];
                indent = prefix[..(prefix.Length - prefix.TrimStart().Length)];
            }

            TextChange opening = OpenBrace(body, indent, newline, out string bodyIndent);
            innerFirst.Push(opening);
            innerFirst.Push(CloseBrace(body, indent, newline));
            indents.Add(body, bodyIndent);
        }

        SourceText result = tree.GetText().WithChanges(innerFirst.OrderBy(change => change.Span.Start));
        SyntaxTree rewritten = CSharpSyntaxTree.ParseText(result, parseOptions);
        SyntaxNode expected = root.ReplaceNodes(bodies, (_, body) => SyntaxFactory.Block(body));
        if (SyntaxErrors(rewritten).Any() || !Structure(expected).SequenceEqual(Structure(rewritten.GetRoot())))
        {
            throw new InvalidDataException("波括弧を追加すると制御文以外の構文も変わるため、修正を中止しました。");
        }

        return result.ToString();
    }

    // 非有効の #if ブロック先頭に else がある場合、外側の if を閉じると条件有効時に結び先が変わるため自動修正しない。
    private static bool HasConditionalElseAfter(StatementSyntax body)
    {
        SyntaxToken next = body.GetLastToken().GetNextToken(includeZeroWidth: true);
        if (!next.ContainsDirectives)
        {
            return false;
        }

        foreach (SyntaxTrivia trivia in next.LeadingTrivia)
        {
            if (trivia.IsKind(SyntaxKind.DisabledTextTrivia)
                && SyntaxFactory.ParseTokens(trivia.ToFullString()).FirstOrDefault().IsKind(SyntaxKind.ElseKeyword))
            {
                return true;
            }
        }

        return false;
    }

    // 構文木の種類と子の数を深さ優先で比較し、空白や改行の違いを除いて else の結び付きと全トークンを確かめる。
    private static IEnumerable<(int Kind, int Children, string Text)> Structure(SyntaxNode root)
    {
        foreach (SyntaxNodeOrToken part in root.DescendantNodesAndTokens())
        {
            yield return (part.RawKind, part.ChildNodesAndTokens().Count, part.AsToken().Text);
        }
    }

    private static IEnumerable<Diagnostic> SyntaxErrors(SyntaxTree tree)
    {
        return tree.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    private static bool NeedsBraces(StatementSyntax statement)
    {
        if (statement is BlockSyntax)
        {
            return false;
        }

        if (statement.Parent is ElseClauseSyntax)
        {
            return statement is not IfStatementSyntax;
        }

        return statement.Parent is IfStatementSyntax or ForStatementSyntax or CommonForEachStatementSyntax or WhileStatementSyntax;
    }

    private static bool IsNested(ConditionalExpressionSyntax conditional)
    {
        return conditional.Ancestors()
            .TakeWhile(parent => parent is not StatementSyntax and not AnonymousFunctionExpressionSyntax)
            .Any(parent => parent is ConditionalExpressionSyntax);
    }

    private static TextChange OpenBrace(StatementSyntax body, string indent, string newline, out string bodyIndent)
    {
        TextSpan start = new(start: body.FullSpan.Start, length: 0);
        SyntaxTrivia last = body.GetFirstToken().GetPreviousToken().TrailingTrivia.LastOrDefault();
        if (last.IsKind(SyntaxKind.EndOfLineTrivia))
        {
            SyntaxTrivia leading = body.GetLeadingTrivia().LastOrDefault();
            bodyIndent = leading.IsKind(SyntaxKind.WhitespaceTrivia) ? leading.ToString() : "";
            return new TextChange(start, indent + "{" + newline);
        }

        bodyIndent = indent + "    ";
        TextSpan gap = last.IsKind(SyntaxKind.WhitespaceTrivia) ? last.Span : start;
        return new TextChange(gap, newline + indent + "{" + newline + bodyIndent);
    }

    private static TextChange CloseBrace(StatementSyntax body, string indent, string newline)
    {
        int end = body.Span.End;
        foreach (SyntaxTrivia trivia in body.GetTrailingTrivia())
        {
            if (!trivia.IsKind(SyntaxKind.WhitespaceTrivia) && !trivia.IsKind(SyntaxKind.EndOfLineTrivia))
            {
                end = trivia.Span.End;
            }
        }

        string closing = newline + indent + "}";
        if (body.Parent is IfStatementSyntax { Else: { } clause }
            && !clause.ElseKeyword.HasLeadingTrivia
            && !body.GetTrailingTrivia().Any(trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia)))
        {
            TextSpan gap = TextSpan.FromBounds(start: end, end: clause.ElseKeyword.SpanStart);
            return new TextChange(gap, closing + newline + indent);
        }

        return new TextChange(new TextSpan(start: end, length: 0), closing);
    }
}
