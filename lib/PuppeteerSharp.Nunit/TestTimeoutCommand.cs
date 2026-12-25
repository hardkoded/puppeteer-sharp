using System.Diagnostics;
using System.Threading.Tasks;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Commands;

namespace PuppeteerSharp.Nunit
{
    /// <summary>
    /// Fails a test that runs longer than its timeout, as mocha does upstream.
    /// It wraps only the test method, so the tear down methods still run and close the browser.
    /// NUnit's own timeout skips them.
    /// </summary>
    internal sealed class TestTimeoutCommand : DelegatingTestCommand
    {
        private readonly int _timeout;

        public TestTimeoutCommand(TestCommand innerCommand, int timeout)
            : base(innerCommand) => _timeout = timeout;

        public override TestResult Execute(TestExecutionContext context)
        {
            if (Debugger.IsAttached)
            {
                return innerCommand.Execute(context);
            }

            // .NET cannot abort a thread, so a test which times out is abandoned.
            var execution = Task.Run(() => innerCommand.Execute(context));

            if (Task.WaitAny([execution], _timeout) == -1)
            {
                context.CurrentResult.SetResult(
                    ResultState.Failure,
                    $"Test exceeded the timeout of {_timeout}ms"
                );
                return context.CurrentResult;
            }

            // Rethrows the exception of the test as is.
            return execution.GetAwaiter().GetResult();
        }
    }
}
