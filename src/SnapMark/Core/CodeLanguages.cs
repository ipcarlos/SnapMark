using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SnapMark.Core;

/// <summary>How a language is tokenized: generic C-like rules or a dedicated scanner.</summary>
public enum LangKind { Plain, Generic, Markup, Css, Json, Yaml, Markdown }

public sealed class CodeLanguage
{
    public string Name { get; init; } = "";
    public LangKind Kind { get; init; } = LangKind.Generic;
    public string[] Extensions { get; init; } = Array.Empty<string>();
    public HashSet<string> Keywords { get; init; } = new();
    public HashSet<string> Types { get; init; } = new();
    public HashSet<string> Constants { get; init; } = new();
    public string[] LineComments { get; init; } = Array.Empty<string>();
    public (string Start, string End)[] BlockComments { get; init; } = Array.Empty<(string, string)>();
    /// <summary>Single-line string delimiters.</summary>
    public string Quotes { get; init; } = "\"'";
    /// <summary>Delimiters whose strings may span lines (e.g. """ ''' `).</summary>
    public string[] MultilineQuotes { get; init; } = Array.Empty<string>();
    /// <summary>' starts a char literal only when it looks like one ('a', '\n') — Rust lifetimes, C chars.</summary>
    public bool CharLiterals { get; init; }
    public bool CaseInsensitive { get; init; }
    /// <summary>Characters that introduce a variable ($ in PHP/bash/PowerShell).</summary>
    public string VariablePrefix { get; init; } = "";
    /// <summary>@name is an annotation / decorator.</summary>
    public bool Annotations { get; init; }
    /// <summary># at the start of a line is a preprocessor directive.</summary>
    public bool Preprocessor { get; init; }
    /// <summary>Capitalised identifiers are painted as types.</summary>
    public bool CapitalizedTypes { get; init; }
    /// <summary>Verb-Noun cmdlets and -parameters (PowerShell).</summary>
    public bool PowerShellWords { get; init; }
    /// <summary>name! macros (Rust).</summary>
    public bool Macros { get; init; }

    public override string ToString() => Name;
}

