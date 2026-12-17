using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace SnapMark.Core;

/// <summary>Indentation changes: pretty-prints JSON / XML when they parse, otherwise re-indents line by line.</summary>
public static class CodeFormatter
{
    /// <param name="indent">0 keeps the original indentation (tabs are still expanded for rendering).</param>
    public static string Format(string code, CodeLanguage lang, int indent)
    {
        code = Dedent(TrimBlankLines(code.Replace("\r\n", "\n").Replace('\r', '\n')));
        if (indent <= 0) return ExpandTabs(code, 4);

        if (lang == CodeLanguages.Json && TryJson(code, indent) is { } json) return json;
        if ((lang == CodeLanguages.Xml || lang == CodeLanguages.Html) && TryXml(code, indent) is { } xml) return xml;
        return Reindent(code, indent);
    }

    /// <summary>Drops leading / trailing blank lines and trailing spaces on every line.</summary>
    public static string TrimBlankLines(string text)
    {
        var lines = text.Split('\n').Select(l => l.TrimEnd()).ToList();
        while (lines.Count > 0 && lines[0].Length == 0) lines.RemoveAt(0);
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        return string.Join('\n', lines);
    }

    /// <summary>Removes the indentation shared by every non-empty line (snippets copied from the middle of a file).</summary>
    public static string Dedent(string text)
    {
        var lines = text.Split('\n');
        string? common = null;
        foreach (var l in lines)
        {
            if (l.Trim().Length == 0) continue;
            var ws = l.Substring(0, l.Length - l.TrimStart(' ', '\t').Length);
            if (common == null) common = ws;
            else
            {
                int n = 0;
                while (n < common.Length && n < ws.Length && common[n] == ws[n]) n++;
                common = common.Substring(0, n);
            }
            if (common.Length == 0) return text;
        }
        if (string.IsNullOrEmpty(common)) return text;
        return string.Join('\n', lines.Select(l => l.StartsWith(common, StringComparison.Ordinal) ? l.Substring(common.Length) : l.TrimStart(' ', '\t')));
    }

    public static string ExpandTabs(string text, int size)
    {
        if (!text.Contains('\t')) return text;
        var sb = new StringBuilder(text.Length + 64);
        int col = 0;
        foreach (char c in text)
        {
            if (c == '\t') { int n = size - col % size; sb.Append(' ', n); col += n; }
            else { sb.Append(c); col = c == '\n' ? 0 : col + 1; }
        }
        return sb.ToString();
    }

    // ───────────────────────────── Re-indent ─────────────────────────────

    /// <summary>Detects the original indent unit (tab, 2, 3, 4 or 8 spaces) and converts every level to <paramref name="target"/> spaces.</summary>
    public static string Reindent(string code, int target)
    {
        var lines = code.Split('\n');
        int unit = DetectUnit(lines);
        var sb = new StringBuilder(code.Length + 64);
        for (int li = 0; li < lines.Length; li++)
        {
            var line = lines[li];
            int i = 0, levels = 0, spaces = 0;
            while (i < line.Length && (line[i] == ' ' || line[i] == '\t'))
            {
                if (line[i] == '\t') { levels += 1 + spaces / unit; spaces = 0; }
                else spaces++;
                i++;
            }
            levels += spaces / unit;
            int rest = spaces % unit;
            if (i < line.Length) sb.Append(' ', levels * target + rest).Append(line, i, line.Length - i);
            if (li < lines.Length - 1) sb.Append('\n');
        }
        return sb.ToString();
    }

    private static int DetectUnit(string[] lines)
    {
        var deltas = new Dictionary<int, int>();
        int prev = 0;
        foreach (var l in lines)
        {
            var t = l.TrimStart(' ');
            if (t.Length == 0 || t.StartsWith('\t')) continue;
            if (t.StartsWith('*')) continue; // block comment continuation (" * ")
            int n = l.Length - t.Length;
            int d = n - prev;
            if (d > 0) deltas[d] = deltas.GetValueOrDefault(d) + 1;
            prev = n;
        }
        if (deltas.Count == 0) return 4;
        var best = deltas.Where(p => p.Key is 2 or 3 or 4 or 8).OrderByDescending(p => p.Value).ThenBy(p => p.Key).FirstOrDefault();
        return best.Key > 0 ? best.Key : Math.Clamp(deltas.OrderByDescending(p => p.Value).First().Key, 1, 8);
    }

    // ───────────────────────────── JSON ─────────────────────────────

    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string? TryJson(string code, int indent)
    {
        try
        {
            using var doc = JsonDocument.Parse(code, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var sb = new StringBuilder(code.Length * 2);
            WriteJson(sb, doc.RootElement, 0, indent);
            return sb.ToString();
        }
        catch (JsonException) { return null; }
    }

    private static void WriteJson(StringBuilder sb, JsonElement e, int level, int indent)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
            {
                var props = e.EnumerateObject().ToList();
                if (props.Count == 0) { sb.Append("{}"); return; }
                sb.Append("{\n");
                for (int i = 0; i < props.Count; i++)
                {
                    sb.Append(' ', (level + 1) * indent).Append(JsonSerializer.Serialize(props[i].Name, Relaxed)).Append(": ");
                    WriteJson(sb, props[i].Value, level + 1, indent);
                    if (i < props.Count - 1) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append(' ', level * indent).Append('}');
                return;
            }
            case JsonValueKind.Array:
            {
                var items = e.EnumerateArray().ToList();
                if (items.Count == 0) { sb.Append("[]"); return; }
                // Short arrays of scalars stay on one line: [1, 2, 3]
                if (items.Count <= 8 && items.All(x => x.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array)) && items.Sum(x => x.GetRawText().Length) < 60)
                {
                    sb.Append('[').Append(string.Join(", ", items.Select(x => x.GetRawText()))).Append(']');
                    return;
                }
                sb.Append("[\n");
                for (int i = 0; i < items.Count; i++)
                {
                    sb.Append(' ', (level + 1) * indent);
                    WriteJson(sb, items[i], level + 1, indent);
                    if (i < items.Count - 1) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append(' ', level * indent).Append(']');
                return;
            }
            default:
                sb.Append(e.GetRawText());
                return;
        }
    }

    // ───────────────────────────── XML ─────────────────────────────

    private static string? TryXml(string code, int indent)
    {
        try
        {
            var t = code.Trim();
            bool decl = t.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase);
            var doc = XDocument.Parse(t, LoadOptions.None);
            // XDocument writes "<!DOCTYPE html []>" for an empty internal subset.
            if (doc.DocumentType is { } dt && string.IsNullOrEmpty(dt.InternalSubset)) dt.InternalSubset = null;
            var settings = new XmlWriterSettings
            {
                Indent = true, IndentChars = new string(' ', indent), OmitXmlDeclaration = !decl,
                NewLineChars = "\n", NewLineHandling = NewLineHandling.Replace, ConformanceLevel = ConformanceLevel.Document,
            };
            var sb = new StringBuilder();
            using (var w = XmlWriter.Create(new Utf8StringWriter(sb), settings)) doc.Save(w);
            return sb.ToString();
        }
        catch (XmlException) { return null; }
    }

    private sealed class Utf8StringWriter : System.IO.StringWriter
    {
        public Utf8StringWriter(StringBuilder sb) : base(sb) { }
        public override Encoding Encoding => Encoding.UTF8;
    }
}
