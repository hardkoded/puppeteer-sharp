using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PuppeteerSharp.QueryHandlers
{
    /// <summary>
    /// Parses Puppeteer-specific selectors (P-selectors) that extend CSS with
    /// deep combinators (>>> and >>>>) and pseudo-elements (::-p-text, ::-p-xpath, ::-p-aria, etc.).
    /// Port of upstream PSelectorParser.ts.
    /// </summary>
    internal static class PSelectorParser
    {
        private const string CombinatorDescendent = ">>>";
        private const string CombinatorChild = ">>>>";

        private static readonly Regex _escapeRegexp = new(@"\\[\s\S]", RegexOptions.Compiled);

        /// <summary>
        /// Parses a P-selector string into a structured representation.
        /// </summary>
        /// <param name="selector">The selector string to parse.</param>
        /// <returns>A tuple of (selectorList as JSON, isPureCSS, hasPseudoClasses, hasAria).</returns>
        /// <exception cref="PuppeteerException">The selector is malformed.</exception>
        internal static (
            string JsonSelector,
            bool IsPureCSS,
            bool HasPseudoClasses,
            bool HasAria
        ) ParsePSelectors(string selector)
        {
            var end = selector.Length;
            var i = SkipWhitespaceAndComments(selector, 0, end);
            if (i >= end)
            {
                return ("[]", true, false, false);
            }

            var isPureCSS = true;
            var hasAria = false;
            var hasPseudoClasses = false;

            // A compound selector holds CSS strings and pseudo selectors. A complex selector
            // alternates compound selectors and combinators.
            var compoundSelector = new List<object>();
            var complexSelector = new List<object> { compoundSelector };
            var selectors = new List<List<object>> { complexSelector };

            var cssParts = new StringBuilder();
            var sliceStart = -1;
            var sliceEnd = -1;

            void AppendSlice()
            {
                if (sliceStart != -1)
                {
                    cssParts.Append(selector, sliceStart, sliceEnd - sliceStart);
                    sliceStart = -1;
                    sliceEnd = -1;
                }
            }

            void AppendRaw(int start, int stop)
            {
                if (sliceStart != -1 && sliceEnd != start)
                {
                    AppendSlice();
                }

                if (sliceStart == -1)
                {
                    sliceStart = start;
                }

                sliceEnd = stop;
            }

            void AppendChar(char value)
            {
                AppendSlice();
                cssParts.Append(value);
            }

            void FlushCSS()
            {
                AppendSlice();
                if (cssParts.Length > 0)
                {
                    compoundSelector.Add(cssParts.ToString());
                    cssParts.Clear();
                }
            }

            while (i < end)
            {
                var code = selector[i];

                // CSS comment: discarded without producing whitespace.
                if (IsCommentStart(selector, i, end))
                {
                    var commentStart = i;
                    while (IsCommentStart(selector, i, end))
                    {
                        i = SkipComment(selector, i, end);
                    }

                    if (
                        commentStart > 0
                        && i < end
                        && IsIdentChar(selector[commentStart - 1])
                        && (IsIdentChar(selector[i]) || selector[i] == '\\')
                    )
                    {
                        throw new PuppeteerException(
                            $"Unexpected token after comment at index {i}"
                        );
                    }

                    continue;
                }

                // CSS whitespace: collapses into a single ' ' unless adjacent to EOF, ',',
                // or a combinator.
                if (IsWhitespace(code))
                {
                    i = SkipWhitespaceAndComments(selector, i + 1, end);
                    if (i < end && selector[i] != ',' && !IsCombinatorStart(selector, i, end))
                    {
                        AppendChar(' ');
                    }

                    continue;
                }

                // Comma: starts a new complex selector branch.
                if (code == ',')
                {
                    FlushCSS();
                    compoundSelector = new List<object>();
                    complexSelector = new List<object> { compoundSelector };
                    selectors.Add(complexSelector);
                    i = SkipWhitespaceAndComments(selector, i + 1, end);
                    continue;
                }

                // Child or deep combinators: '>', '>>>', '>>>>'.
                if (code == '>')
                {
                    if (i + 2 < end && selector[i + 1] == '>' && selector[i + 2] == '>')
                    {
                        isPureCSS = false;
                        FlushCSS();
                        compoundSelector = new List<object>();
                        if (i + 3 < end && selector[i + 3] == '>')
                        {
                            complexSelector.Add(CombinatorChild);
                            i = SkipWhitespaceAndComments(selector, i + 4, end);
                        }
                        else
                        {
                            complexSelector.Add(CombinatorDescendent);
                            i = SkipWhitespaceAndComments(selector, i + 3, end);
                        }

                        complexSelector.Add(compoundSelector);
                    }
                    else
                    {
                        AppendRaw(i, i + 1);
                        i = SkipWhitespaceAndComments(selector, i + 1, end);
                    }

                    continue;
                }

                // Sibling combinators: '+', '~'.
                if (code is '+' or '~')
                {
                    AppendRaw(i, i + 1);
                    i = SkipWhitespaceAndComments(selector, i + 1, end);
                    continue;
                }

                // Column combinator '||' or namespace prefix '|'.
                if (code == '|')
                {
                    if (i + 1 < end && selector[i + 1] == '|')
                    {
                        AppendRaw(i, i + 2);
                        i = SkipWhitespaceAndComments(selector, i + 2, end);
                        continue;
                    }

                    if (
                        i + 1 >= end
                        || (
                            selector[i + 1] != '*'
                            && !IsIdentChar(selector[i + 1])
                            && selector[i + 1] != '\\'
                        )
                    )
                    {
                        throw new PuppeteerException($"Unexpected '|' at index {i}");
                    }

                    AppendRaw(i, i + 1);
                    i++;
                    continue;
                }

                // Attribute selector '[...]'.
                if (code == '[')
                {
                    var next = ScanAttribute(selector, i, end);
                    AppendRaw(i, next);
                    i = next;
                    continue;
                }

                // Pseudo-element '::...' or pseudo-class ':...'.
                if (code == ':')
                {
                    if (i + 1 < end && selector[i + 1] == ':')
                    {
                        var nameStart = i + 2;
                        var nameEnd = ScanIdent(selector, nameStart, end);
                        if (nameEnd == nameStart)
                        {
                            throw new PuppeteerException($"Unexpected '::' at index {i}");
                        }

                        var name = selector.Substring(nameStart, nameEnd - nameStart);
                        if (name.StartsWith("-p-", StringComparison.Ordinal))
                        {
                            isPureCSS = false;
                            FlushCSS();
                            var pName = name.Substring(3);
                            if (pName == "aria")
                            {
                                hasAria = true;
                            }

                            var rawArg = string.Empty;
                            if (nameEnd < end && selector[nameEnd] == '(')
                            {
                                var parensEnd = ScanPParens(selector, nameEnd, end);
                                rawArg = selector.Substring(nameEnd + 1, parensEnd - nameEnd - 2);
                                i = parensEnd;
                            }
                            else
                            {
                                i = nameEnd;
                            }

                            compoundSelector.Add(new PseudoSelector(pName, Unquote(rawArg)));
                        }
                        else
                        {
                            var tokenEnd = nameEnd;
                            if (tokenEnd < end && selector[tokenEnd] == '(')
                            {
                                tokenEnd = ScanCssParens(selector, tokenEnd, end);
                            }

                            AppendRaw(i, tokenEnd);
                            i = tokenEnd;
                        }
                    }
                    else
                    {
                        var nameStart = i + 1;
                        var nameEnd = ScanIdent(selector, nameStart, end);
                        if (nameEnd == nameStart)
                        {
                            throw new PuppeteerException($"Unexpected ':' at index {i}");
                        }

                        hasPseudoClasses = true;
                        var tokenEnd = nameEnd;
                        if (tokenEnd < end && selector[tokenEnd] == '(')
                        {
                            tokenEnd = ScanCssParens(selector, tokenEnd, end);
                        }

                        AppendRaw(i, tokenEnd);
                        i = tokenEnd;
                    }

                    continue;
                }

                // ID '#' or class '.' selector.
                if (code is '#' or '.')
                {
                    var nameStart = i + 1;
                    var nameEnd = ScanIdent(selector, nameStart, end);
                    if (nameEnd == nameStart)
                    {
                        throw new PuppeteerException($"Unexpected '{code}' at index {i}");
                    }

                    AppendRaw(i, nameEnd);
                    i = nameEnd;
                    continue;
                }

                // Nesting '&' or universal '*' selector.
                if (code is '&' or '*')
                {
                    AppendRaw(i, i + 1);
                    i++;
                    continue;
                }

                // Type selector (ident or escape).
                if (IsIdentChar(code) || code == '\\')
                {
                    var next = ScanIdent(selector, i, end);
                    AppendRaw(i, next);
                    i = next;
                    continue;
                }

                throw new PuppeteerException($"Unexpected character '{code}' at index {i}");
            }

            FlushCSS();
            return (SerializeSelectorList(selectors), isPureCSS, hasPseudoClasses, hasAria);
        }

        private static int SkipEscapedChar(string selector, int i, int end)
        {
            if (
                i + 2 < end
                && char.IsHighSurrogate(selector[i + 1])
                && char.IsLowSurrogate(selector[i + 2])
            )
            {
                return i + 3;
            }

            return i + 2;
        }

        private static int FindClosingQuote(string selector, char quote, int i, int end)
        {
            while (i < end)
            {
                var code = selector[i];
                if (code == '\\')
                {
                    i = SkipEscapedChar(selector, i, end);
                }
                else if (code == quote)
                {
                    return i;
                }
                else
                {
                    i++;
                }
            }

            return -1;
        }

        private static string Unquote(string text)
        {
            if (text.Length <= 1)
            {
                return text;
            }

            var first = text[0];
            if (
                first is '"' or '\''
                && FindClosingQuote(text, first, 1, text.Length) == text.Length - 1
            )
            {
                text = text.Substring(1, text.Length - 2);
            }

            if (text.IndexOf('\\') == -1)
            {
                return text;
            }

            return _escapeRegexp.Replace(text, match => match.Value.Substring(1));
        }

        private static bool IsNewline(char code) => code is '\n' or '\r' or '\f';

        // CSS Syntax Level 3 whitespace: SPACE, TAB, LF, FF, CR.
        private static bool IsWhitespace(char code) => code is ' ' or '\t' || IsNewline(code);

        private static bool IsHexDigit(char code) =>
            code is (>= '0' and <= '9') or (>= 'A' and <= 'F') or (>= 'a' and <= 'f');

        private static bool IsApostrophePrefix(char code) =>
            code
                is (>= 'A' and <= 'Z')
                    or (>= 'a' and <= 'z')
                    or (>= '0' and <= '9')
                    or >= '\u0080';

        private static bool IsIdentChar(char code) =>
            code
                is (>= 'a' and <= 'z')
                    or (>= 'A' and <= 'Z')
                    or (>= '0' and <= '9')
                    or '-'
                    or '_'
                    or >= '\u0080';

        private static bool IsCommentStart(string selector, int i, int end) =>
            i + 1 < end && selector[i] == '/' && selector[i + 1] == '*';

        private static bool IsCombinatorStart(string selector, int i, int end)
        {
            var code = selector[i];
            return code is '>' or '+' or '~'
                || (code == '|' && i + 1 < end && selector[i + 1] == '|');
        }

        private static int SkipComment(string selector, int i, int end)
        {
            var close = selector.IndexOf("*/", i + 2, StringComparison.Ordinal);
            if (close == -1 || close + 2 > end)
            {
                return end;
            }

            return close + 2;
        }

        private static int SkipWhitespaceAndComments(string selector, int i, int end)
        {
            while (i < end)
            {
                if (IsWhitespace(selector[i]))
                {
                    i++;
                }
                else if (IsCommentStart(selector, i, end))
                {
                    i = SkipComment(selector, i, end);
                }
                else
                {
                    break;
                }
            }

            return i;
        }

        private static int ScanEscape(string selector, int i, int end)
        {
            if (i + 1 >= end)
            {
                throw new PuppeteerException("Unexpected trailing backslash in selector");
            }

            var next = selector[i + 1];
            if (IsNewline(next))
            {
                throw new PuppeteerException("Unexpected newline after backslash in selector");
            }

            if (IsHexDigit(next))
            {
                var j = i + 2;
                var maxHexEnd = Math.Min(i + 7, end);
                while (j < maxHexEnd && IsHexDigit(selector[j]))
                {
                    j++;
                }

                if (j < end)
                {
                    var ws = selector[j];
                    if (ws == '\r' && j + 1 < end && selector[j + 1] == '\n')
                    {
                        j += 2;
                    }
                    else if (IsWhitespace(ws))
                    {
                        j++;
                    }
                }

                return j;
            }

            return SkipEscapedChar(selector, i, end);
        }

        private static int ScanIdent(string selector, int i, int end)
        {
            while (i < end)
            {
                var code = selector[i];
                if (IsIdentChar(code))
                {
                    i++;
                }
                else if (code == '\\')
                {
                    i = ScanEscape(selector, i, end);
                }
                else
                {
                    break;
                }
            }

            return i;
        }

        private static int ScanCssString(string selector, int i, int end)
        {
            var quote = selector[i];
            i++;
            while (i < end)
            {
                var code = selector[i];
                if (code == '\\')
                {
                    if (i + 1 >= end)
                    {
                        throw new PuppeteerException("Unterminated string in selector");
                    }

                    if (selector[i + 1] == '\r' && i + 2 < end && selector[i + 2] == '\n')
                    {
                        i += 3;
                    }
                    else
                    {
                        i = SkipEscapedChar(selector, i, end);
                    }
                }
                else if (code == quote)
                {
                    return i + 1;
                }
                else if (IsNewline(code))
                {
                    throw new PuppeteerException("Unescaped newline in CSS string");
                }
                else
                {
                    i++;
                }
            }

            throw new PuppeteerException("Unterminated string in selector");
        }

        private static int ScanAttribute(string selector, int i, int end)
        {
            i++; // skip '['
            while (i < end)
            {
                var code = selector[i];
                if (code == ']')
                {
                    return i + 1;
                }

                if (code is '"' or '\'')
                {
                    i = ScanCssString(selector, i, end);
                }
                else if (code == '\\')
                {
                    i = ScanEscape(selector, i, end);
                }
                else if (IsCommentStart(selector, i, end))
                {
                    i = SkipComment(selector, i, end);
                }
                else
                {
                    i++;
                }
            }

            throw new PuppeteerException("Unclosed attribute selector");
        }

        private static int ScanCssParens(string selector, int i, int end)
        {
            var depth = 1;
            i++; // skip '('
            while (i < end && depth > 0)
            {
                var code = selector[i];
                if (code == '(')
                {
                    depth++;
                    i++;
                }
                else if (code == ')')
                {
                    depth--;
                    i++;
                }
                else if (code == '[')
                {
                    i = ScanAttribute(selector, i, end);
                }
                else if (code is '"' or '\'')
                {
                    i = ScanCssString(selector, i, end);
                }
                else if (code == '\\')
                {
                    i = ScanEscape(selector, i, end);
                }
                else if (IsCommentStart(selector, i, end))
                {
                    i = SkipComment(selector, i, end);
                }
                else
                {
                    i++;
                }
            }

            if (depth != 0)
            {
                throw new PuppeteerException("Unclosed parenthesis in selector");
            }

            return i;
        }

        private static int ScanPParens(string selector, int i, int end)
        {
            var depth = 1;
            var noMoreDoubleQuote = false;
            var noMoreSingleQuote = false;
            var argStart = i + 1;
            i = argStart;

            while (i < end && depth > 0)
            {
                var code = selector[i];
                if (code == '\\')
                {
                    if (i + 1 >= end)
                    {
                        throw new PuppeteerException("Unexpected trailing backslash in P-selector");
                    }

                    i = SkipEscapedChar(selector, i, end);
                }
                else if (code == '(')
                {
                    depth++;
                    i++;
                }
                else if (code == ')')
                {
                    depth--;
                    i++;
                }
                else if (code == '"' && !noMoreDoubleQuote)
                {
                    var close = FindClosingQuote(selector, '"', i + 1, end);
                    if (close != -1)
                    {
                        i = close + 1;
                    }
                    else
                    {
                        noMoreDoubleQuote = true;
                        i++;
                    }
                }
                else if (
                    code == '\''
                    && !noMoreSingleQuote
                    && !(i > argStart && IsApostrophePrefix(selector[i - 1]))
                )
                {
                    var close = FindClosingQuote(selector, '\'', i + 1, end);
                    if (close != -1)
                    {
                        i = close + 1;
                    }
                    else
                    {
                        noMoreSingleQuote = true;
                        i++;
                    }
                }
                else
                {
                    i++;
                }
            }

            if (depth != 0)
            {
                throw new PuppeteerException("Unclosed parenthesis in P-selector");
            }

            return i;
        }

        private static string SerializeSelectorList(List<List<object>> selectorList)
        {
            using var stream = new System.IO.MemoryStream();
            using var writer = new Utf8JsonWriter(stream);

            writer.WriteStartArray();

            foreach (var complex in selectorList)
            {
                writer.WriteStartArray();

                foreach (var item in complex)
                {
                    if (item is string combinator)
                    {
                        writer.WriteStringValue(combinator);
                    }
                    else if (item is List<object> compound)
                    {
                        writer.WriteStartArray();

                        foreach (var part in compound)
                        {
                            if (part is string css)
                            {
                                writer.WriteStringValue(css);
                            }
                            else if (part is PseudoSelector pseudo)
                            {
                                writer.WriteStartObject();
                                writer.WriteString("name", pseudo.Name);
                                writer.WriteString("value", pseudo.Value);
                                writer.WriteEndObject();
                            }
                        }

                        writer.WriteEndArray();
                    }
                }

                writer.WriteEndArray();
            }

            writer.WriteEndArray();
            writer.Flush();

            return Encoding.UTF8.GetString(stream.ToArray());
        }

        private sealed class PseudoSelector
        {
            internal PseudoSelector(string name, string value)
            {
                Name = name;
                Value = value;
            }

            internal string Name { get; }

            internal string Value { get; }
        }
    }
}