public static class CodeLanguages
{
    private static HashSet<string> W(string words, bool ci = false) =>
        new(words.Split(' ', StringSplitOptions.RemoveEmptyEntries), ci ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    public static readonly CodeLanguage Plain = new() { Name = "Plain text", Kind = LangKind.Plain, Extensions = new[] { ".txt", ".log" } };

    private const string JsKeywords = "break case catch class const continue debugger default delete do else export extends finally for from function if import in instanceof let new of return static super switch this throw try typeof var void while with yield async await get set";

    public static readonly CodeLanguage CSharp = new()
    {
        Name = "C#", Extensions = new[] { ".cs", ".csx" },
        Keywords = W("abstract as base break case catch checked class const continue default delegate do else enum event explicit extern finally fixed for foreach goto if implicit in interface internal is lock namespace new operator out override params private protected public readonly ref return sealed sizeof stackalloc static struct switch this throw try typeof unchecked unsafe using virtual volatile while async await var record init get set value when where yield partial with required file global not and or nameof"),
        Types = W("bool byte char decimal double float int long object sbyte short string uint ulong ushort void dynamic nint nuint Task List Dictionary IEnumerable String Int32 DateTime Guid Exception"),
        Constants = W("true false null"),
        LineComments = new[] { "//" }, BlockComments = new[] { ("/*", "*/") },
        MultilineQuotes = new[] { "\"\"\"" }, CharLiterals = true, Preprocessor = true, CapitalizedTypes = true,
    };

    public static readonly CodeLanguage JavaScript = new()
    {
        Name = "JavaScript", Extensions = new[] { ".js", ".mjs", ".cjs", ".jsx" },
        Keywords = W(JsKeywords),
        Types = W("Array Object String Number Boolean Promise Map Set Date RegExp Error JSON Math Symbol console window document"),
        Constants = W("true false null undefined NaN Infinity"),
        LineComments = new[] { "//" }, BlockComments = new[] { ("/*", "*/") },
        MultilineQuotes = new[] { "`" }, Annotations = true, CapitalizedTypes = true,
    };

    public static readonly CodeLanguage TypeScript = new()
    {
        Name = "TypeScript", Extensions = new[] { ".ts", ".tsx", ".mts" },
        Keywords = W(JsKeywords + " interface type enum implements private public protected readonly abstract declare namespace module keyof infer is as satisfies override"),
        Types = W("string number boolean any unknown never void object bigint symbol Array Record Partial Promise Map Set Date Error Readonly Pick Omit"),
        Constants = W("true false null undefined NaN Infinity"),
        LineComments = new[] { "//" }, BlockComments = new[] { ("/*", "*/") },
        MultilineQuotes = new[] { "`" }, Annotations = true, CapitalizedTypes = true,
    };

    public static readonly CodeLanguage Python = new()
    {
        Name = "Python", Extensions = new[] { ".py", ".pyw" },
        Keywords = W("and as assert async await break class continue def del elif else except finally for from global if import in is lambda nonlocal not or pass raise return try while with yield match case self cls"),
        Types = W("int float str bool list dict set tuple bytes object type range len print isinstance super Exception"),
        Constants = W("True False None"),
        LineComments = new[] { "#" }, MultilineQuotes = new[] { "\"\"\"", "'''" }, Annotations = true, CapitalizedTypes = true,
    };

    public static readonly CodeLanguage Php = new()
    {
        Name = "PHP", Extensions = new[] { ".php", ".phtml" },
        Keywords = W("abstract and array as break callable case catch class clone const continue declare default do echo else elseif empty enddeclare endfor endforeach endif endswitch endwhile enum extends final finally fn for foreach function global goto if implements include include_once instanceof insteadof interface isset list match namespace new or print private protected public readonly require require_once return static switch throw trait try unset use var while xor yield", true),
        Types = W("int float string bool array object mixed void never iterable self parent static", true),
        Constants = W("true false null TRUE FALSE NULL __DIR__ __FILE__ __LINE__ __CLASS__"),
        LineComments = new[] { "//", "#" }, BlockComments = new[] { ("/*", "*/") },
        MultilineQuotes = new[] { "\"", "'" }, VariablePrefix = "$", CapitalizedTypes = true,
    };

    public static readonly CodeLanguage Java = new()
    {
        Name = "Java", Extensions = new[] { ".java" },
        Keywords = W("abstract assert break case catch class const continue default do else enum extends final finally for goto if implements import instanceof interface native new package private protected public return static strictfp super switch synchronized this throw throws transient try volatile while var record sealed permits yield"),
        Types = W("boolean byte char double float int long short void String Integer Long Double Boolean Object List Map Set ArrayList HashMap Optional"),
        Constants = W("true false null"),
        LineComments = new[] { "//" }, BlockComments = new[] { ("/*", "*/") },
        MultilineQuotes = new[] { "\"\"\"" }, CharLiterals = true, Annotations = true, CapitalizedTypes = true,
    };

    public static readonly CodeLanguage Cpp = new()
    {
        Name = "C / C++", Extensions = new[] { ".c", ".h", ".cpp", ".hpp", ".cc", ".cxx", ".hh" },
        Keywords = W("alignas alignof asm auto break case catch class const constexpr const_cast continue decltype default delete do dynamic_cast else enum explicit export extern for friend goto if inline mutable namespace new noexcept operator private protected public register reinterpret_cast return sizeof static static_assert static_cast struct switch template this thread_local throw try typedef typeid typename union using virtual volatile while override final concept requires co_await co_return co_yield"),
        Types = W("bool char char16_t char32_t double float int long short signed unsigned void wchar_t size_t int8_t int16_t int32_t int64_t uint8_t uint16_t uint32_t uint64_t string vector map std"),
        Constants = W("true false NULL nullptr"),
        LineComments = new[] { "//" }, BlockComments = new[] { ("/*", "*/") },
        CharLiterals = true, Preprocessor = true, CapitalizedTypes = true,
    };

    public static readonly CodeLanguage Go = new()
    {
        Name = "Go", Extensions = new[] { ".go" },
        Keywords = W("break case chan const continue default defer else fallthrough for func go goto if import interface map package range return select struct switch type var"),
        Types = W("bool byte complex64 complex128 error float32 float64 int int8 int16 int32 int64 rune string uint uint8 uint16 uint32 uint64 uintptr any make new len cap append panic recover"),
        Constants = W("true false nil iota"),
        LineComments = new[] { "//" }, BlockComments = new[] { ("/*", "*/") },
        MultilineQuotes = new[] { "`" }, CharLiterals = true, CapitalizedTypes = true,
    };

    public static readonly CodeLanguage Rust = new()
    {
        Name = "Rust", Extensions = new[] { ".rs" },
        Keywords = W("as async await break const continue crate dyn else enum extern fn for if impl in let loop match mod move mut pub ref return self Self static struct super trait type unsafe use where while"),
        Types = W("bool char f32 f64 i8 i16 i32 i64 i128 isize str u8 u16 u32 u64 u128 usize String Vec Option Result Box Rc Arc HashMap"),
        Constants = W("true false None Some Ok Err"),
        LineComments = new[] { "//" }, BlockComments = new[] { ("/*", "*/") },
        CharLiterals = true, CapitalizedTypes = true, Macros = true,
    };

    public static readonly CodeLanguage Sql = new()
    {
        Name = "SQL", Extensions = new[] { ".sql" },
        Keywords = W("add all alter and any as asc begin between by case check column commit constraint create cross database default delete desc distinct drop else end exists foreign from full group having if in index inner insert into is join key left like limit not null offset on or order outer primary procedure references replace returning right rollback select set table then top transaction trigger truncate union unique update use values view when where with", true),
        Types = W("int integer bigint smallint tinyint decimal numeric float real double varchar char text nvarchar date datetime timestamp time boolean bool blob json uuid serial", true),
        Constants = W("true false null", true),
        LineComments = new[] { "--", "#" }, BlockComments = new[] { ("/*", "*/") },
        MultilineQuotes = new[] { "'" }, CaseInsensitive = true,
    };

    public static readonly CodeLanguage Html = new() { Name = "HTML", Kind = LangKind.Markup, Extensions = new[] { ".html", ".htm", ".vue", ".svelte", ".blade.php" } };
    public static readonly CodeLanguage Xml = new() { Name = "XML", Kind = LangKind.Markup, Extensions = new[] { ".xml", ".xaml", ".svg", ".csproj", ".config", ".plist", ".xsd" } };
    public static readonly CodeLanguage Css = new()
    {
        Name = "CSS / SCSS", Kind = LangKind.Css, Extensions = new[] { ".css", ".scss", ".sass", ".less" },
        LineComments = new[] { "//" }, BlockComments = new[] { ("/*", "*/") },
    };
    public static readonly CodeLanguage Json = new() { Name = "JSON", Kind = LangKind.Json, Extensions = new[] { ".json", ".jsonc", ".geojson" }, Constants = W("true false null") };
    public static readonly CodeLanguage Yaml = new() { Name = "YAML", Kind = LangKind.Yaml, Extensions = new[] { ".yml", ".yaml" }, Constants = W("true false null yes no on off ~", true) };

    public static readonly CodeLanguage Bash = new()
    {
        Name = "Bash", Extensions = new[] { ".sh", ".bash", ".zsh" },
        Keywords = W("if then else elif fi case esac for while until do done in function select time return exit break continue local export readonly declare unset source alias shift"),
        Types = W("echo printf cd ls cat grep sed awk find curl wget sudo apt apt-get npm npx yarn pnpm git docker chmod chown mkdir rm cp mv tar ssh pip python node composer php test read"),
        Constants = W("true false"),
        LineComments = new[] { "#" }, MultilineQuotes = new[] { "\"", "'" }, VariablePrefix = "$",
    };

    public static readonly CodeLanguage PowerShell = new()
    {
        Name = "PowerShell", Extensions = new[] { ".ps1", ".psm1", ".psd1" },
        Keywords = W("begin break catch class continue data do dynamicparam else elseif end enum exit filter finally for foreach from function if in param process return switch throw trap try until using while", true),
        Types = W("string int bool switch array hashtable object PSCustomObject datetime void", true),
        Constants = W("$true $false $null", true),
        LineComments = new[] { "#" }, BlockComments = new[] { ("<#", "#>") },
        MultilineQuotes = new[] { "\"", "'" }, VariablePrefix = "$", CaseInsensitive = true, PowerShellWords = true,
    };

    public static readonly CodeLanguage Markdown = new() { Name = "Markdown", Kind = LangKind.Markdown, Extensions = new[] { ".md", ".markdown", ".mdx" } };

    public static readonly CodeLanguage[] All =
    {
        Plain, CSharp, JavaScript, TypeScript, Python, Php, Java, Cpp, Go, Rust, Sql, Html, Xml, Css, Json, Yaml, Bash, PowerShell, Markdown,
    };

    public static CodeLanguage? ByName(string? name) => All.FirstOrDefault(l => l.Name == name);

    /// <summary>Language implied by a file name typed in the window bar ("index.php" → PHP).</summary>
    public static CodeLanguage? FromFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        var f = fileName.Trim().ToLowerInvariant();
        if (f is "dockerfile" or ".bashrc" or ".zshrc" or ".env") return Bash;
        // Longest extension first so ".blade.php" beats ".php".
        return All.SelectMany(l => l.Extensions.Select(e => (l, e))).OrderByDescending(p => p.e.Length)
            .FirstOrDefault(p => f.EndsWith(p.e, StringComparison.Ordinal)).l;
    }

