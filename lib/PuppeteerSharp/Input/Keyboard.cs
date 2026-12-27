using System.Collections.Generic;
using System.Threading.Tasks;

namespace PuppeteerSharp.Input
{
    /// <inheritdoc/>
    public abstract class Keyboard : IKeyboard
    {
        internal int Modifiers { get; set; }

        /// <inheritdoc/>
        public abstract Task DownAsync(string key, DownOptions options = null);

        /// <inheritdoc/>
        public abstract Task UpAsync(string key);

        /// <inheritdoc/>
        public abstract Task SendCharacterAsync(string charText);

        /// <inheritdoc/>
        public abstract Task TypeAsync(string text, TypeOptions options = null);

        /// <inheritdoc/>
        public abstract Task PressAsync(string key, PressOptions options = null);

        // Splits the text into code points, as `for (const char of text)` does upstream.
        private protected static IEnumerable<string> GetCodePoints(string text)
        {
            for (var i = 0; i < text.Length; i++)
            {
                var length = char.IsSurrogatePair(text, i) ? 2 : 1;
                yield return text.Substring(i, length);
                i += length - 1;
            }
        }
    }
}
