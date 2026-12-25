using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace PuppeteerSharp
{
    internal class ScriptInjector
    {
        private static string _injectedSource;
        private readonly object _lock = new();
        private readonly List<string> _amendments = new();

        // Upstream has one "updated" flag, so only the first context to inject after a change gets it.
        // A version lets every context compare against what it injected itself.
        private int _version;

        internal static ScriptInjector Default { get; } = new();

        public void Append(string statement)
        {
            lock (_lock)
            {
                _amendments.Add(statement);
                _version++;
            }
        }

        public void Pop(string statement)
        {
            lock (_lock)
            {
                _amendments.Remove(statement);
                _version++;
            }
        }

        public string Get()
        {
            string amendments;
            lock (_lock)
            {
                amendments = string.Concat(
                    _amendments.Select(statement => $"({statement})(module.exports.default);")
                );
            }

            // Upstream concatenates the script and the amendments in one scope. The script is minified,
            // so it gets a function of its own here: otherwise custom query handlers that use a page
            // global such as `$` or `_` would get one of the script's variables instead.
            return $@"(() => {{
                const module = {{}};
                (() => {{
                    {GetInjectedSource()}
                }})();
                {amendments}
                return module.exports.default;
            }})()";
        }

        /// <summary>
        /// Calls <paramref name="inject"/> with the script, unless the caller already has the current one.
        /// </summary>
        /// <param name="inject">Evaluates the script in the caller's context.</param>
        /// <param name="injectedVersion">The version the caller's context has, or null if it has none.</param>
        /// <returns>The version the caller's context has now.</returns>
        public async Task<int> InjectAsync(Func<string, Task> inject, int? injectedVersion)
        {
            int version;
            string script;

            // Read both together: a change made while the script is being injected gets a newer version.
            lock (_lock)
            {
                version = _version;
                if (injectedVersion == version)
                {
                    return version;
                }

                script = Get();
            }

            await inject(script).ConfigureAwait(false);
            return version;
        }

        private static string GetInjectedSource()
        {
            if (string.IsNullOrEmpty(_injectedSource))
            {
                var assembly = Assembly.GetExecutingAssembly();
                const string resourceName = "PuppeteerSharp.Injected.injected.js";

                using var stream = assembly.GetManifestResourceStream(resourceName);
                using var reader = new StreamReader(stream);
                var fileContent = reader.ReadToEnd();
                _injectedSource = fileContent;
            }

            return _injectedSource;
        }
    }
}
