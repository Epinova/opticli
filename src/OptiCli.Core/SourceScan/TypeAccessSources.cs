using System.Text;
using System.Text.RegularExpressions;
using OptiCli.Protocol;

namespace OptiCli.Core.SourceScan;

/// <summary>An attribute as written on a class: its name (without <c>Attribute</c> and qualifier) and its arguments.</summary>
/// <param name="Arguments">The text between the parentheses; empty when it has none.</param>
/// <param name="Line">The line the attribute is on.</param>
public sealed record ClassAttribute(string Name, string Arguments, string File, int Line);

/// <summary>An <c>[Access]</c> attribute on a content type's class: the Create entries the CMS makes of it.</summary>
/// <param name="Entries">Sorted by name, then kind; empty when it names nobody (then nobody may create the type).</param>
/// <param name="Unresolved">Arguments the scan couldn't read as text (an expression that isn't a literal or a known constant).</param>
public sealed record AccessDeclaration(IReadOnlyList<TypeAccessEntry> Entries, string File, int Line, IReadOnlyList<string> Unresolved);

/// <summary>An <c>[AvailableContentTypes]</c> attribute: which types may be created below the class's type.</summary>
/// <param name="Availability"><c>Undefined</c>, <c>None</c>, <c>All</c> or <c>Specific</c>, as the enum names it.</param>
/// <param name="Include">The <c>typeof(...)</c> class (or interface) names, as written (simple names).</param>
public sealed record ChildTypesDeclaration(
    string Availability,
    IReadOnlyList<string> Include,
    IReadOnlyList<string> Exclude,
    IReadOnlyList<string> IncludeOn,
    IReadOnlyList<string> ExcludeOn,
    string File,
    int Line);

/// <summary>
/// Reads, from a content type's class, what decides who may create the type and where: <c>[Access(Roles = ..., Users =
/// ..., VisitorGroups = ..., Applications = ...)]</c> and <c>[ContentType(AvailableInEditMode = ...)]</c> on the class
/// itself (the CMS reads both without inheritance), and <c>[AvailableContentTypes(...)]</c>, which the CMS inherits from
/// a base class. Regexes over the source, like the rest of the scan: literals and string constants are resolved.
/// </summary>
public static partial class TypeAccessSources
{
    private const int MaxBaseDepth = 16;

    /// <summary>The attributes on <paramref name="type"/>, on every part of a partial class.</summary>
    public static IReadOnlyList<ClassAttribute> Attributes(CSharpSourceIndex index, ClassDeclaration type)
    {
        var result = new List<ClassAttribute>();
        foreach (var part in index.Classes.Where(c => c.Name == type.Name && c.Namespace == type.Namespace).Prepend(type).Distinct())
        {
            var text = index.Text(part.File);
            var start = CSharpText.AttributeSectionStart(text, part.Start);
            result.AddRange(Parse(CSharpText.WithoutComments(text[start..part.Start]), part.File, CSharpText.LineOf(text, start)));
        }
        return result;
    }

    /// <summary>The class's own <c>[Access]</c>, or null when it has none.</summary>
    public static AccessDeclaration? Access(CSharpSourceIndex index, ClassDeclaration type)
    {
        var attribute = Attributes(index, type).FirstOrDefault(a => a.Name == "Access");
        if (attribute is null)
        {
            return null;
        }
        var named = NamedArguments(attribute.Arguments);
        var unresolved = new List<string>();
        var separator = ",";
        if (named.TryGetValue("NameSeparator", out var separatorExpression))
        {
            if (ResolveString(index, type, separatorExpression) is { Length: > 0 } resolved)
            {
                separator = resolved;
            }
            else
            {
                unresolved.Add($"NameSeparator = {separatorExpression.Trim()}");
            }
        }
        var entries = new List<TypeAccessEntry>();
        // The order the CMS adds them in; the result is sorted anyway.
        foreach (var (argument, kind) in new[] { ("Users", AccessKinds.User), ("Applications", AccessKinds.Application), ("Roles", AccessKinds.Role), ("VisitorGroups", AccessKinds.VisitorGroup) })
        {
            if (!named.TryGetValue(argument, out var expression))
            {
                continue;
            }
            var names = ResolveString(index, type, expression);
            if (names is null)
            {
                unresolved.Add($"{argument} = {expression.Trim()}");
                continue;
            }
            entries.AddRange(names.Split(separator, StringSplitOptions.RemoveEmptyEntries).Select(n => n.Trim()).Where(n => n.Length > 0).Select(n => new TypeAccessEntry(n, kind)));
        }
        return new AccessDeclaration(TypeAccessEntry.Sorted(entries.DistinctBy(e => e.Name)), attribute.File, attribute.Line, unresolved);
    }

