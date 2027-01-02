using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.Browsers.Install
{
    public class FileUtilTests
    {
        private static readonly string s_fixturesPath = Path.Combine(
            AppContext.BaseDirectory,
            "Assets",
            "browsers"
        );

        private string _tmpDir;

        [SetUp]
        public void Setup()
        {
            _tmpDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(_tmpDir);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_tmpDir, true);

        [Test, PuppeteerTest("fileUtil.test", "fileUtil", "unpacks tar.xz")]
        public async Task ShouldUnpackTarXz()
        {
            await UnpackArchiveAsync(Path.Combine(s_fixturesPath, "test.tar.xz"), _tmpDir);
            AssertTestArchiveUnpacked();
        }

        [Test, PuppeteerTest("fileUtil.test", "fileUtil", "unpacks tar.bz2")]
        public async Task ShouldUnpackTarBz2()
        {
            await UnpackArchiveAsync(Path.Combine(s_fixturesPath, "test.tar.bz2"), _tmpDir);
            AssertTestArchiveUnpacked();
        }

        [Test, PuppeteerTest("fileUtil.test", "fileUtil", "rejects a corrupted tar.xz")]
        public void ShouldRejectACorruptedTarXz() => AssertRejectsCorrupted("tar.xz");

        [Test, PuppeteerTest("fileUtil.test", "fileUtil", "rejects a corrupted tar.bz2")]
        public void ShouldRejectACorruptedTarBz2() => AssertRejectsCorrupted("tar.bz2");

        [Test, PuppeteerTest("fileUtil.test", "fileUtil", "throws an error if xz is not found")]
        public void ShouldThrowAnErrorIfXzIsNotFound()
        {
            FileUtil.InternalConstantsForTesting.Xz = "xz-not-existent";
            try
            {
                var exception = Assert.ThrowsAsync<PuppeteerException>(() =>
                    UnpackArchiveAsync(Path.Combine(s_fixturesPath, "test.tar.xz"), _tmpDir)
                );
                Assert.That(
                    exception.Message,
                    Is.EqualTo("`xz` utility is required to unpack this archive")
                );
                Assert.That(exception.InnerException, Is.InstanceOf<Win32Exception>());
                AssertTestArchiveEmpty();
            }
            finally
            {
                FileUtil.InternalConstantsForTesting.Xz = "xz";
            }
        }

        [Test, PuppeteerTest("fileUtil.test", "fileUtil", "throws an error if bzip2 is not found")]
        public void ShouldThrowAnErrorIfBzip2IsNotFound()
        {
            FileUtil.InternalConstantsForTesting.Bzip2 = "bzip2-not-existent";
            try
            {
                var exception = Assert.ThrowsAsync<PuppeteerException>(() =>
                    UnpackArchiveAsync(Path.Combine(s_fixturesPath, "test.tar.bz2"), _tmpDir)
                );
                Assert.That(
                    exception.Message,
                    Is.EqualTo("`bzip2` utility is required to unpack this archive")
                );
                AssertTestArchiveEmpty();
            }
            finally
            {
                FileUtil.InternalConstantsForTesting.Bzip2 = "bzip2";
            }
        }

        private static Task UnpackArchiveAsync(string archivePath, string folderPath) =>
            new BrowserFetcher().UnpackArchiveAsync(archivePath, folderPath, string.Empty);

        private void AssertRejectsCorrupted(string extension)
        {
            // Cut the archive where the decompressor writes part of the tar and then
            // fails: in the middle of the xz data, and before the end of the bzip2
            // stream (bzip2 writes nothing when its only block is cut in the middle).
            var archive = File.ReadAllBytes(Path.Combine(s_fixturesPath, $"test.{extension}"));
            var length = extension == "tar.xz" ? archive.Length / 2 : archive.Length - 4;
            var archivePath = Path.Combine(_tmpDir, $"corrupted.{extension}");
            File.WriteAllBytes(archivePath, archive.Take(length).ToArray());
            var outputPath = Path.Combine(_tmpDir, "output");

            var exception = Assert.ThrowsAsync<PuppeteerException>(() =>
                UnpackArchiveAsync(archivePath, outputPath)
            );
            Assert.That(exception.Message, Does.Contain("failed to unpack"));
        }

        private void AssertTestArchiveUnpacked()
        {
            var entries = Directory
                .GetFileSystemEntries(_tmpDir, "*", SearchOption.AllDirectories)
                .Where(entry => !Path.GetFileName(entry).StartsWith("._", StringComparison.Ordinal))
                .Select(entry => Path.GetRelativePath(_tmpDir, entry))
                .ToArray();
            var expected = new[]
            {
                "test",
                Path.Combine("test", "folder"),
                Path.Combine("test", "main.txt"),
                Path.Combine("test", "run.sh"),
                Path.Combine("test", "folder", "folder.txt"),
            };
            Assert.That(entries, Is.EquivalentTo(expected));
            Assert.That(
                File.ReadAllText(Path.Combine(_tmpDir, "test", "main.txt")),
                Is.EqualTo("main")
            );

            // As upstream, there are no POSIX permissions on Windows.
            if (!OperatingSystem.IsWindows())
            {
                // The archives store the following modes, and upstream expects them under a umask
                // of 022. A new directory shows which bits the current umask removes.
                var probe = Directory.CreateDirectory(Path.Combine(_tmpDir, "umask-probe"));
                var allowed = (int)probe.UnixFileMode;
                var modes = new List<string>();
                foreach (var entry in expected)
                {
                    var mode = File.GetUnixFileMode(Path.Combine(_tmpDir, entry));
                    modes.Add(Convert.ToString((int)mode & 0b111_111_111, 8));
                }

                var expectedModes = new[] { "770", "770", "770", "771", "770" }.Select(mode =>
                    Convert.ToString(Convert.ToInt32(mode, 8) & allowed, 8)
                );
                Assert.That(modes, Is.EqualTo(expectedModes));
            }
        }

        private void AssertTestArchiveEmpty() =>
            Assert.That(Directory.GetFileSystemEntries(_tmpDir), Is.Empty);
    }
}