    // ───────────────────────────── Detection ─────────────────────────────

    public sealed record Detection(bool IsCode, CodeLanguage Language);

    private sealed record Hint(Regex Re, double Weight);

    private static Hint H(string pattern, double weight, bool ci = false) =>
        new(new Regex(pattern, RegexOptions.Multiline | RegexOptions.Compiled | (ci ? RegexOptions.IgnoreCase : 0), TimeSpan.FromMilliseconds(150)), weight);

    private static readonly Dictionary<CodeLanguage, Hint[]> Hints = new()
    {
        [Php] = new[]
        {
            H(@"<\?php", 12), H(@"\$this->", 6), H(@"^\s*namespace\s+[\w\\]+;", 6), H(@"^\s*use\s+[\w\\]+(\s+as\s+\w+)?;", 4),
            H(@"\$[a-zA-Z_]\w*\s*=[^=]", 2), H(@"\$\w+->\w+", 3), H(@"\becho\s", 2), H(@"(public|private|protected)\s+(static\s+)?function\b", 5),
            H(@"\bfunction\s+\w+\s*\(\s*(\??\w+\s+)?\$", 5), H(@"::class\b", 4), H(@"\barray\(", 2),
        },
        [JavaScript] = new[]
        {
            H(@"\b(const|let)\s+[\w{}\[\], ]+\s*=", 2), H(@"=>", 1), H(@"\bconsole\.\w+\(", 5), H(@"\bfunction\s*\w*\s*\([^$)]*\)\s*\{", 2),
            H(@"\brequire\(['""]", 4), H(@"^\s*import\s+.*\s+from\s+['""]", 4), H(@"^\s*export\s+(default|const|function|class|async)", 4),
            H(@"\b(document|window)\.\w+", 4), H(@"===|!==", 2), H(@"\bawait\s", 1), H(@"\.then\(", 2), H(@"\$\(['""]", 3), H(@"\baddEventListener\(", 4),
        },
        [TypeScript] = new[]
        {
            H(@":\s*(string|number|boolean|any|void|unknown|never)(\[\])?\s*[,;=)|{]", 5), H(@"^\s*(export\s+)?interface\s+\w+", 5),
            H(@"^\s*(export\s+)?type\s+\w+(<.*>)?\s*=", 4), H(@"\bas\s+const\b", 4), H(@"^\s*(export\s+)?enum\s+\w+", 3),
            H(@"\b(private|public|readonly)\s+\w+\s*:", 3), H(@"<\w+(\[\])?>\(", 2), H(@"\):\s*(Promise<|void|string|number|boolean)", 5),
        },
        [Python] = new[]
        {
            H(@"^\s*def\s+\w+\s*\(.*\)\s*(->\s*[^:]+)?:\s*$", 6), H(@"^\s*from\s+[\w.]+\s+import\s", 6), H(@"^\s*import\s+[\w.]+(\s+as\s+\w+)?\s*$", 3),
            H(@"^\s*class\s+\w+(\(.*\))?:\s*$", 6), H(@"^\s*(if|elif|for|while|with|try|except|else)\b.*:\s*$", 2), H(@"\bself\.\w+", 3),
            H(@"__\w+__", 3), H(@"\b(None|True|False)\b", 1), H(@"\bprint\(", 1), H(@"^\s*elif\b", 4), H(@"\bf""[^""]*\{", 3), H(@"\blambda\s+\w*:", 3),
        },
        [Java] = new[]
        {
            H(@"\bSystem\.out\.print", 7), H(@"public\s+static\s+void\s+main", 7), H(@"^\s*package\s+[\w.]+;", 7), H(@"^\s*import\s+(static\s+)?[\w.]+(\.\*)?;", 3),
            H(@"@Override\b", 4), H(@"\bString\[\]", 3), H(@"\b(private|public|protected)\s+(static\s+)?(final\s+)?[A-Z]\w*(<[^>]*>)?\s+\w+\s*[=;(]", 2),
            H(@"\b(ArrayList|HashMap|List|Map)<", 2), H(@"\bthrows\s+\w+", 4), H(@"\bextends\s+\w+\s*(implements|\{)", 2),
        },
        [CSharp] = new[]
        {
            H(@"^\s*using\s+(static\s+)?[\w.]+;", 5), H(@"^\s*namespace\s+[\w.]+\s*[;{]?\s*$", 4), H(@"\bConsole\.Write", 7),
            H(@"\{\s*get;\s*(set;|init;)?\s*\}", 7), H(@"\basync\s+Task\b", 6), H(@"\bvar\s+\w+\s*=\s*new\b", 3), H(@"\bnameof\(", 5),
            H(@"\$""[^""]*\{", 3), H(@"\bprivate\s+readonly\b", 4), H(@"\b(public|private|internal|protected)\s+(sealed\s+|static\s+|partial\s+)*(class|record|struct|interface)\s+\w+", 3),
            H(@"\b(string|int|bool|void)\s+\w+\s*\(", 1), H(@"\.(Select|Where|FirstOrDefault|ToList)\(", 3), H(@"^\s*\[\w+(\(.*\))?\]\s*$", 2),
        },
        [Cpp] = new[]
        {
            H(@"^\s*#include\s*[<""]", 9), H(@"\bstd::", 6), H(@"\bint\s+main\s*\(", 4), H(@"\b(printf|scanf|fprintf)\(", 4), H(@"\b(cout|cerr)\s*<<|\bcin\s*>>", 6),
            H(@"\b(malloc|free|sizeof)\(", 3), H(@"^\s*#define\s", 5), H(@"\btemplate\s*<", 4), H(@"\bnullptr\b", 4), H(@"\b(unsigned|size_t|uint\d+_t)\b", 2),
            H(@"\w+::\w+\(", 1), H(@"^\s*#(ifndef|ifdef|endif|pragma)\b", 5),
        },
        [Go] = new[]
        {
            H(@"^\s*package\s+\w+\s*$", 6), H(@"\bfunc\s+(\(\w+\s+\*?\w+\)\s*)?\w+\s*\(", 6), H(@":=", 3), H(@"\bfmt\.\w+\(", 6),
            H(@"^\s*import\s*\(\s*$", 4), H(@"\b(chan|defer|go func)\b", 3), H(@"\berr\s*!=\s*nil\b", 7), H(@"\[\]\w+\{", 2),
        },
        [Rust] = new[]
        {
            H(@"\bfn\s+\w+\s*(<.*>)?\s*\(", 4), H(@"\blet\s+mut\b", 7), H(@"\b(println|vec|format|panic|eprintln)!\s*[\(\[]", 7), H(@"^\s*impl\b", 4),
            H(@"\bpub\s+(fn|struct|enum|mod|trait)\b", 5), H(@"&(str|mut)\b|\b(Option|Result|Vec)<", 3), H(@"^\s*use\s+\w+(::\w+)+", 5),
            H(@"#\[derive\(", 7), H(@"\bmatch\s+\w+\s*\{", 2), H(@"->\s*(Self|Result|Option|\w+)\s*\{", 1),
        },
        [Sql] = new[]
        {
            H(@"\bSELECT\b[\s\S]{1,400}?\bFROM\b", 6, true), H(@"\bINSERT\s+INTO\b", 7, true), H(@"\bUPDATE\s+\w+\s+SET\b", 7, true),
            H(@"\bCREATE\s+(OR\s+REPLACE\s+)?(TABLE|INDEX|VIEW|DATABASE|PROCEDURE|FUNCTION)\b", 7, true), H(@"\bALTER\s+TABLE\b", 7, true),
            H(@"\bDELETE\s+FROM\b", 7, true), H(@"\b(INNER|LEFT|RIGHT|OUTER)?\s*JOIN\b.*\bON\b", 3, true), H(@"\b(GROUP|ORDER)\s+BY\b", 3, true),
            H(@"\bWHERE\b", 1, true), H(@"\b(VARCHAR|PRIMARY\s+KEY|FOREIGN\s+KEY|AUTO_INCREMENT|NOT\s+NULL)\b", 4, true),
        },
        [Html] = new[]
        {
            H(@"<!DOCTYPE\s+html", 12, true), H(@"<(html|head|body|div|span|section|article|nav|header|footer|main|ul|ol|li|table|tr|td|form|input|button|label|select|img|a|p|h[1-6]|script|style|link|meta)\b[^>]*>", 3, true),
            H(@"</(div|span|p|a|li|ul|section|button|body|html|head|h[1-6]|td|tr|table|form|label|script|style)>", 2, true), H(@"\b(class|href|src|id|style)=""", 2),
        },
        [Xml] = new[]
        {
            H(@"<\?xml\b", 12), H(@"<\w+:\w+[\s>]", 3), H(@"\bxmlns(:\w+)?=""", 5), H(@"</\w+(:\w+)?>", 1), H(@"<\w+[^>]*/>", 1),
        },
        [Css] = new[]
        {
            H(@"^\s*[.#]?[\w-]+([\s,>+~]+[.#:]{0,2}[\w-]+|[.#:]{1,2}[\w-]+)*\s*\{\s*$", 3), H(@"^\s*[\w-]+\s*:\s*[^;{}]+;\s*$", 2), H(@"@(media|import|keyframes|font-face|supports|mixin|include|use)\b", 5),
            H(@"\b\d+(\.\d+)?(px|rem|em|vh|vw|vmin|ms|deg)\b", 2), H(@"#[0-9a-fA-F]{3,8}\b\s*;", 2), H(@"!important\b", 4), H(@"^\s*\$[\w-]+\s*:", 3),
            H(@"&(:[\w-]+|\.[\w-]+|--)", 3), H(@"\b(display|margin|padding|color|background|font-size|border|width|height)\s*:", 3),
        },
        [Yaml] = new[]
        {
            H(@"^\s*[\w.-]+:\s*$", 2), H(@"^\s*[\w.-]+:\s+[^\s{].*$", 1), H(@"^\s*-\s+[\w""'][\w\s.""'-]*(:\s|$)", 1), H(@"^---\s*$", 4),
            H(@"^\s*(apiVersion|kind|metadata|services|image|version|name|steps|uses|runs-on|jobs|env|dependencies):", 4),
        },
        [Bash] = new[]
        {
            H(@"^#!\s*/(usr/)?bin/(env\s+)?(ba|z)?sh", 12), H(@"^\s*(sudo|apt(-get)?|npm|npx|yarn|pnpm|git|cd|ls|echo|export|curl|wget|chmod|chown|mkdir|docker|pip3?|brew|composer|php\s+artisan|systemctl|cp|mv|rm|tar|source)\b", 3),
            H(@"^\s*(fi|done|esac)\s*$", 5), H(@";\s*then\s*$", 4), H(@"\|\s*(grep|awk|sed|xargs|sort|uniq|head|tail|wc)\b", 4), H(@"\$\(", 2), H(@"\$\{\w+", 2),
            H(@"\s&&\s", 1), H(@"\s--?[a-z][\w-]*", 0.5),
        },
        [PowerShell] = new[]
        {
            H(@"\b(Get|Set|New|Remove|Write|Invoke|Start|Stop|Add|Test|Import|Export|Select|Where|ForEach|Out|Format|Copy|Move)-[A-Z]\w+", 6, true),
            H(@"\s-(eq|ne|gt|lt|ge|le|like|notlike|match|notmatch|and|or|not|contains|in)\s", 4), H(@"\[(string|int|bool|switch|PSCustomObject|hashtable)\]", 4, true),
            H(@"\$_\.", 5), H(@"^\s*param\s*\(", 4, true), H(@"\|\s*(Where-Object|Select-Object|ForEach-Object|Sort-Object)", 5, true), H(@"\$(true|false|null)\b", 3, true),
            H(@"@\{", 2),
        },
        [Markdown] = new[]
        {
            H(@"^#{1,6}\s+\S", 3), H(@"^\s*[-*+]\s+\S", 0.5), H(@"\*\*[^*\n]+\*\*", 2), H(@"\[[^\]\n]+\]\([^)\n]+\)", 3), H(@"^```", 5), H(@"^>\s", 1),
            H(@"^\s*\d+\.\s+\S", 0.5), H(@"^\s*[-*]\s+\[[ xX]\]\s", 4), H(@"^\|.*\|\s*$", 2),
        },
    };

