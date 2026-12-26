using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.ChromeLauncherTests
{
    public class ComputeLaunchArgumentsTests : PuppeteerBaseTest
    {
        private const string Suite = "ChromeLauncher computeLaunchArguments";

        [
            Test,
            PuppeteerTest(
                "ChromeLauncher.test.ts",
                Suite,
                "reads the user data directory from the argument"
            )
        ]
        public void ReadsTheUserDataDirectoryFromTheArgument()
        {
            var (args, tempUserDataDirectory, userDataDir) = Compute(
                "--user-data-dir=/tmp/profile"
            );

            Assert.That(userDataDir, Is.EqualTo("/tmp/profile"));
            Assert.That(tempUserDataDirectory, Is.Null);
            Assert.That(args, Does.Contain("--user-data-dir=/tmp/profile"));
        }

        [
            Test,
            PuppeteerTest(
                "ChromeLauncher.test.ts",
                Suite,
                "keeps an equals sign in the user data directory"
            )
        ]
        public void KeepsAnEqualsSignInTheUserDataDirectory()
        {
            var (_, _, userDataDir) = Compute("--user-data-dir=/tmp/profile=1");

            Assert.That(userDataDir, Is.EqualTo("/tmp/profile=1"));
        }

        [
            Test,
            PuppeteerTest(
                "ChromeLauncher.test.ts",
                Suite,
                "keeps every equals sign in the user data directory"
            )
        ]
        public void KeepsEveryEqualsSignInTheUserDataDirectory()
        {
            var (_, _, userDataDir) = Compute("--user-data-dir=/tmp/a=b=c");

            Assert.That(userDataDir, Is.EqualTo("/tmp/a=b=c"));
        }

        [
            Test,
            PuppeteerTest(
                "ChromeLauncher.test.ts",
                Suite,
                "rejects a user data directory argument without a value"
            )
        ]
        public void RejectsAUserDataDirectoryArgumentWithoutAValue()
        {
            var exception = Assert.Throws<PuppeteerException>(() => Compute("--user-data-dir"));

            Assert.That(exception!.Message, Does.Contain("`--user-data-dir` is malformed"));
        }

        private static (
            System.Collections.Generic.List<string> Args,
            Helpers.TempDirectory TempUserDataDirectory,
            string UserDataDir
        ) Compute(string arg) =>
            ChromeLauncher.ComputeLaunchArguments(
                new LaunchOptions { Args = [arg], IgnoreDefaultArgs = true }
            );
    }
}
