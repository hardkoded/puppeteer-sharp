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

            // The test gets a result of its own. .NET cannot abort a thread, so a test which times
            // out is abandoned, and it must not change the reported result if it ends later.
            var testResult = context.CurrentTest.MakeTestResult();
            testResult.OutWriter.Write(context.CurrentResult.Output);

            var execution = Task.Run(() =>
            {
                using (new TestExecutionContext.IsolatedContext())
                {
                    var testContext = TestExecutionContext.CurrentContext;
                    testContext.CurrentResult = testResult;
                    return innerCommand.Execute(testContext);
                }
            });

            if (Task.WaitAny([execution], _timeout) == -1)
            {
                context.CurrentResult.SetResult(
                    ResultState.Failure,
                    $"Test exceeded the timeout of {_timeout}ms"
                );
                return context.CurrentResult;
            }

            // Set before GetResult, which rethrows the exception of the test as is.
            context.CurrentResult = testResult;
            return execution.GetAwaiter().GetResult();
        }
    }
}
