using System;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.WebMcpTests
{
    public class PageWebMcpTests : PuppeteerBaseTest
    {
        private static LaunchOptions WebMcpOptions() =>
            new() { Args = new[] { "--enable-features=WebMCP" }, AcceptInsecureCerts = true };

        [Test, PuppeteerTest("webmcp.spec", "Page.webmcp", "should list tools")]
        public async Task ShouldListTools()
        {
            await using var browser = await LaunchAsync(
                WebMcpOptions(),
                TestConstants.LoggerFactory
            );
            var page = (CdpPage)await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            Assert.That(page.WebMcp, Is.Not.Null);

            var toolsAdded = new TaskCompletionSource<bool>();
            var count = 0;
            page.WebMcp.ToolsAdded += (_, _) =>
            {
                count++;
                if (count == 2)
                {
                    toolsAdded.TrySetResult(true);
                }
            };

            // Register an imperative WebMCP tool.
            await page.EvaluateFunctionAsync(
                @"async () => {
                await document.modelContext?.registerTool({
                    name: 'test-tool-1',
                    description: 'A test tool 1',
                    inputSchema: {
                        type: 'object',
                        properties: { text: { type: 'string', description: 'Some text' } },
                        required: ['text'],
                    },
                    execute: ({ text }) => `hello ${text}`,
                    annotations: { readOnlyHint: true, untrustedContentHint: true },
                });
            }"
            );
            // Register a declarative WebMCP tool.
            await page.EvaluateFunctionAsync(
                @"() => {
                const form = document.createElement('form');
                form.setAttribute('toolname', 'declarative-tool-name');
                form.setAttribute('tooldescription', 'tool description');
                form.setAttribute('toolautosubmit', '');
                document.body.appendChild(form);
            }"
            );

            await toolsAdded.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var tools = page.WebMcp.Tools();
            Assert.That(tools, Has.Length.EqualTo(2));

            Assert.That(tools[0].Name, Is.EqualTo("test-tool-1"));
            Assert.That(tools[0].Description, Is.EqualTo("A test tool 1"));
            AssertJson(
                tools[0].InputSchema,
                @"{""type"":""object"",""properties"":{""text"":{""type"":""string"",""description"":""Some text""}},""required"":[""text""]}"
            );
            Assert.That(tools[0].Annotations, Is.Not.Null);
            Assert.That(tools[0].Annotations.ReadOnly, Is.True);
            Assert.That(tools[0].Annotations.UntrustedContent, Is.True);
            Assert.That(tools[0].Frame, Is.SameAs(page.MainFrame));
            Assert.That(await tools[0].FormElementAsync(), Is.Null);
            Assert.That(tools[0].Location, Is.Not.Null);

            Assert.That(tools[1].Name, Is.EqualTo("declarative-tool-name"));
            Assert.That(tools[1].Description, Is.EqualTo("tool description"));
            AssertJson(
                tools[1].InputSchema,
                @"{""type"":""object"",""properties"":{},""required"":[]}"
            );
            Assert.That(tools[1].Annotations, Is.Not.Null);
            Assert.That(tools[1].Annotations.Autosubmit, Is.True);
            Assert.That(tools[1].Frame, Is.SameAs(page.MainFrame));
            Assert.That(await tools[1].FormElementAsync(), Is.Not.Null);
            Assert.That(tools[1].Location, Is.Null);
        }

        [Test, PuppeteerTest("webmcp.spec", "Page.webmcp", "should expose tool outputSchema")]
        public async Task ShouldExposeToolOutputSchema()
        {
            await using var browser = await LaunchAsync(
                WebMcpOptions(),
                TestConstants.LoggerFactory
            );
            var page = (CdpPage)await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            var toolsAdded = new TaskCompletionSource<WebMcpTool[]>();
            page.WebMcp.ToolsAdded += (_, e) => toolsAdded.TrySetResult(e.Tools);

            await page.EvaluateFunctionAsync(
                @"async () => {
                await document.modelContext?.registerTool({
                    name: 'test-tool-1',
                    description: 'A test tool 1',
                    outputSchema: {
                        type: 'object',
                        properties: {
                            greeting: { type: 'string', description: 'A greeting' },
                        },
                        required: ['greeting'],
                    },
                    execute: () => {
                        return { greeting: 'hello' };
                    },
                });
            }"
            );

            var tools = await toolsAdded.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.That(tools, Has.Length.EqualTo(1));
            Assert.That(tools[0].Name, Is.EqualTo("test-tool-1"));
            Assert.That(
                JsonNode.DeepEquals(
                    JsonNode.Parse(tools[0].OutputSchema.ToString()),
                    JsonNode.Parse(
                        @"{""type"":""object"",""properties"":{""greeting"":{""type"":""string"",""description"":""A greeting""}},""required"":[""greeting""]}"
                    )
                ),
                Is.True,
                $"Actual outputSchema: {tools[0].OutputSchema}"
            );
        }

        [Test, PuppeteerTest("webmcp.spec", "Page.webmcp", "should fire toolsadded events")]
        public async Task ShouldFireToolsAddedEvents()
        {
            await using var browser = await LaunchAsync(
                WebMcpOptions(),
                TestConstants.LoggerFactory
            );
            var page = (CdpPage)await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            Assert.That(page.WebMcp, Is.Not.Null);

            var imperativeToolAdded = NextToolsAddedAsync(page);

            // Register an imperative WebMCP tool.
            await page.EvaluateFunctionAsync(
                @"async () => {
                await document.modelContext?.registerTool({
                    name: 'test-tool-1',
                    description: 'A test tool 1',
                    inputSchema: {
                        type: 'object',
                        properties: { text: { type: 'string', description: 'Some text' } },
                        required: ['text'],
                    },
                    execute: () => {},
                    
                });
            }"
            );

            var addedTools = await imperativeToolAdded;
            Assert.That(addedTools, Has.Length.EqualTo(1));
            Assert.That(addedTools[0].Name, Is.EqualTo("test-tool-1"));
            Assert.That(addedTools[0].Description, Is.EqualTo("A test tool 1"));
            AssertJson(
                addedTools[0].InputSchema,
                @"{""type"":""object"",""properties"":{""text"":{""type"":""string"",""description"":""Some text""}},""required"":[""text""]}"
            );
            Assert.That(addedTools[0].Annotations, Is.Null);
            Assert.That(addedTools[0].Frame, Is.SameAs(page.MainFrame));
            Assert.That(await addedTools[0].FormElementAsync(), Is.Null);
            Assert.That(addedTools[0].Location, Is.Not.Null);

            var declarativeToolAdded = NextToolsAddedAsync(page);

            // Register a declarative WebMCP tool.
            await page.EvaluateFunctionAsync(
                @"() => {
                const form = document.createElement('form');
                form.setAttribute('toolname', 'declarative-tool-name');
                form.setAttribute('tooldescription', 'tool description');
                document.body.appendChild(form);
            }"
            );

            addedTools = await declarativeToolAdded;
            Assert.That(addedTools, Has.Length.EqualTo(1));
            Assert.That(addedTools[0].Name, Is.EqualTo("declarative-tool-name"));
            Assert.That(addedTools[0].Description, Is.EqualTo("tool description"));
            Assert.That(addedTools[0].Annotations, Is.Null);
            AssertJson(
                addedTools[0].InputSchema,
                @"{""type"":""object"",""properties"":{},""required"":[]}"
            );
            Assert.That(addedTools[0].Frame, Is.SameAs(page.MainFrame));
            Assert.That(await addedTools[0].FormElementAsync(), Is.Not.Null);
            Assert.That(addedTools[0].Location, Is.Null);
        }

        [Test, PuppeteerTest("webmcp.spec", "Page.webmcp", "should fire toolsremoved events")]
        public async Task ShouldFireToolsRemovedEvents()
        {
            await using var browser = await LaunchAsync(
                WebMcpOptions(),
                TestConstants.LoggerFactory
            );
            var page = (CdpPage)await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            Assert.That(page.WebMcp, Is.Not.Null);

            // Register an imperative WebMCP tool.
            await using var controllerHandle = await page.EvaluateFunctionHandleAsync(
                @"async () => {
                const controller = new AbortController();
                await document.modelContext?.registerTool(
                    {
                        name: 'test-tool-1',
                        description: 'A test tool 1',
                        inputSchema: {
                            type: 'object',
                            properties: { text: { type: 'string', description: 'Some text' } },
                            required: ['text'],
                        },
                        execute: () => {},
                    },
                    { signal: controller.signal }
                );
                return controller;
            }"
            );

            var imperativeToolRemoved = NextToolsRemovedAsync(page);

            // Unregister imperative WebMCP tool.
            await controllerHandle.EvaluateFunctionAsync("el => el.abort()");

            var removedTools = await imperativeToolRemoved;
            Assert.That(removedTools, Has.Length.EqualTo(1));
            Assert.That(removedTools[0].Name, Is.EqualTo("test-tool-1"));
            Assert.That(removedTools[0].Description, Is.EqualTo("A test tool 1"));
            AssertJson(
                removedTools[0].InputSchema,
                @"{""type"":""object"",""properties"":{""text"":{""type"":""string"",""description"":""Some text""}},""required"":[""text""]}"
            );
            Assert.That(removedTools[0].Annotations, Is.Null);
            Assert.That(removedTools[0].Frame, Is.SameAs(page.MainFrame));
            Assert.That(await removedTools[0].FormElementAsync(), Is.Null);
            Assert.That(removedTools[0].Location, Is.Not.Null);

            var declarativeToolAdded = NextToolsAddedAsync(page);

            // Register a declarative WebMCP tool.
            await page.EvaluateFunctionAsync(
                @"() => {
                const form = document.createElement('form');
                form.setAttribute('toolname', 'declarative-tool-name');
                form.setAttribute('tooldescription', 'tool description');
                document.body.appendChild(form);
            }"
            );

            await declarativeToolAdded;

            var declarativeToolRemoved = NextToolsRemovedAsync(page);

            // Unregister declarative WebMCP tool.
            await page.EvaluateFunctionAsync("() => document.querySelector('form').remove()");

            removedTools = await declarativeToolRemoved;
            Assert.That(removedTools, Has.Length.EqualTo(1));
            Assert.That(removedTools[0].Name, Is.EqualTo("declarative-tool-name"));
            Assert.That(removedTools[0].Description, Is.EqualTo("tool description"));
            AssertJson(
                removedTools[0].InputSchema,
                @"{""type"":""object"",""properties"":{},""required"":[]}"
            );
            Assert.That(removedTools[0].Annotations, Is.Null);
            Assert.That(removedTools[0].Frame, Is.SameAs(page.MainFrame));
            Assert.That(await removedTools[0].FormElementAsync(), Is.Not.Null);
            Assert.That(removedTools[0].Location, Is.Null);
        }

        [Test, PuppeteerTest("webmcp.spec", "Page.webmcp", "should fire toolinvoked events")]
        public async Task ShouldFireToolInvokedEvents()
        {
            await using var browser = await LaunchAsync(
                WebMcpOptions(),
                TestConstants.LoggerFactory
            );
            var page = (CdpPage)await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            Assert.That(page.WebMcp, Is.Not.Null);

            var toolAdded = NextToolsAddedAsync(page);

            // Register a WebMCP tool.
            await page.EvaluateFunctionAsync(
                @"async () => {
                await document.modelContext?.registerTool({
                    name: 'test-tool-1',
                    description: 'A test tool 1',
                    inputSchema: {
                        type: 'object',
                        properties: { text: { type: 'string', description: 'Some text' } },
                        required: ['text'],
                    },
                    execute: () => {},
                    
                });
            }"
            );

            var addedTool = (await toolAdded)[0];

            var addedToolCalled = new TaskCompletionSource<WebMcpToolCall>();
            addedTool.ToolInvoked += (_, call) => addedToolCalled.TrySetResult(call);

            var toolCalled = new TaskCompletionSource<WebMcpToolCall>();
            page.WebMcp.ToolInvoked += (_, call) => toolCalled.TrySetResult(call);

            // Execute WebMCP tool.
            await page.EvaluateFunctionAsync(
                @"async () => {
                const [tool] = await document.modelContext.getTools();
                void document.modelContext.executeTool(tool, { text: 'test' });
            }"
            );

            var addedToolCall = await addedToolCalled.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var toolCall = await toolCalled.Task.WaitAsync(TimeSpan.FromSeconds(5));

            async Task ExpectToolCallAsync(WebMcpToolCall call)
            {
                Assert.That(call.Id, Is.Not.Null);
                Assert.That(call.Tool, Is.Not.Null);
                Assert.That(call.Tool.Name, Is.EqualTo("test-tool-1"));
                Assert.That(call.Tool.Description, Is.EqualTo("A test tool 1"));
                AssertJson(
                    call.Tool.InputSchema,
                    @"{""type"":""object"",""properties"":{""text"":{""type"":""string"",""description"":""Some text""}},""required"":[""text""]}"
                );
                Assert.That(call.Tool.Frame, Is.SameAs(page.MainFrame));
                Assert.That(await call.Tool.FormElementAsync(), Is.Null);
                Assert.That(call.Tool.Location, Is.Not.Null);
                AssertJson(call.Input, @"{""text"":""test""}");
            }

            await ExpectToolCallAsync(addedToolCall);
            await ExpectToolCallAsync(toolCall);
        }

        [
            Test,
            PuppeteerTest(
                "webmcp.spec",
                "Page.webmcp",
                "should fire toolresponded event with success"
            )
        ]
        public async Task ShouldFireToolRespondedEventWithSuccess()
        {
            await using var browser = await LaunchAsync(
                WebMcpOptions(),
                TestConstants.LoggerFactory
            );
            var page = (CdpPage)await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            Assert.That(page.WebMcp, Is.Not.Null);

            // Register a WebMCP tool.
            await page.EvaluateFunctionAsync(
                @"async () => {
                await document.modelContext?.registerTool({
                    name: 'test-tool-1',
                    description: 'A test tool 1',
                    inputSchema: {
                        type: 'object',
                        properties: { text: { type: 'string', description: 'Some text' } },
                        required: ['text'],
                    },
                    execute: ({ text }) => `hello ${text}`,
                });
            }"
            );

            var toolCalled = new TaskCompletionSource<WebMcpToolCall>();
            page.WebMcp.ToolInvoked += (_, call) => toolCalled.TrySetResult(call);

            var toolResponded = new TaskCompletionSource<WebMcpToolCallResult>();
            page.WebMcp.ToolResponded += (_, result) => toolResponded.TrySetResult(result);

            // Execute WebMCP tool.
            await page.EvaluateFunctionAsync(
                @"async () => {
                const [tool] = await document.modelContext.getTools();
                void document.modelContext.executeTool(tool, { text: 'world' });
            }"
            );

            var call = await toolCalled.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var response = await toolResponded.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.That(response.Id, Is.EqualTo(call.Id));
            Assert.That(response.Call, Is.SameAs(call));
            Assert.That(response.Status, Is.EqualTo(WebMcpInvocationStatus.Completed));
            Assert.That(response.Output?.ToString(), Is.EqualTo("hello world"));
            Assert.That(response.ErrorText, Is.Null);
            Assert.That(response.Exception, Is.Null);
        }

        [
            Test,
            PuppeteerTest(
                "webmcp.spec",
                "Page.webmcp",
                "should fire toolresponded event with exception"
            )
        ]
        public async Task ShouldFireToolRespondedEventWithException()
        {
            await using var browser = await LaunchAsync(
                WebMcpOptions(),
                TestConstants.LoggerFactory
            );
            var page = (CdpPage)await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            Assert.That(page.WebMcp, Is.Not.Null);

            // Register a WebMCP tool.
            await page.EvaluateFunctionAsync(
                @"async () => {
                await document.modelContext?.registerTool({
                    name: 'raise-exception-tool',
                    description: 'A tool that raises JS exception',
                    execute: () => {
                        throw new Error('sorry!');
                    },
                });
            }"
            );

            var toolCalled = new TaskCompletionSource<WebMcpToolCall>();
            page.WebMcp.ToolInvoked += (_, call) => toolCalled.TrySetResult(call);

            var toolResponded = new TaskCompletionSource<WebMcpToolCallResult>();
            page.WebMcp.ToolResponded += (_, result) => toolResponded.TrySetResult(result);

            // Execute WebMCP tool.
            await page.EvaluateFunctionAsync(
                @"async () => {
                const [tool] = await document.modelContext.getTools();
                void document.modelContext.executeTool(tool);
            }"
            );

            var call = await toolCalled.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var response = await toolResponded.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.That(response.Id, Is.EqualTo(call.Id));
            Assert.That(response.Call, Is.SameAs(call));
            Assert.That(response.Status, Is.EqualTo(WebMcpInvocationStatus.Error));
            Assert.That(response.Output, Is.Null);
            Assert.That(response.ErrorText, Is.EqualTo(string.Empty));
            Assert.That(response.Exception, Is.Not.Null);
            Assert.That(response.Exception.Description, Does.Contain("sorry"));
        }

        [
            Test,
            PuppeteerTest(
                "webmcp.spec",
                "Page.webmcp",
                "should fire toolresponded event with errorText"
            )
        ]
        public async Task ShouldFireToolRespondedEventWithErrorText()
        {
            await using var browser = await LaunchAsync(
                WebMcpOptions(),
                TestConstants.LoggerFactory
            );
            var page = (CdpPage)await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            Assert.That(page.WebMcp, Is.Not.Null);

            var toolsAddedTcs = new TaskCompletionSource<WebMcpTool[]>();
            page.WebMcp.ToolsAdded += (_, e) => toolsAddedTcs.TrySetResult(e.Tools);

            // Register a declarative WebMCP tool.
            await page.EvaluateFunctionAsync(
                @"() => {
                const form = document.createElement('form');
                form.setAttribute('toolname', 'declarative-tool-name');
                form.setAttribute('tooldescription', 'tool description');
                form.setAttribute('toolautosubmit', '');
                document.body.appendChild(form);
            }"
            );

            await toolsAddedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var toolCalledTcs = new TaskCompletionSource<WebMcpToolCall>();
            page.WebMcp.ToolInvoked += (_, call) => toolCalledTcs.TrySetResult(call);

            var toolRespondedTcs = new TaskCompletionSource<WebMcpToolCallResult>();
            page.WebMcp.ToolResponded += (_, result) => toolRespondedTcs.TrySetResult(result);

            // Execute declarative WebMCP tool with an unknown parameter.
            await page.EvaluateFunctionAsync(
                @"async () => {
                const [tool] = await document.modelContext.getTools();
                void document.modelContext.executeTool(tool, { nonexistent: 'value' });
            }"
            );

            var call = await toolCalledTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var response = await toolRespondedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.That(response.Id, Is.EqualTo(call.Id));
            Assert.That(response.Call, Is.SameAs(call));
            Assert.That(response.Status, Is.EqualTo(WebMcpInvocationStatus.Error));
            Assert.That(response.Output, Is.Null);
            Assert.That(
                response.ErrorText,
                Is.EqualTo(
                    "Input contains a parameter \"nonexistent\" but there is no such parameter for the tool"
                )
            );
            Assert.That(response.Exception, Is.Null);
        }

        [Test, PuppeteerTest("webmcp.spec", "Page.webmcp", "should invoke tool")]
        public async Task ShouldInvokeTool()
        {
            await using var browser = await LaunchAsync(
                WebMcpOptions(),
                TestConstants.LoggerFactory
            );
            var page = (CdpPage)await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            Assert.That(page.WebMcp, Is.Not.Null);

            var toolAddedTcs = new TaskCompletionSource<bool>();
            page.WebMcp.ToolsAdded += (_, _) => toolAddedTcs.TrySetResult(true);

            await page.EvaluateFunctionAsync(
                @"async () => {
                await document.modelContext.registerTool({
                    name: 'test-tool-1',
                    description: 'A test tool 1',
                    inputSchema: {
                        type: 'object',
                        properties: { text: { type: 'string', description: 'Some text' } },
                        required: ['text'],
                    },
                    execute: (params) => {
                        return `hello ${params.text}`;
                    },
                });
            }"
            );

            await toolAddedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var tools = page.WebMcp.Tools();
            var tool = tools[0];

            var toolCalledTcs = new TaskCompletionSource<WebMcpToolCall>();
            page.WebMcp.ToolInvoked += (_, call) => toolCalledTcs.TrySetResult(call);

            var response = await tool.ExecuteAsync(new { text = "world" });
            var call = await toolCalledTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.That(response.Id, Is.EqualTo(call.Id));
            Assert.That(response.Call, Is.SameAs(call));
            Assert.That(response.Status, Is.EqualTo(WebMcpInvocationStatus.Completed));
            Assert.That(response.Output?.ToString(), Is.EqualTo("hello world"));
            Assert.That(response.ErrorText, Is.Null);
            Assert.That(response.Exception, Is.Null);
        }

        [
            Test,
            PuppeteerTest(
                "webmcp.spec",
                "Page.webmcp",
                "should not invoke a replaced tool with the same name"
            )
        ]
        public async Task ShouldNotInvokeAReplacedToolWithTheSameName()
        {
            await using var browser = await LaunchAsync(
                WebMcpOptions(),
                TestConstants.LoggerFactory
            );
            var page = (CdpPage)await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            var oldToolAdded = new TaskCompletionSource<bool>();
            EventHandler<WebMcpToolsAddedEventArgs> onOldAdded = (_, _) =>
                oldToolAdded.TrySetResult(true);
            page.WebMcp.ToolsAdded += onOldAdded;
            await page.EvaluateFunctionAsync(
                @"async () => {
                const controller = new AbortController();
                window.__controller = controller;
                await document.modelContext?.registerTool(
                    {
                        name: 'same-name',
                        description: 'Old tool',
                        execute: () => 'old',
                    },
                    { signal: controller.signal },
                );
            }"
            );
            await oldToolAdded.Task.WaitAsync(TimeSpan.FromSeconds(5));
            page.WebMcp.ToolsAdded -= onOldAdded;
            var oldTool = page.WebMcp.Tools()[0];

            var oldToolRemoved = new TaskCompletionSource<bool>();
            page.WebMcp.ToolsRemoved += (_, _) => oldToolRemoved.TrySetResult(true);
            await page.EvaluateFunctionAsync("() => window.__controller.abort()");
            await oldToolRemoved.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var newToolAdded = new TaskCompletionSource<bool>();
            page.WebMcp.ToolsAdded += (_, _) => newToolAdded.TrySetResult(true);
            await page.EvaluateFunctionAsync(
                @"async () => {
                await document.modelContext?.registerTool({
                    name: 'same-name',
                    description: 'New tool',
                    execute: () => 'new',
                });
            }"
            );
            await newToolAdded.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var tools = page.WebMcp.Tools();
            Assert.That(tools, Has.Length.EqualTo(1));
            var newTool = tools[0];
            Assert.That(newTool, Is.Not.SameAs(oldTool));

            Assert.CatchAsync<PuppeteerException>(() => oldTool.ExecuteAsync());
            var response = await newTool.ExecuteAsync();
            Assert.That(response.Status, Is.EqualTo(WebMcpInvocationStatus.Completed));
            Assert.That(response.Output?.ToString(), Is.EqualTo("new"));
        }

        [Test, PuppeteerTest("webmcp.spec", "Page.webmcp", "should cancel tool execution")]
        public async Task ShouldCancelToolExecution()
        {
            await using var browser = await LaunchAsync(
                WebMcpOptions(),
                TestConstants.LoggerFactory
            );
            var page = (CdpPage)await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            Assert.That(page.WebMcp, Is.Not.Null);

            var toolAddedTcs = new TaskCompletionSource<bool>();
            page.WebMcp.ToolsAdded += (_, _) => toolAddedTcs.TrySetResult(true);

            // Register an imperative WebMCP tool with a delayed response.
            await page.EvaluateFunctionAsync(
                @"async () => {
                await document.modelContext.registerTool({
                    name: 'test-tool-1',
                    description: 'A test tool 1',
                    inputSchema: {
                        type: 'object',
                        properties: { text: { type: 'string', description: 'Some text' } },
                        required: ['text'],
                    },
                    execute: () => {
                        return new Promise(resolve => {
                            setTimeout(() => {
                                resolve('done');
                            }, 5000);
                        });
                    },
                });
            }"
            );

            await toolAddedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var tool = page.WebMcp.Tools()[0];

            var toolCalledTcs = new TaskCompletionSource<WebMcpToolCall>();
            page.WebMcp.ToolInvoked += (_, call) => toolCalledTcs.TrySetResult(call);

            using var cts = new CancellationTokenSource();
            var executeTask = tool.ExecuteAsync(
                new { text = "world" },
                new WebMcpToolExecuteOptions { CancellationToken = cts.Token }
            );

            var call = await toolCalledTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await cts.CancelAsync();

            var response = await executeTask;

            Assert.That(response.Id, Is.EqualTo(call.Id));
            Assert.That(response.Call, Is.SameAs(call));
            Assert.That(response.Status, Is.EqualTo(WebMcpInvocationStatus.Canceled));
            Assert.That(response.Output, Is.Null);
            Assert.That(response.ErrorText, Is.EqualTo(string.Empty));
            Assert.That(response.Exception, Is.Null);
        }

        [
            Test,
            PuppeteerTest(
                "webmcp.spec",
                "Page.webmcp",
                "should cancel tool execution with already aborted signal"
            )
        ]
        public async Task ShouldCancelToolExecutionWithAlreadyAbortedSignal()
        {
            await using var browser = await LaunchAsync(
                WebMcpOptions(),
                TestConstants.LoggerFactory
            );
            var page = (CdpPage)await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            Assert.That(page.WebMcp, Is.Not.Null);

            var toolAddedTcs = new TaskCompletionSource<bool>();
            page.WebMcp.ToolsAdded += (_, _) => toolAddedTcs.TrySetResult(true);

            // Register an imperative WebMCP tool with a delayed response.
            await page.EvaluateFunctionAsync(
                @"async () => {
                await document.modelContext.registerTool({
                    name: 'test-tool-1',
                    description: 'A test tool 1',
                    inputSchema: {
                        type: 'object',
                        properties: { text: { type: 'string', description: 'Some text' } },
                        required: ['text'],
                    },
                    execute: () => {
                        return new Promise(resolve => {
                            setTimeout(() => {
                                resolve('done');
                            }, 5000);
                        });
                    },
                });
            }"
            );

            await toolAddedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var tool = page.WebMcp.Tools()[0];

            var toolCalledTcs = new TaskCompletionSource<WebMcpToolCall>();
            page.WebMcp.ToolInvoked += (_, call) => toolCalledTcs.TrySetResult(call);

            using var cts = new CancellationTokenSource();
            await cts.CancelAsync();
            var response = await tool.ExecuteAsync(
                new { text = "world" },
                new WebMcpToolExecuteOptions { CancellationToken = cts.Token }
            );

            var call = await toolCalledTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.That(response.Id, Is.EqualTo(call.Id));
            Assert.That(response.Call, Is.SameAs(call));
            Assert.That(response.Status, Is.EqualTo(WebMcpInvocationStatus.Canceled));
            Assert.That(response.Output, Is.Null);
            Assert.That(response.ErrorText, Is.EqualTo(string.Empty));
            Assert.That(response.Exception, Is.Null);
        }

        [
            Test,
            PuppeteerTest(
                "webmcp.spec",
                "Page.webmcp",
                "should handle multiple navigations and report tools correctly"
            )
        ]
        public async Task ShouldHandleMultipleNavigationsAndReportToolsCorrectly()
        {
            await using var browser = await LaunchAsync(
                WebMcpOptions(),
                TestConstants.LoggerFactory
            );
            var page = (CdpPage)await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            // 1. Register tool on first context
            var toolsAddedTcs = new TaskCompletionSource<bool>();
            page.WebMcp.ToolsAdded += (_, _) => toolsAddedTcs.TrySetResult(true);

            await page.EvaluateFunctionAsync(
                @"() => {
                const form = document.createElement('form');
                form.setAttribute('toolname', 'tool-1');
                form.setAttribute('tooldescription', 'desc-1');
                document.body.appendChild(form);
            }"
            );
            await toolsAddedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.That(page.WebMcp.Tools().Length, Is.EqualTo(1));
            Assert.That(page.WebMcp.Tools()[0].Name, Is.EqualTo("tool-1"));

            // 2. Navigate to new page - tools should be removed
            var toolsRemovedTcs = new TaskCompletionSource<bool>();
            page.WebMcp.ToolsRemoved += (_, _) => toolsRemovedTcs.TrySetResult(true);

            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");
            await toolsRemovedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.That(page.WebMcp.Tools(), Is.Empty);

            // 3. Register tool on second context
            toolsAddedTcs = new TaskCompletionSource<bool>();
            page.WebMcp.ToolsAdded += (_, _) => toolsAddedTcs.TrySetResult(true);

            await page.EvaluateFunctionAsync(
                @"() => {
                const form = document.createElement('form');
                form.setAttribute('toolname', 'tool-2');
                form.setAttribute('tooldescription', 'desc-2');
                document.body.appendChild(form);
            }"
            );
            await toolsAddedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.That(page.WebMcp.Tools().Length, Is.EqualTo(1));
            Assert.That(page.WebMcp.Tools()[0].Name, Is.EqualTo("tool-2"));

            // 4. Navigate again - tools should be removed again
            toolsRemovedTcs = new TaskCompletionSource<bool>();
            page.WebMcp.ToolsRemoved += (_, _) => toolsRemovedTcs.TrySetResult(true);

            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");
            await toolsRemovedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.That(page.WebMcp.Tools(), Is.Empty);
        }

        [
            Test,
            PuppeteerTest(
                "webmcp.spec",
                "Page.webmcp",
                "should not reset tools on same-document navigation"
            )
        ]
        public async Task ShouldNotResetToolsOnSameDocumentNavigation()
        {
            await using var browser = await LaunchAsync(
                WebMcpOptions(),
                TestConstants.LoggerFactory
            );
            var page = (CdpPage)await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            var toolsAddedTcs = new TaskCompletionSource<bool>();
            page.WebMcp.ToolsAdded += (_, _) => toolsAddedTcs.TrySetResult(true);

            await page.EvaluateFunctionAsync(
                @"() => {
                const form = document.createElement('form');
                form.setAttribute('toolname', 'declarative-tool-name');
                form.setAttribute('tooldescription', 'tool description');
                document.body.appendChild(form);
            }"
            );
            await toolsAddedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.That(page.WebMcp.Tools().Length, Is.EqualTo(1));

            // Same-document (hash) navigation should not reset tools.
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html#hash");

            // Tools should still be present because context was not destroyed.
            Assert.That(page.WebMcp.Tools().Length, Is.EqualTo(1));
            Assert.That(page.WebMcp.Tools()[0].Name, Is.EqualTo("declarative-tool-name"));
        }

        [
            Test,
            PuppeteerTest("webmcp.spec", "Page.webmcp", "should remove tools on frame navigation")
        ]
        public async Task ShouldRemoveToolsOnFrameNavigation()
        {
            await using var browser = await LaunchAsync(
                WebMcpOptions(),
                TestConstants.LoggerFactory
            );
            var page = (CdpPage)await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            var toolsAdded = NextToolsAddedAsync(page);

            // Register a declarative WebMCP tool.
            await page.EvaluateFunctionAsync(
                @"() => {
                const form = document.createElement('form');
                form.setAttribute('toolname', 'declarative-tool-name');
                form.setAttribute('tooldescription', 'tool description');
                document.body.appendChild(form);
            }"
            );

            await toolsAdded;

            var toolsRemoved = NextToolsRemovedAsync(page);

            // Reload page forces frame navigation.
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            var removedTools = await toolsRemoved;
            Assert.That(removedTools, Has.Length.EqualTo(1));
            Assert.That(removedTools[0].Name, Is.EqualTo("declarative-tool-name"));
            Assert.That(page.WebMcp.Tools(), Is.Empty);
        }

        [
            Test,
            PuppeteerTest(
                "webmcp.spec",
                "Page.webmcp",
                "should emit issue event from WebMCP form missing tooldescription"
            )
        ]
        public async Task ShouldEmitIssueEventFromWebMcpFormMissingToolDescription()
        {
            await using var browser = await LaunchAsync(
                WebMcpOptions(),
                TestConstants.LoggerFactory
            );
            var page = (CdpPage)await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            var issueTcs = new TaskCompletionSource<Issue>();
            page.Issue += (_, e) => issueTcs.TrySetResult(e.Issue);

            await page.SetContentAsync("<form toolname=\"mytool\"></form>");

            var issue = await issueTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.That(issue, Is.Not.Null);
            Assert.That(issue.Code, Is.EqualTo("GenericIssue"));
            Assert.That(
                issue
                    .Details.GetProperty("genericIssueDetails")
                    .GetProperty("errorType")
                    .GetString(),
                Is.EqualTo("FormModelContextMissingToolDescription")
            );
        }

        private static async Task<WebMcpTool[]> NextToolsAddedAsync(CdpPage page)
        {
            var tcs = new TaskCompletionSource<WebMcpTool[]>();
            void OnToolsAdded(object sender, WebMcpToolsAddedEventArgs e) =>
                tcs.TrySetResult(e.Tools);
            page.WebMcp.ToolsAdded += OnToolsAdded;
            try
            {
                return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
            finally
            {
                page.WebMcp.ToolsAdded -= OnToolsAdded;
            }
        }

        private static async Task<WebMcpTool[]> NextToolsRemovedAsync(CdpPage page)
        {
            var tcs = new TaskCompletionSource<WebMcpTool[]>();
            void OnToolsRemoved(object sender, WebMcpToolsRemovedEventArgs e) =>
                tcs.TrySetResult(e.Tools);
            page.WebMcp.ToolsRemoved += OnToolsRemoved;
            try
            {
                return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
            finally
            {
                page.WebMcp.ToolsRemoved -= OnToolsRemoved;
            }
        }

        private static void AssertJson(object actual, string expected) =>
            Assert.That(
                JsonNode.DeepEquals(JsonNode.Parse(actual.ToString()), JsonNode.Parse(expected)),
                Is.True,
                $"Actual JSON: {actual}"
            );
    }
}
