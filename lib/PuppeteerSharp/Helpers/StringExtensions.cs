using System;
using System.Linq;
using System.Text;

namespace PuppeteerSharp.Helpers
{
    internal static class StringExtensions
    {
        /// <summary>
        /// Quotes the specified <see cref="string"/>.
        /// </summary>
        /// <param name="value">The string to quote.</param>
        /// <returns>A quoted string.</returns>
        public static string Quote(this string value)
        {
            if (!IsQuoted(value))
            {
                value = string.Concat("\"", value, "\"");
            }

            return value;
        }

        /// <summary>
        /// Unquotes the specified <see cref="string"/>.
        /// </summary>
        /// <param name="value">The string to unquote.</param>
        /// <returns>An unquoted string.</returns>
        public static string Unquote(this string value) =>
            IsQuoted(value) ? value.Substring(1, value.Length - 2) : value;

        /// <summary>
        /// Quotes a value, if needed, so that it reaches a process as written when it is part of
        /// <see cref="System.Diagnostics.ProcessStartInfo.Arguments"/>. .NET splits that string with
        /// the Windows command-line rules on every platform.
        /// </summary>
        /// <param name="value">The value to quote.</param>
        /// <returns>The escaped value.</returns>
        public static string QuoteArgument(this string value)
        {
            if (value.Length > 0 && !value.Any(c => char.IsWhiteSpace(c) || c == '"'))
            {
                return value;
            }

            var result = new StringBuilder("\"");
            var backslashes = 0;

            foreach (var c in value)
            {
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }

                // Backslashes are only special in front of a quote.
                result.Append('\\', c == '"' ? (backslashes * 2) + 1 : backslashes).Append(c);
                backslashes = 0;
            }

            return result.Append('\\', backslashes * 2).Append('"').ToString();
        }

        /// <summary>
        /// Reverses <see cref="QuoteArgument"/>. A value that is not quoted is returned as is.
        /// </summary>
        /// <param name="value">The value to unquote.</param>
        /// <returns>The unquoted value.</returns>
        public static string UnquoteArgument(this string value)
        {
            if (value.Length < 2 || !IsQuoted(value))
            {
                return value;
            }

            var result = new StringBuilder();
            var backslashes = 0;

            foreach (var c in value.Substring(1, value.Length - 2))
            {
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }

                result.Append('\\', c == '"' ? backslashes / 2 : backslashes).Append(c);
                backslashes = 0;
            }

            // Trailing backslashes precede the closing quote, so they were doubled.
            return result.Append('\\', (backslashes + 1) / 2).ToString();
        }

        private static bool IsQuoted(this string value)
        {
            return value.StartsWith("\"", StringComparison.OrdinalIgnoreCase)
                && value.EndsWith("\"", StringComparison.OrdinalIgnoreCase);
        }
    }
}
