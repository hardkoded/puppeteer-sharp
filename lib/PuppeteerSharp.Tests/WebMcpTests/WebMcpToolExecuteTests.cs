using System;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.Transport;

namespace PuppeteerSharp.Tests.WebMcpTests
{
    public class WebMcpToolExecuteTests
    {
        [
            Test,
            PuppeteerTest(
                "puppeteer-sharp",
                "WebMcpTool.ExecuteAsync",
                "should resolve a response that arrives before the invocation resumes"
            )
        ]
        public async Task ShouldResolveAResponseThatArrivesBeforeTheInvocationResumes()
        {
            using var transport = new ImmediateResponseTransport();
            using var connection = Connection.CreateFromTransport(transport, new ConnectOptions());
            var session = await connection.CreateSessionAsync(
                new TargetInfo { TargetId = "target" },
                false
            );
            var webMcp = new CdpWebMcp(session, null);
            var tool = new WebMcpTool { Id = "tool", WebMcp = webMcp };

            var response = await tool.ExecuteAsync().WaitAsync(TimeSpan.FromSeconds(5));

            Assert.That(response.Id, Is.EqualTo("invocation"));
            Assert.That(response.Status, Is.EqualTo(WebMcpInvocationStatus.Completed));
        }

        /// <summary>
        /// Plays the browser: it sends the WebMCP.toolResponded event right after the
        /// response to WebMCP.invokeTool, before the caller can run again.
        /// </summary>
        private sealed class ImmediateResponseTransport : IConnectionTransport
        {
            public event EventHandler<TransportClosedEventArgs> Closed;

            public event EventHandler<MessageReceivedEventArgs> MessageReceived;

            public bool IsClosed { get; private set; }

            public void StopReading() { }

            public Task SendAsync(byte[] message)
            {
                using var doc = JsonDocument.Parse(message);
                var id = doc.RootElement.GetProperty("id").GetInt32();

                switch (doc.RootElement.GetProperty("method").GetString())
                {
                    case "Target.attachToTarget":
                        Receive(
                            """{"method":"Target.attachedToTarget","params":{"sessionId":"session","targetInfo":{"targetId":"target","type":"page"},"waitingForDebugger":false}}"""
                        );
                        Receive($$$"""{"id":{{{id}}},"result":{"sessionId":"session"}}""");
                        break;
                    case "WebMCP.invokeTool":
                        Receive(
                            $$$"""{"sessionId":"session","id":{{{id}}},"result":{"invocationId":"invocation"}}"""
                        );
                        Receive(
                            """{"sessionId":"session","method":"WebMCP.toolResponded","params":{"invocationId":"invocation","status":"Completed"}}"""
                        );
                        break;
                }

                return Task.CompletedTask;
            }

            public void Dispose()
            {
                IsClosed = true;
                Closed?.Invoke(this, new TransportClosedEventArgs("disposed"));
            }

            private void Receive(string message) =>
                MessageReceived?.Invoke(
                    this,
                    new MessageReceivedEventArgs(Encoding.UTF8.GetBytes(message))
                );
        }
    }
}
