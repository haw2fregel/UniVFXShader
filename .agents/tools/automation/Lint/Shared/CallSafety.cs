using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Operations;

namespace Automation.Lint.Shared;

internal static class CallSafety
{
    /// <summary>
    /// 自動修正で呼び出し先やコンパイラが補う引数の値が変わる場合は、保存前に検査を中止する。
    /// </summary>
    internal static void Verify(CSharpCompilation original, CSharpCompilation revised)
    {
        if (ReferenceEquals(original, revised))
        {
            return;
        }

        foreach ((SyntaxTree before, SyntaxTree after) in original.SyntaxTrees.Zip(revised.SyntaxTrees))
        {
            if (before == after)
            {
                continue;
            }

            var previous = Calls(original.GetSemanticModel(before)).ToArray();
            var current = Calls(revised.GetSemanticModel(after)).ToArray();
            if (previous.Length != current.Length)
            {
                throw new InvalidDataException($"{before.FilePath} で自動修正により呼び出しの数が変わります。");
            }

            foreach (var (left, right) in previous.Zip(current))
            {
                if (!SameTarget(original: left.Target, revised: right.Target))
                {
                    throw new InvalidDataException($"{before.FilePath} で呼び出し先が {left.Target} から {right.Target} に変わります。");
                }

                VerifyArguments(before.FilePath, left.Target, original: left.Arguments, revised: right.Arguments);
            }
        }
    }

    private static IEnumerable<(ISymbol Target, ImmutableArray<IArgumentOperation> Arguments)> Calls(SemanticModel model)
    {
        var visited = new HashSet<IOperation>();
        foreach (SyntaxNode node in model.SyntaxTree.GetRoot().DescendantNodesAndSelf())
        {
            IOperation? root = model.GetOperation(node);
            if (root == null)
            {
                continue;
            }

            while (root.Parent is { IsImplicit: true } parent)
            {
                root = parent;
            }

            if (root.Parent != null || !visited.Add(root))
            {
                continue;
            }

            foreach (IOperation operation in root.DescendantsAndSelf())
            {
                switch (operation)
                {
                    case IInvocationOperation call:
                        yield return (call.TargetMethod, call.Arguments);
                        break;
                    case IObjectCreationOperation { Constructor: { } constructor } creation:
                        yield return (constructor, creation.Arguments);
                        break;
                    case IPropertyReferenceOperation { Property.IsIndexer: true } indexer:
                        yield return (indexer.Property, indexer.Arguments);
                        break;
                }
            }
        }
    }

    private static bool SameTarget(ISymbol original, ISymbol revised)
    {
        return Equals(original.ContainingAssembly?.Identity, revised.ContainingAssembly?.Identity)
            && original.OriginalDefinition.ToDisplayString() == revised.OriginalDefinition.ToDisplayString()
            && original.ToDisplayString() == revised.ToDisplayString();
    }

    private static void VerifyArguments(
        string path,
        ISymbol target,
        ImmutableArray<IArgumentOperation> original,
        ImmutableArray<IArgumentOperation> revised)
    {
        if (original.Length != revised.Length)
        {
            throw new InvalidDataException($"{path} で {target} に渡す引数の数が変わります。");
        }

        foreach (var (before, after) in original.Zip(revised))
        {
            if (before.Parameter?.Ordinal != after.Parameter?.Ordinal || before.ArgumentKind != after.ArgumentKind)
            {
                throw new InvalidDataException($"{path} で {target} の引数と仮引数の対応が変わります。");
            }

            if (before.ArgumentKind == ArgumentKind.DefaultValue && !Equals(DefaultValue(before), DefaultValue(after)))
            {
                throw new InvalidDataException($"{path} で {target} の省略引数 {before.Parameter?.Name} にコンパイラが補う値が変わります。");
            }
        }
    }

    private static object? DefaultValue(IArgumentOperation argument)
    {
        IOperation value = argument.Value;
        while (!value.ConstantValue.HasValue && value is IConversionOperation conversion)
        {
            value = conversion.Operand;
        }

        return value.ConstantValue.HasValue ? value.ConstantValue.Value : null;
    }
}