    /// <summary><c>AvailableInEditMode</c> of the class's own <c>[ContentType]</c>-style attribute; null when it doesn't set it.</summary>
    public static bool? AvailableInEditMode(CSharpSourceIndex index, ClassDeclaration type)
    {
        foreach (var attribute in Attributes(index, type).Where(a => a.Name.EndsWith("ContentType", StringComparison.Ordinal)))
        {
            if (NamedArguments(attribute.Arguments).TryGetValue("AvailableInEditMode", out var value))
            {
                return value.Trim() switch
                {
                    "true" => true,
                    "false" => false,
                    _ => null,
                };
            }
        }
        return null;
    }

    /// <summary>
    /// The <c>[AvailableContentTypes]</c> that applies to <paramref name="type"/>: its own, else the nearest base class's
    /// found in the source (the CMS reads it with inheritance); null when none is found.
    /// </summary>
    public static ChildTypesDeclaration? ChildTypes(CSharpSourceIndex index, ClassDeclaration type)
    {
        foreach (var parts in ContentTypeSources.ClassChain(index, type).Take(MaxBaseDepth))
        {
            var attribute = parts.SelectMany(p => Attributes(index, p)).FirstOrDefault(a => a.Name == "AvailableContentTypes");
            if (attribute is null)
            {
                continue;
            }
            var arguments = SplitArguments(attribute.Arguments).Where(a => a.Trim().Length > 0).ToList();
            var named = NamedArguments(attribute.Arguments);
            var availability = named.TryGetValue("Availability", out var named0) ? named0
                : arguments.FirstOrDefault(a => !NamedPattern().IsMatch(a));
            return new ChildTypesDeclaration(
                availability is null ? "Undefined" : CSharpText.SimpleTypeName(availability.Trim()),
                TypeNames(named.GetValueOrDefault("Include")),
                TypeNames(named.GetValueOrDefault("Exclude")),
                TypeNames(named.GetValueOrDefault("IncludeOn")),
                TypeNames(named.GetValueOrDefault("ExcludeOn")),
                attribute.File,
                attribute.Line);
        }
        return null;
    }

    /// <summary>
    /// Every class and interface name <paramref name="type"/> derives from or implements, transitively as far as the source
    /// shows them (a base class from a package ends the chain at its name), the class's own name first.
    /// </summary>
    public static IReadOnlyList<string> Ancestry(CSharpSourceIndex index, ClassDeclaration type)
    {
        var names = new List<string> { type.Name };
        var queue = new Queue<(ClassDeclaration Class, int Depth)>();
        queue.Enqueue((type, 0));
        var visited = new HashSet<(string?, string)> { (type.Namespace, type.Name) };
        while (queue.Count > 0)
        {
            var (current, depth) = queue.Dequeue();
            if (depth >= MaxBaseDepth)
            {
                continue;
            }
            foreach (var name in index.Classes.Where(c => c.Name == current.Name && c.Namespace == current.Namespace).SelectMany(c => c.BaseTypes).Distinct())
            {
                if (!names.Contains(name))
                {
                    names.Add(name);
                }
                var matches = index.Classes.Where(c => c.Name == name).ToList();
                var next = matches.FirstOrDefault(c => c.Namespace == current.Namespace) ?? matches.FirstOrDefault();
                if (next is not null && visited.Add((next.Namespace, next.Name)))
                {
                    queue.Enqueue((next, depth + 1));
                }
            }
        }
        return names;
    }

    /// <summary>The attributes in an attribute section (<c>[A(...)] [B, C(...)]</c>).</summary>
    internal static IEnumerable<ClassAttribute> Parse(string section, string file, int firstLine)
    {
        for (var i = 0; i < section.Length; i++)
        {
            if (section[i] == '"')
            {
                i = SkipLiteral(section, i);
                continue;
            }
            if (section[i] != '[')
            {
                continue;
            }
            var close = CSharpText.FindClosing(section, i, '[', ']');
            var inner = section[(i + 1)..Math.Min(close, section.Length)];
            var line = firstLine + LineCount(section[..i]) - 1;
            // [assembly: ...] or [type: ...]: an attribute target.
            if (TargetPattern().Match(inner) is { Success: true } target)
            {
                inner = inner[target.Length..];
            }
            foreach (var usage in SplitArguments(inner))
            {
                var name = UsagePattern().Match(usage);
                if (!name.Success)
                {
                    continue;
                }
                var open = usage.IndexOf('(', name.Index + name.Length - 1);
                var arguments = "";
                if (open >= 0 && usage[name.Index..open].Trim() == name.Groups["name"].Value.Trim())
                {
                    var end = CSharpText.FindClosing(usage, open, '(', ')');
                    arguments = usage[(open + 1)..Math.Min(end, usage.Length)];
                }
                var simple = CSharpText.SimpleTypeName(name.Groups["name"].Value);
                if (simple.EndsWith("Attribute", StringComparison.Ordinal) && simple.Length > "Attribute".Length)
                {
                    simple = simple[..^"Attribute".Length];
                }
                yield return new ClassAttribute(simple, arguments, file, line);
            }
            i = close;
        }
    }

