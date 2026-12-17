using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SnapMark.Core;

public enum Tok { Plain, Keyword, Type, Function, String, Number, Comment, Operator, Variable, Tag, Attribute, Property, Constant, Meta, Punct, Heading, Emphasis }

public readonly record struct Token(int Start, int Length, Tok Kind);

/// <summary>Small, dependency-free tokenizer: good enough to colour snippets for screenshots, not a parser.</summary>
public static class SyntaxHighlighter
{
    public static List<Token> Tokenize(string text, CodeLanguage lang)
    {
        var list = new List<Token>();
        switch (lang.Kind)
        {
            case LangKind.Plain: list.Add(new Token(0, text.Length, Tok.Plain)); break;
            case LangKind.Markup: Markup(text, 0, text.Length, list, lang == CodeLanguages.Html); break;
            case LangKind.Css: Css(text, 0, text.Length, list); break;
            case LangKind.Json: Json(text, list); break;
            case LangKind.Yaml: Yaml(text, list); break;
            case LangKind.Markdown: Markdown(text, list); break;
            default: Generic(text, 0, text.Length, lang, list); break;
        }
        return list;
    }

    private static bool IsIdStart(char c) => char.IsLetter(c) || c == '_';
    private static bool IsId(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static bool At(string s, int i, string what) => string.CompareOrdinal(s, i, what, 0, what.Length) == 0;

    private static int LineEnd(string s, int i, int end)
    {
        int n = s.IndexOf('\n', i, end - i);
        return n < 0 ? end : n;
    }

    private static int NextNonSpace(string s, int i, int end)
    {
        while (i < end && (s[i] == ' ' || s[i] == '\t')) i++;
        return i;
    }

    private static int PrevNonSpace(string s, int i, int start)
    {
        while (i >= start && char.IsWhiteSpace(s[i])) i--;
        return i;
    }

    private static readonly Regex NumberRe = new(@"\G(0[xX][0-9a-fA-F_]+|0[bB][01_]+|0[oO][0-7_]+|(\d[\d_]*\.?[\d_]*|\.\d[\d_]*)([eE][+-]?\d+)?)[a-zA-Z]{0,4}", RegexOptions.Compiled);
    private static readonly Regex CharLiteralRe = new(@"\G'(\\(u\{[0-9a-fA-F]+\}|x[0-9a-fA-F]{2}|.)|[^\\'\n])'", RegexOptions.Compiled);

    /// <summary>Scans a quoted string starting at i (on the delimiter); returns the index after it.</summary>
    private static int ScanString(string s, int i, int end, string delim, bool multiline, bool escapes)
    {
        int j = i + delim.Length;
        while (j < end)
        {
            if (escapes && s[j] == '\\') { j += 2; continue; }
            if (At(s, j, delim)) return j + delim.Length;
            if (s[j] == '\n' && !multiline) return j;
            j++;
        }
        return end;
    }

    // ───────────────────────────── C-like languages ─────────────────────────────

    private static void Generic(string s, int start, int end, CodeLanguage L, List<Token> o)
    {
        int i = start, plainFrom = start;
        bool lineStart = true;

        void Flush(int upTo) { if (upTo > plainFrom) o.Add(new Token(plainFrom, upTo - plainFrom, Tok.Plain)); }
        void Emit(int from, int to, Tok k) { Flush(from); if (to > from) o.Add(new Token(from, to - from, k)); plainFrom = to; i = to; }

        while (i < end)
        {
            char c = s[i];
            if (c == '\n') { lineStart = true; i++; continue; }
            if (c == ' ' || c == '\t' || c == '\r') { i++; continue; }
            bool wasLineStart = lineStart;
            lineStart = false;

            // Block comments
            bool done = false;
            foreach (var (bs, be) in L.BlockComments)
            {
                if (!At(s, i, bs)) continue;
                int e = s.IndexOf(be, i + bs.Length, end - i - bs.Length, StringComparison.Ordinal);
                Emit(i, e < 0 ? end : e + be.Length, Tok.Comment);
                done = true;
                break;
            }
            if (done) continue;

            // Preprocessor (#include, #region …) before # line comments
            if (L.Preprocessor && c == '#' && wasLineStart) { Emit(i, LineEnd(s, i, end), Tok.Meta); continue; }

            foreach (var lc in L.LineComments)
            {
                if (!At(s, i, lc)) continue;
                // "#" inside PHP "$a#b" is rare; "//" in URLs inside strings never gets here.
                Emit(i, LineEnd(s, i, end), Tok.Comment);
                done = true;
                break;
            }
            if (done) continue;

            // C# verbatim / interpolated strings
            if (L == CodeLanguages.CSharp && (At(s, i, "@\"") || At(s, i, "$@\"") || At(s, i, "@$\"")))
            {
                int q = s.IndexOf('"', i);
                int j = q + 1;
                while (j < end) { if (s[j] == '"') { if (j + 1 < end && s[j + 1] == '"') { j += 2; continue; } j++; break; } j++; }
                Emit(i, Math.Min(j, end), Tok.String);
                continue;
            }
            if (L == CodeLanguages.CSharp && c == '$' && i + 1 < end && s[i + 1] == '"')
            {
                Emit(i, ScanString(s, i + 1, end, "\"", false, true), Tok.String);
                continue;
            }
            // Python prefixes f"", r"", b""
            if (L == CodeLanguages.Python && (c is 'f' or 'r' or 'b' or 'F' or 'R' or 'B') && i + 1 < end && (s[i + 1] == '"' || s[i + 1] == '\'')
                && (i == start || !IsId(s[i - 1])))
            {
                int q = i + 1;
                string d = At(s, q, "\"\"\"") ? "\"\"\"" : At(s, q, "'''") ? "'''" : s[q].ToString();
                Emit(i, ScanString(s, q, end, d, d.Length == 3, c is not ('r' or 'R')), Tok.String);
                continue;
            }

            // Multi-line strings (""" ''' `)
            string? ml = null;
            foreach (var d in L.MultilineQuotes) if (At(s, i, d) && (ml == null || d.Length > ml.Length)) ml = d;
            if (ml != null && !(ml == "'" && L.CharLiterals))
            {
                Emit(i, ScanString(s, i, end, ml, true, !(L == CodeLanguages.Bash && ml == "'")), Tok.String);
                continue;
            }

            if (c == '\'' && L.CharLiterals)
            {
                var m = CharLiteralRe.Match(s, i);
                if (m.Success && i + m.Length <= end) { Emit(i, i + m.Length, Tok.String); continue; }
                // Rust lifetime / label: 'a
                if (L == CodeLanguages.Rust && i + 1 < end && IsIdStart(s[i + 1]))
                {
                    int j = i + 1; while (j < end && IsId(s[j])) j++;
                    Emit(i, j, Tok.Meta);
                    continue;
                }
                i++;
                continue;
            }
            if (L.Quotes.IndexOf(c) >= 0)
            {
                Emit(i, ScanString(s, i, end, c.ToString(), false, true), Tok.String);
                continue;
            }

            // Numbers (not part of an identifier)
            if ((char.IsDigit(c) || (c == '.' && i + 1 < end && char.IsDigit(s[i + 1]))) && (i == start || !IsId(s[i - 1])))
            {
                var m = NumberRe.Match(s, i);
                if (m.Success && m.Length > 0) { Emit(i, Math.Min(end, i + m.Length), Tok.Number); continue; }
            }

            // Variables: $name, ${name}, $1
            if (L.VariablePrefix.IndexOf(c) >= 0 && i + 1 < end)
            {
                int j = i + 1;
                if (s[j] == '{') { int e = s.IndexOf('}', j); j = e < 0 || e > end ? j + 1 : e + 1; }
                else if (s[j] == '(' ) { i++; continue; }
                else
                {
                    if (L == CodeLanguages.PowerShell && At(s, j, "env:")) j += 4;
                    while (j < end && (IsId(s[j]) || (L == CodeLanguages.Bash && "@#?*!".IndexOf(s[j]) >= 0 && j == i + 1))) j++;
                }
                if (j > i + 1)
                {
                    string name = s.Substring(i, j - i);
                    Emit(i, j, L.Constants.Contains(name) ? Tok.Constant : name == "$this" ? Tok.Keyword : Tok.Variable);
                    continue;
                }
            }

            // Annotations / decorators
            if (L.Annotations && c == '@' && i + 1 < end && IsIdStart(s[i + 1]))
            {
                int j = i + 1; while (j < end && (IsId(s[j]) || s[j] == '.')) j++;
                Emit(i, j, Tok.Meta);
                continue;
            }

            // PowerShell -parameters / -operators
            if (L.PowerShellWords && c == '-' && i + 1 < end && char.IsLetter(s[i + 1]) && (i == start || char.IsWhiteSpace(s[i - 1]) || s[i - 1] == '('))
            {
                int j = i + 1; while (j < end && IsId(s[j])) j++;
                Emit(i, j, Tok.Keyword);
                continue;
            }

            if (IsIdStart(c))
            {
                int j = i + 1;
                while (j < end && IsId(s[j])) j++;
                // PowerShell Verb-Noun
                if (L.PowerShellWords) while (j + 1 < end && s[j] == '-' && char.IsUpper(s[j + 1])) { j++; while (j < end && IsId(s[j])) j++; }
                string word = s.Substring(i, j - i);
                int next = NextNonSpace(s, j, end);
                int prev = PrevNonSpace(s, i - 1, start);
                Tok kind;
                if (L.Constants.Contains(word)) kind = Tok.Constant;
                else if (L.Keywords.Contains(word)) kind = Tok.Keyword;
                else if (L.Macros && j < end && s[j] == '!') { kind = Tok.Function; j++; }
                else if (L.Types.Contains(word)) kind = Tok.Type;
                else if (next < end && s[next] == '(') kind = Tok.Function;
                else if (L.PowerShellWords && word.Contains('-')) kind = Tok.Function;
                else if (prev >= start && s[prev] == '.' && L.Kind == LangKind.Generic && !L.CaseInsensitive) kind = Tok.Property;
                else if (L.CapitalizedTypes && char.IsUpper(word[0]) && word.Length > 1 && !IsAllCaps(word)) kind = Tok.Type;
                else if (L.CapitalizedTypes && IsAllCaps(word) && word.Length > 1) kind = Tok.Constant;
                else kind = Tok.Plain;
                if (kind == Tok.Plain) i = j; else Emit(i, j, kind);
                continue;
            }

            if ("+-*/%=<>!&|^~?:".IndexOf(c) >= 0)
            {
                int j = i + 1; while (j < end && "+-*/%=<>!&|^~?:".IndexOf(s[j]) >= 0 && j - i < 3) j++;
                Emit(i, j, Tok.Operator);
                continue;
            }
            i++;
        }
        Flush(end);
    }

    private static bool IsAllCaps(string w)
    {
        bool letter = false;
        foreach (var ch in w) { if (char.IsLower(ch)) return false; if (char.IsLetter(ch)) letter = true; }
        return letter;
    }

    // ───────────────────────────── HTML / XML ─────────────────────────────

    private static void Markup(string s, int start, int end, List<Token> o, bool html)
    {
        int i = start, plainFrom = start;
        void Flush(int upTo) { if (upTo > plainFrom) o.Add(new Token(plainFrom, upTo - plainFrom, Tok.Plain)); plainFrom = upTo; }
        void Emit(int from, int to, Tok k) { Flush(from); if (to > from) o.Add(new Token(from, to - from, k)); plainFrom = to; i = to; }

        while (i < end)
        {
            char c = s[i];
            if (At(s, i, "<!--"))
            {
                int e = s.IndexOf("-->", i + 4, end - i - 4, StringComparison.Ordinal);
                Emit(i, e < 0 ? end : e + 3, Tok.Comment);
                continue;
            }
            if (At(s, i, "<?php") || At(s, i, "<?="))
            {
                int e = s.IndexOf("?>", i, end - i, StringComparison.Ordinal);
                int stop = e < 0 ? end : e;
                int open = At(s, i, "<?php") ? 5 : 3;
                Emit(i, i + open, Tok.Meta);
                Flush(i);
                var inner = new List<Token>();
                Generic(s, i, stop, CodeLanguages.Php, inner);
                o.AddRange(inner);
                plainFrom = i = stop;
                if (e >= 0) Emit(e, e + 2, Tok.Meta);
                continue;
            }
            if (At(s, i, "<!") || At(s, i, "<?"))
            {
                int e = s.IndexOf('>', i);
                Emit(i, e < 0 || e >= end ? end : e + 1, Tok.Meta);
                continue;
            }
            if (At(s, i, "<![CDATA["))
            {
                int e = s.IndexOf("]]>", i, end - i, StringComparison.Ordinal);
                Emit(i, e < 0 ? end : e + 3, Tok.String);
                continue;
            }
            if (c == '<' && i + 1 < end && (IsIdStart(s[i + 1]) || s[i + 1] == '/'))
            {
                int j = i + 1;
                bool closing = s[j] == '/';
                if (closing) j++;
                Emit(i, j, Tok.Punct);
                int n = j; while (n < end && (IsId(s[n]) || s[n] is ':' or '-' or '.')) n++;
                string tag = s.Substring(j, n - j).ToLowerInvariant();
                Emit(j, n, Tok.Tag);
                // Attributes
                while (i < end && s[i] != '>')
                {
                    char a = s[i];
                    if (At(s, i, "/>")) break;
                    if (a == '"' || a == '\'') { Emit(i, ScanString(s, i, end, a.ToString(), true, false), Tok.String); continue; }
                    if (a == '=') { Emit(i, i + 1, Tok.Operator); continue; }
                    if (IsIdStart(a) || a is '@' or ':' or '#' or '*' or '[' or '(' or 'v')
                    {
                        int k = i + 1; while (k < end && !char.IsWhiteSpace(s[k]) && s[k] is not ('=' or '>' or '/' or '"' or '\'')) k++;
                        Emit(i, k, Tok.Attribute);
                        continue;
                    }
                    i++;
                }
                int close = i;
                if (At(s, i, "/>")) close = i + 2; else if (i < end) close = i + 1;
                Emit(i, Math.Min(close, end), Tok.Punct);
                // Embedded script / style blocks
                if (html && !closing && (tag == "script" || tag == "style"))
                {
                    int e = s.IndexOf("</" + tag, i, end - i, StringComparison.OrdinalIgnoreCase);
                    int stop = e < 0 ? end : e;
                    Flush(i);
                    if (tag == "script") Generic(s, i, stop, CodeLanguages.JavaScript, o); else Css(s, i, stop, o);
                    plainFrom = i = stop;
                }
                continue;
            }
            if (c == '&')
            {
                int j = i + 1; while (j < end && j - i < 10 && (char.IsLetterOrDigit(s[j]) || s[j] == '#')) j++;
                if (j < end && s[j] == ';') { Emit(i, j + 1, Tok.Constant); continue; }
            }
            if (At(s, i, "{{"))
            {
                int e = s.IndexOf("}}", i, end - i, StringComparison.Ordinal);
                Emit(i, e < 0 ? end : e + 2, Tok.Variable);
                continue;
            }
            i++;
        }
        Flush(end);
    }

    // ───────────────────────────── CSS / SCSS ─────────────────────────────

    private static readonly Regex CssNumber = new(@"\G-?(\d+\.?\d*|\.\d+)(px|rem|em|vh|vw|vmin|vmax|%|s|ms|deg|fr|ch|ex|pt|dpi|x)?", RegexOptions.Compiled);

    private static void Css(string s, int start, int end, List<Token> o)
    {
        int i = start, plainFrom = start, depth = 0;
        bool inValue = false;
        void Flush(int upTo) { if (upTo > plainFrom) o.Add(new Token(plainFrom, upTo - plainFrom, Tok.Plain)); plainFrom = upTo; }
        void Emit(int from, int to, Tok k) { Flush(from); if (to > from) o.Add(new Token(from, to - from, k)); plainFrom = to; i = to; }

        while (i < end)
        {
            char c = s[i];
            if (At(s, i, "/*")) { int e = s.IndexOf("*/", i + 2, end - i - 2, StringComparison.Ordinal); Emit(i, e < 0 ? end : e + 2, Tok.Comment); continue; }
            if (At(s, i, "//") && (i == start || s[i - 1] != ':')) { Emit(i, LineEnd(s, i, end), Tok.Comment); continue; }
            if (c == '"' || c == '\'') { Emit(i, ScanString(s, i, end, c.ToString(), false, true), Tok.String); continue; }
            if (c == '{') { depth++; inValue = false; Emit(i, i + 1, Tok.Punct); continue; }
            if (c == '}') { depth = Math.Max(0, depth - 1); inValue = false; Emit(i, i + 1, Tok.Punct); continue; }
            if (c == ';') { inValue = false; Emit(i, i + 1, Tok.Punct); continue; }
            if (c == '@')
            {
                int j = i + 1; while (j < end && (IsId(s[j]) || s[j] == '-')) j++;
                Emit(i, j, Tok.Keyword);
                continue;
            }
            if (c == '$' || (c == '-' && At(s, i, "--")))
            {
                int j = i + (c == '$' ? 1 : 2); while (j < end && (IsId(s[j]) || s[j] == '-')) j++;
                Emit(i, j, Tok.Variable);
                continue;
            }
            if (c == '!' && i + 1 < end && char.IsLetter(s[i + 1])) { int j = i + 1; while (j < end && IsId(s[j])) j++; Emit(i, j, Tok.Keyword); continue; }

            if (inValue)
            {
                if (c == '#' ) { int j = i + 1; while (j < end && Uri.IsHexDigit(s[j])) j++; Emit(i, j, Tok.Number); continue; }
                if (char.IsDigit(c) || (c is '.' or '-' && i + 1 < end && char.IsDigit(s[i + 1])))
                {
                    var m = CssNumber.Match(s, i);
                    if (m.Success && (i == start || !IsId(s[i - 1]))) { Emit(i, i + m.Length, Tok.Number); continue; }
                }
                if (IsIdStart(c) || c == '-')
                {
                    int j = i + 1; while (j < end && (IsId(s[j]) || s[j] == '-')) j++;
                    Emit(i, j, j < end && s[j] == '(' ? Tok.Function : Tok.Constant);
                    continue;
                }
                i++;
                continue;
            }

            // Selector or property name: decide by what ends the statement.
            if (IsIdStart(c) || c is '-' or '.' or '#' or ':' or '&' or '*' or '[')
            {
                int stmtEnd = i;
                while (stmtEnd < end && s[stmtEnd] is not ('{' or ';' or '}')) stmtEnd++;
                bool selector = stmtEnd < end && s[stmtEnd] == '{';
                int colon = s.IndexOf(':', i, stmtEnd - i);
                if (depth > 0 && !selector && colon > i && IsIdStart(c) || (depth > 0 && !selector && c == '-'))
                {
                    int j = i; while (j < end && (IsId(s[j]) || s[j] == '-')) j++;
                    Emit(i, j, Tok.Property);
                    int k = NextNonSpace(s, j, end);
                    if (k < end && s[k] == ':') { Emit(k, k + 1, Tok.Punct); inValue = true; }
                    continue;
                }
                // Selector pieces
                if (c == '.' || c == '#') { int j = i + 1; while (j < end && (IsId(s[j]) || s[j] == '-')) j++; Emit(i, j, c == '.' ? Tok.Type : Tok.Function); continue; }
                if (c == ':') { int j = i + 1; if (j < end && s[j] == ':') j++; while (j < end && (IsId(s[j]) || s[j] == '-')) j++; Emit(i, j, Tok.Meta); continue; }
                if (c == '[') { int e = s.IndexOf(']', i); Emit(i, e < 0 || e >= end ? end : e + 1, Tok.Attribute); continue; }
                if (c == '&' || c == '*') { Emit(i, i + 1, Tok.Operator); continue; }
                int n = i + 1; while (n < end && (IsId(s[n]) || s[n] == '-')) n++;
                Emit(i, n, Tok.Tag);
                continue;
            }
            if (c is '>' or '+' or '~' or ',') { Emit(i, i + 1, Tok.Operator); continue; }
            i++;
        }
        Flush(end);
    }

    // ───────────────────────────── JSON ─────────────────────────────

    private static void Json(string s, List<Token> o)
    {
        int i = 0, end = s.Length, plainFrom = 0;
        void Flush(int upTo) { if (upTo > plainFrom) o.Add(new Token(plainFrom, upTo - plainFrom, Tok.Plain)); plainFrom = upTo; }
        void Emit(int from, int to, Tok k) { Flush(from); if (to > from) o.Add(new Token(from, to - from, k)); plainFrom = to; i = to; }
        while (i < end)
        {
            char c = s[i];
            if (At(s, i, "//")) { Emit(i, LineEnd(s, i, end), Tok.Comment); continue; }
            if (At(s, i, "/*")) { int e = s.IndexOf("*/", i + 2, StringComparison.Ordinal); Emit(i, e < 0 ? end : e + 2, Tok.Comment); continue; }
            if (c == '"')
            {
                int j = ScanString(s, i, end, "\"", false, true);
                int k = NextNonSpace(s, j, end);
                Emit(i, j, k < end && s[k] == ':' ? Tok.Property : Tok.String);
                continue;
            }
            if (c == '-' || char.IsDigit(c))
            {
                var m = NumberRe.Match(s, c == '-' ? i + 1 : i);
                if (m.Success) { Emit(i, (c == '-' ? i + 1 : i) + m.Length, Tok.Number); continue; }
            }
            if (IsIdStart(c))
            {
                int j = i; while (j < end && IsId(s[j])) j++;
                Emit(i, j, Tok.Constant);
                continue;
            }
            if ("{}[],:".IndexOf(c) >= 0) { Emit(i, i + 1, Tok.Punct); continue; }
            i++;
        }
        Flush(end);
    }

    // ───────────────────────────── YAML ─────────────────────────────

    private static readonly Regex YamlKey = new(@"\G(\s*)(-\s+)?([^\s#:'""][^#:]*?|""[^""]*""|'[^']*')\s*:(?=\s|$)", RegexOptions.Compiled);

    private static void Yaml(string s, List<Token> o)
    {
        int pos = 0;
        while (pos <= s.Length)
        {
            int eol = s.IndexOf('\n', pos);
            if (eol < 0) eol = s.Length;
            YamlLine(s, pos, eol, o);
            if (eol < s.Length) o.Add(new Token(eol, 1, Tok.Plain));
            pos = eol + 1;
        }
    }

    private static void YamlLine(string s, int start, int end, List<Token> o)
    {
        int i = start, plainFrom = start;
        void Flush(int upTo) { if (upTo > plainFrom) o.Add(new Token(plainFrom, upTo - plainFrom, Tok.Plain)); plainFrom = upTo; }
        void Emit(int from, int to, Tok k) { Flush(from); if (to > from) o.Add(new Token(from, to - from, k)); plainFrom = to; i = to; }

        var line = s.Substring(start, end - start).TrimEnd('\r');
        if (line.Trim() is "---" or "...") { Emit(start, end, Tok.Meta); return; }
        var m = YamlKey.Match(s, start);
        if (m.Success && start + m.Length <= end)
        {
            var dash = m.Groups[2];
            if (dash.Success) Emit(dash.Index, dash.Index + 1, Tok.Operator);
            var key = m.Groups[3];
            Emit(key.Index, key.Index + key.Length, Tok.Property);
            Emit(start + m.Length - 1, start + m.Length, Tok.Punct);
        }
        else
        {
            int k = NextNonSpace(s, i, end);
            if (k < end && s[k] == '-' && (k + 1 >= end || s[k + 1] == ' ')) Emit(k, k + 1, Tok.Operator);
        }
        // Value
        while (i < end)
        {
            char c = s[i];
            if (c == '#' && (i == start || char.IsWhiteSpace(s[i - 1]))) { Emit(i, end, Tok.Comment); break; }
            if (c == '"' || c == '\'') { Emit(i, ScanString(s, i, end, c.ToString(), false, c == '"'), Tok.String); continue; }
            if (c is '&' or '*' && i + 1 < end && IsId(s[i + 1])) { int j = i + 1; while (j < end && (IsId(s[j]) || s[j] == '-')) j++; Emit(i, j, Tok.Variable); continue; }
            if (c is '|' or '>' && NextNonSpace(s, i + 1, end) >= end - 1) { Emit(i, i + 1, Tok.Operator); continue; }
            if (c == '!' && i + 1 < end && s[i + 1] != ' ') { int j = i + 1; while (j < end && !char.IsWhiteSpace(s[j])) j++; Emit(i, j, Tok.Meta); continue; }
            if (!char.IsWhiteSpace(c))
            {
                // A scalar: number / constant / plain string until a comment
                int j = i; while (j < end && !(s[j] == '#' && char.IsWhiteSpace(s[j - 1]))) j++;
                string word = s.Substring(i, j - i).TrimEnd();
                int stop = i + word.Length;
                if (CodeLanguages.Yaml.Constants.Contains(word)) Emit(i, stop, Tok.Constant);
                else if (double.TryParse(word, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _)) Emit(i, stop, Tok.Number);
                else if (word.StartsWith('[') || word.StartsWith('{')) i = stop;
                else Emit(i, stop, Tok.String);
                continue;
            }
            i++;
        }
        Flush(end);
    }

    // ───────────────────────────── Markdown ─────────────────────────────

    private static readonly Regex MdInline = new(@"(`[^`\n]+`)|(\*\*[^*\n]+\*\*|__[^_\n]+__)|(\*[^*\s][^*\n]*\*|_[^_\s][^_\n]*_)|(!?\[[^\]\n]*\]\([^)\n]*\))|(<https?://[^>\s]+>|https?://\S+)", RegexOptions.Compiled);

    private static void Markdown(string s, List<Token> o)
    {
        int pos = 0;
        bool fence = false;
        while (pos <= s.Length)
        {
            int eol = s.IndexOf('\n', pos);
            if (eol < 0) eol = s.Length;
            string line = s.Substring(pos, eol - pos);
            string t = line.TrimStart();
            int indent = line.Length - t.Length;

            if (t.StartsWith("```") || t.StartsWith("~~~"))
            {
                fence = !fence;
                o.Add(new Token(pos, eol - pos, Tok.Meta));
            }
            else if (fence) o.Add(new Token(pos, eol - pos, Tok.String));
            else if (Regex.IsMatch(t, @"^#{1,6}\s")) o.Add(new Token(pos, eol - pos, Tok.Heading));
            else if (t.StartsWith('>')) o.Add(new Token(pos, eol - pos, Tok.Comment));
            else if (Regex.IsMatch(t, @"^([-*_]\s*){3,}$")) o.Add(new Token(pos, eol - pos, Tok.Meta));
            else
            {
                int start = pos;
                var lm = Regex.Match(t, @"^([-*+]|\d+[.)])\s+(\[[ xX]\]\s+)?");
                if (lm.Success)
                {
                    if (indent > 0) o.Add(new Token(pos, indent, Tok.Plain));
                    o.Add(new Token(pos + indent, lm.Length, Tok.Operator));
                    start = pos + indent + lm.Length;
                }
                int p = start;
                foreach (Match m in MdInline.Matches(s.Substring(start, eol - start)))
                {
                    int a = start + m.Index;
                    if (a > p) o.Add(new Token(p, a - p, Tok.Plain));
                    Tok k = m.Groups[1].Success ? Tok.String : m.Groups[2].Success ? Tok.Keyword : m.Groups[3].Success ? Tok.Emphasis : m.Groups[4].Success ? Tok.Function : Tok.Attribute;
                    o.Add(new Token(a, m.Length, k));
                    p = a + m.Length;
                }
                if (eol > p) o.Add(new Token(p, eol - p, Tok.Plain));
            }
            if (eol < s.Length) o.Add(new Token(eol, 1, Tok.Plain));
            pos = eol + 1;
        }
    }
}
