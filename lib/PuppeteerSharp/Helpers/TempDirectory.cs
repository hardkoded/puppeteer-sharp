using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PathHelper = System.IO.Path;

namespace PuppeteerSharp.Helpers
{
    /// <summary>
    /// Represents a directory that is deleted on disposal.
    /// </summary>
    internal sealed class TempDirectory : IDisposable
    {
        private int _disposed;
        private Action _unregisterProcessExitCleanup;

        public TempDirectory()
            : this(PathHelper.Combine(PathHelper.GetTempPath(), PathHelper.GetRandomFileName())) { }

        private TempDirectory(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new ArgumentException("Path must be specified", nameof(path));
            }

            Directory.CreateDirectory(path);
            Path = path;
        }

        ~TempDirectory()
        {
            DisposeCore();
        }

        public string Path { get; }

        /// <summary>
        /// Gets or sets the logger for deletion errors.
        /// </summary>
        internal ILogger Logger { get; set; }

        /// <summary>
        /// Gets or sets the operation that removes the directory. Tests replace it to make deletion fail.
        /// </summary>
        internal Action<string> DeleteDirectory { get; set; } =
            static path => Directory.Delete(path, true);

        public void Dispose()
        {
            GC.SuppressFinalize(this);
            DisposeCore();
        }

        public override string ToString() => Path;

        /// <summary>
        /// Registers a synchronous host-process-exit fallback that deletes this
        /// temporary directory if async cleanup cannot run.
        /// </summary>
        public void RegisterProcessExitCleanup()
        {
            _unregisterProcessExitCleanup ??= ProcessExitCleanup.Register(Path, LogError);
        }

        /// <summary>
        /// Removes the directory, retrying while it is busy. It never throws: a failure is logged.
        /// </summary>
        /// <returns>A task that completes when the directory is removed or the retries are used up.</returns>
        public async Task DeleteAsync()
        {
            // The retry options of upstream's rm (node/util/fs.ts). As Node does, wait
            // one retryDelay longer after each attempt.
            const int maxRetries = 10;
            const int retryDelayInMillis = 100;

            try
            {
                for (var retries = 1; Directory.Exists(Path); retries++)
                {
                    try
                    {
                        DeleteDirectory(Path);
                        return;
                    }
                    catch (Exception ex)
                        when (retries <= maxRetries
                            && ex is IOException or UnauthorizedAccessException
                        )
                    {
                        await Task.Delay(retries * retryDelayInMillis).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception ex)
            {
                LogError(ex);
            }
            finally
            {
                UnregisterProcessExitCleanup();
            }
        }

        private void LogError(Exception ex)
        {
            try
            {
                Logger?.FailedToRemoveTempDirectory(ex, Path);
            }
            catch (Exception)
            {
                // A throwing logger must not fail DeleteAsync: a launch waiting on it would hang.
            }
        }

        private void UnregisterProcessExitCleanup()
        {
            var unregister = Interlocked.Exchange(ref _unregisterProcessExitCleanup, null);
            unregister?.Invoke();
        }

        private void DisposeCore()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _ = DeleteAsync();
        }
    }
}