    /// <summary>Named arguments (<c>Name = value</c>) by name.</summary>
    internal static Dictionary<string, string> NamedArguments(string arguments)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var argument in SplitArguments(arguments))
        {
            var named = NamedPattern().Match(argument);
            if (named.Success)
            {
                result[named.Groups["name"].Value] = argument[named.Length..];
            }
        }
        return result;
    }

    /// <summary>
    /// A string expression's value: literals (regular, verbatim, raw) and string constants (<c>Roles.Editors</c>, or a constant
    /// of the class itself), joined by <c>+</c>; null when a part is anything else.
    /// </summary>
    internal static string? ResolveString(CSharpSourceIndex index, ClassDeclaration owner, string expression)
    {
        var value = new StringBuilder();
        foreach (var part in SplitPlus(expression))
        {
            var trimmed = part.Trim();
            if (LiteralPattern().Match(trimmed) is { Success: true } literal)
            {
                var text = literal.Groups["regular"].Success ? Regex.Unescape(literal.Groups["regular"].Value)
                    : literal.Groups["verbatim"].Success ? literal.Groups["verbatim"].Value.Replace("\"\"", "\"", StringComparison.Ordinal)
                    : literal.Groups["raw"].Value;
                value.Append(text);
                continue;
            }
            if (ConstantPattern().IsMatch(trimmed))
            {
                var names = trimmed.Split('.');
                var key = names.Length >= 2 ? $"{names[^2]}.{names[^1]}" : $"{owner.Name}.{names[0]}";
                if (index.Constants.TryGetValue(key, out var constant))
                {
                    value.Append(constant);
                    continue;
                }
            }
            return null;
        }
        return value.ToString();
    }

    /// <summary>Splits on commas outside brackets and string literals (a role list is one string with commas in it).</summary>
    internal static IEnumerable<string> SplitArguments(string text)
    {
        var depth = 0;
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '"':
                    i = SkipLiteral(text, i);
                    break;
                case '<' or '(' or '[' or '{':
                    depth++;
                    break;
                case '>' or ')' or ']' or '}':
                    depth--;
                    break;
                case ',' when depth == 0:
                    yield return text[start..i];
                    start = i + 1;
                    break;
            }
        }
        yield return text[start..];
    }

    private static IEnumerable<string> SplitPlus(string expression)
    {
        var depth = 0;
        var start = 0;
        for (var i = 0; i < expression.Length; i++)
        {
            switch (expression[i])
            {
                case '"':
                    i = SkipLiteral(expression, i);
                    break;
                case '(' or '[' or '{':
                    depth++;
                    break;
                case ')' or ']' or '}':
                    depth--;
                    break;
                case '+' when depth == 0:
                    yield return expression[start..i];
                    start = i + 1;
                    break;
            }
        }
        yield return expression[start..];
    }

    /// <summary>The index of the quote closing the literal that starts (or whose <c>@</c> prefix ends) at <paramref name="quote"/>.</summary>
    private static int SkipLiteral(string text, int quote)
    {
        if (string.CompareOrdinal(text, quote, "\"\"\"", 0, 3) == 0)
        {
            var end = text.IndexOf("\"\"\"", quote + 3, StringComparison.Ordinal);
            return end < 0 ? text.Length : end + 2;
        }
        var verbatim = quote > 0 && text[quote - 1] == '@';
        for (var i = quote + 1; i < text.Length; i++)
        {
            if (verbatim && text[i] == '"')
            {
                if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    i++;
                    continue;
                }
                return i;
            }
            if (!verbatim && text[i] == '\\')
            {
                i++;
            }
            else if (!verbatim && text[i] == '"')
            {
                return i;
            }
        }
        return text.Length;
    }

    private static IReadOnlyList<string> TypeNames(string? expression) =>
        expression is null ? [] : TypeOfPattern().Matches(expression).Select(m => CSharpText.SimpleTypeName(m.Groups["type"].Value)).Distinct().ToList();

    private static int LineCount(string text) => text.Count(c => c == '\n') + 1;

    [GeneratedRegex(@"^\s*(?<name>\w+)\s*=(?!=)")]
    private static partial Regex NamedPattern();

    [GeneratedRegex(@"^\s*\w+\s*:(?!:)")]
    private static partial Regex TargetPattern();

    [GeneratedRegex(@"^\s*(?:global::)?(?<name>[A-Za-z_][\w.]*)")]
    private static partial Regex UsagePattern();

    [GeneratedRegex(@"\btypeof\s*\(\s*(?<type>[\w.<>, ]+?)\s*\)")]
    private static partial Regex TypeOfPattern();

    [GeneratedRegex(@"^(?:""""""(?<raw>[\s\S]*?)""""""|@""(?<verbatim>(?:[^""]|"""")*)""|""(?<regular>(?:[^""\\]|\\.)*)"")$")]
    private static partial Regex LiteralPattern();

    [GeneratedRegex(@"^(?:global::)?[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*$")]
    private static partial Regex ConstantPattern();
}
