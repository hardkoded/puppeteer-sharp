using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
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
            var setUpResult = context.CurrentResult;
            var setUpOutput = setUpResult.Output;
            var testResult = context.CurrentTest.MakeTestResult();
            testResult.OutWriter.Write(setUpOutput);

            foreach (var assertion in setUpResult.AssertionResults)
            {
                testResult.RecordAssertion(assertion);
            }

            foreach (var attachment in setUpResult.TestAttachments)
            {
                testResult.TestAttachments.Add(attachment);
            }

            // NUnit counts assertions on the context, not on the result.
            var assertCount = 0;

            // The test can end while the timeout is being reported. The lock makes one side win,
            // so the output is reported once.
            var outputLock = new Lock();
            var completed = false;
            var abandoned = false;
            var execution = Task.Run(() =>
            {
                using (new TestExecutionContext.IsolatedContext())
                {
                    var testContext = TestExecutionContext.CurrentContext;
                    testContext.CurrentResult = testResult;
                    var initialAssertCount = TestContext.CurrentContext.AssertCount;

                    try
                    {
                        return innerCommand.Execute(testContext);
                    }
                    finally
                    {
                        assertCount = TestContext.CurrentContext.AssertCount - initialAssertCount;

                        // IsolatedContext copies the output to the reported result when it ends.
                        // A test which timed out already has its output there.
                        lock (outputLock)
                        {
                            completed = !abandoned;

                            if (abandoned)
                            {
                                testContext.CurrentResult = context.CurrentTest.MakeTestResult();
                            }
                        }
                    }
                }
            });

            if (Task.WaitAny([execution], _timeout) == -1)
            {
                lock (outputLock)
                {
                    abandoned = !completed;

                    // What the test wrote so far helps to find where it hangs.
                    if (abandoned)
                    {
                        setUpResult.OutWriter.Write(
                            testResult.Output.Substring(setUpOutput.Length)
                        );
                    }
                }

                if (abandoned)
                {
                    setUpResult.SetResult(
                        ResultState.Failure,
                        $"Test exceeded the timeout of {_timeout}ms"
                    );
                    return setUpResult;
                }

                // The test ended just in time.
                Task.WaitAny(execution);
            }

            for (var i = 0; i < assertCount; i++)
            {
                context.IncrementAssertCount();
            }

            // Set before GetResult, which rethrows the exception of the test as is.
            context.CurrentResult = testResult;
            return execution.GetAwaiter().GetResult();
        }
    }
}