    private static readonly Regex CodeLine = new(@"([;{}]\s*$)|(^\s*(//|#|/\*|\*\s|--|<!--))|(^\s*<\/?\w)|(\w\s*\(.*\)\s*[{:;]?\s*$)|(^\s*[\w.$\[\]]+\s*:?=\s*\S)|(^\s*[}\])]+[;,)]*\s*$)|(=>|->|::|&&|\|\||==)", RegexOptions.Compiled, TimeSpan.FromMilliseconds(50));
    private static readonly Regex Word = new(@"\p{L}{2,}", RegexOptions.Compiled);

    public static Detection Detect(string text)
    {
        var t = text.Trim();
        if (t.Length == 0) return new(false, Plain);

        // Structured formats that parse cleanly are certainly code.
        if ((t[0] == '{' && t[^1] == '}') || (t[0] == '[' && t[^1] == ']'))
        {
            try
            {
                using var _ = JsonDocument.Parse(t, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                return new(true, Json);
            }
            catch (JsonException) { }
        }
        if (t.StartsWith("<?php", StringComparison.OrdinalIgnoreCase)) return new(true, Php);

        // Score every language; JS-family scores are shared so TypeScript only wins with TS-only syntax.
        var scores = new Dictionary<CodeLanguage, double>();
        foreach (var (lang, hints) in Hints)
        {
            double s = 0;
            foreach (var h in hints)
            {
                try { s += Math.Min(h.Re.Matches(t).Count, 6) * h.Weight; }
                catch (RegexMatchTimeoutException) { }
            }
            scores[lang] = s;
        }
        if (scores[TypeScript] > 0) scores[TypeScript] += scores[JavaScript];
        // PHP templates are mostly HTML; a single <?php block still makes it PHP.
        if (t.Contains("<?php") || t.Contains("<?=")) scores[Php] += 12;
        // YAML lookalikes: braces, semicolons or parentheses mean it isn't YAML.
        if (t.Count(c => c is ';' or '{' or '(') > 2) scores[Yaml] *= 0.2;
        if (t.StartsWith('<')) { scores[Html] += 3; scores[Xml] += 3; }

        var best = scores.OrderByDescending(p => p.Value).First();

        // How much of it reads like code rather than prose.
        var lines = t.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToArray();
        int code = 0, prose = 0;
        foreach (var l in lines)
        {
            int words = Word.Matches(l).Count;
            int symbols = l.Count(c => "{}[]();=<>$&|*/\\#@:".IndexOf(c) >= 0);
            bool codeLike;
            try { codeLike = CodeLine.IsMatch(l); } catch (RegexMatchTimeoutException) { codeLike = false; }
            if (codeLike || (l.StartsWith("    ") && symbols > 0) || l.StartsWith('\t')) code++;
            else if (words >= 4 && symbols <= words / 4) prose++;
        }
        double ratio = lines.Length == 0 ? 0 : code / (double)Math.Max(1, code + prose);

        bool markdown = best.Key == Markdown;
        bool isCode = markdown
            ? best.Value >= 8
            : (best.Value >= 5 && ratio >= 0.3) || (best.Value >= 12) || (ratio >= 0.7 && lines.Length >= 2);
        // Language is still reported for prose so forcing "Code" picks the best guess.
        return new(isCode, best.Value >= 3 ? best.Key : Plain);
    }
}
