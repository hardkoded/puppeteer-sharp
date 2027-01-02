using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace PuppeteerSharp.Helpers
{
    /// <summary>
    /// Archive helpers, as upstream's <c>packages/browsers/src/fileUtil.ts</c>.
    /// </summary>
    internal static class FileUtil
    {
        internal static async Task ExtractTarAsync(
            string tarPath,
            string folderPath,
            ILogger logger = null
        )
        {
            var isXz = tarPath.EndsWith("xz", StringComparison.Ordinal);
            var decompressUtilityName = isXz ? "xz" : "bzip2";

            using var archive = File.OpenRead(tarPath);
            using var unpack = StartUtility(
                decompressUtilityName,
                isXz ? InternalConstantsForTesting.Xz : InternalConstantsForTesting.Bzip2,
                "-d",
                true
            );

            try
            {
                Directory.CreateDirectory(folderPath);
                // As upstream's unpacker, also when run as root: the files belong to the current
                // user, and the umask applies to their modes.
                using var tar = StartUtility(
                    "tar",
                    "tar",
                    $"--no-same-owner --no-same-permissions -xf - -C \"{folderPath}\"",
                    false
                );

                // Process.Dispose does not close a redirected output that was read.
                using var unpacked = unpack.StandardOutput;
                var feed = FeedAsync(archive, unpack.StandardInput.BaseStream);
                var tarStoppedReading = await PipeAsync(
                        unpacked.BaseStream,
                        tar.StandardInput.BaseStream
                    )
                    .ConfigureAwait(false);
                await feed.ConfigureAwait(false);
                unpack.WaitForExit();
                tar.WaitForExit();
                logger?.DecompressUtilityExited(decompressUtilityName, unpack.ExitCode);

                // Both have to succeed: a corrupted archive makes the decompressor fail after it
                // has written only part of the data. When tar gave up first, report tar.
                if (unpack.ExitCode != 0 && !(tarStoppedReading && tar.ExitCode != 0))
                {
                    throw new PuppeteerException(
                        $"`{decompressUtilityName}` failed to unpack {tarPath} (exit code {unpack.ExitCode})"
                    );
                }

                if (tar.ExitCode != 0)
                {
                    throw new PuppeteerException(
                        $"Failed to extract {tarPath}. tar exited with code {tar.ExitCode}."
                    );
                }
            }
            finally
            {
                // The decompressor is still running when tar could not start.
                if (!unpack.HasExited)
                {
                    unpack.Kill();
                }
            }
        }

        private static Process StartUtility(
            string utilityName,
            string fileName,
            string arguments,
            bool redirectStandardOutput
        )
        {
            var process = new Process();
            process.StartInfo.FileName = fileName;
            process.StartInfo.Arguments = arguments;
            process.StartInfo.RedirectStandardInput = true;
            process.StartInfo.RedirectStandardOutput = redirectStandardOutput;
            process.StartInfo.UseShellExecute = false;

            try
            {
                process.Start();
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 2)
            {
                // 2 is ENOENT, and ERROR_FILE_NOT_FOUND on Windows.
                process.Dispose();
                throw new PuppeteerException(
                    $"`{utilityName}` utility is required to unpack this archive",
                    ex
                );
            }

            return process;
        }

        private static async Task FeedAsync(Stream archive, Stream destination)
        {
            try
            {
                using (destination)
                {
                    await archive.CopyToAsync(destination).ConfigureAwait(false);
                }
            }
            catch (IOException)
            {
                // The decompressor exited before reading the whole file. Its exit code tells why.
            }
        }

        // Returns true when the destination stopped reading. The source is still read to the end,
        // so that the process writing it can exit.
        private static async Task<bool> PipeAsync(Stream source, Stream destination)
        {
            var buffer = new byte[81920];
            var stopped = false;
            int read;

            while (
                (read = await source.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0
            )
            {
                if (stopped)
                {
                    continue;
                }

                try
                {
                    await destination.WriteAsync(buffer, 0, read).ConfigureAwait(false);
                }
                catch (IOException)
                {
                    stopped = true;
                }
            }

            try
            {
                destination.Dispose();
            }
            catch (IOException)
            {
                stopped = true;
            }

            return stopped;
        }

        /// <summary>
        /// Names of the decompression utilities. Tests change them.
        /// </summary>
        internal static class InternalConstantsForTesting
        {
            internal static string Xz { get; set; } = "xz";

            internal static string Bzip2 { get; set; } = "bzip2";
        }
    }
}
