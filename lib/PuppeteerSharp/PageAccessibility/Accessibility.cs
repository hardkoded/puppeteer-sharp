using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Helpers.Json;

namespace PuppeteerSharp.PageAccessibility
{
    /// <inheritdoc/>
    public class Accessibility : IAccessibility
    {
        private readonly Func<Realm> _realmProvider;

        internal Accessibility(Func<Realm> realmProvider)
        {
            _realmProvider = realmProvider;
        }

        /// <inheritdoc/>
        public async Task<SerializedAXNode> SnapshotAsync(
            AccessibilitySnapshotOptions options = null
        )
        {
            // The session of a frame and the ID of the main frame can change, so read them on every call.
            var realm = _realmProvider();
            var client = (CDPSession)realm.Environment.Client;

            var response = await client
                .SendAsync<AccessibilityGetFullAXTreeResponse>(
                    "Accessibility.getFullAXTree",
                    new AccessibilityGetFullAXTreeRequest
                    {
                        FrameId = (realm.Environment as Frame)?.Id,
                    }
                )
                .ConfigureAwait(false);
            var nodes = response.Nodes;
            JsonElement? backendNodeId = null;
            if (options?.Root != null)
            {
                var node = await client
                    .SendAsync<DomDescribeNodeResponse>(
                        "DOM.describeNode",
                        new DomDescribeNodeRequest
                        {
                            ObjectId = options.Root is ICdpHandle cdpRoot
                                ? cdpRoot.RemoteObject.ObjectId
                                : ((JSHandle)options.Root).Id,
                        }
                    )
                    .ConfigureAwait(false);
                backendNodeId = node.Node.BackendNodeId;
            }

            var defaultRoot = AXNode.CreateTree(realm, nodes);
            if (defaultRoot == null)
            {
                return null;
            }

            var needle = defaultRoot;
            if (backendNodeId != null)
            {
                needle = defaultRoot.Find(node =>
                    node.Payload.BackendDOMNodeId.ValueKind == JsonValueKind.Number
                    && node.Payload.BackendDOMNodeId.GetInt32() == backendNodeId.Value.GetInt32()
                );
                if (needle == null)
                {
                    return null;
                }
            }

            if (options?.IncludeIframes == true)
            {
                await PopulateIframesAsync(needle, options).ConfigureAwait(false);
            }

            if (options?.InterestingOnly == false)
            {
                return SerializeTree(needle)[0];
            }

            var interestingNodes = new List<AXNode>();
            CollectInterestingNodes(interestingNodes, defaultRoot, false);

            var result = SerializeTree(needle, interestingNodes);
            if (result.Length > 1)
            {
                var container = needle.Serialize();
                container.Children = result;
                return container;
            }

            return result.Length > 0 ? result[0] : null;
        }

        private async Task PopulateIframesAsync(AXNode node, AccessibilitySnapshotOptions options)
        {
            var realm = _realmProvider();

            // `role="presentation"` on an iframe removes the iframe's own semantics,
            // not the embedded document, so Chromium reports it as
            // `IframePresentational` and its content is still exposed.
            var role = node.Payload.Role?.Value.ToObject<string>();
            if (role == "Iframe" || role == "IframePresentational")
            {
                if (node.Payload.BackendDOMNodeId.ValueKind != JsonValueKind.Number)
                {
                    return;
                }

                try
                {
                    var handle = await realm
                        .AdoptBackendNodeAsync(node.Payload.BackendDOMNodeId.GetInt32())
                        .ConfigureAwait(false);

                    if (handle == null)
                    {
                        return;
                    }

                    await using (handle.ConfigureAwait(false))
                    {
                        var frame = await handle.ContentFrameAsync().ConfigureAwait(false);

                        if (frame is not Frame childFrame)
                        {
                            return;
                        }

                        // Scope `Root` to the originating frame; child frames snapshot
                        // their own full subtrees.
                        var iframeSnapshot = await childFrame
                            .Accessibility.SnapshotAsync(
                                new AccessibilitySnapshotOptions
                                {
                                    InterestingOnly = options.InterestingOnly,
                                    IncludeIframes = options.IncludeIframes,
                                }
                            )
                            .ConfigureAwait(false);
                        node.IframeSnapshot = iframeSnapshot;
                    }
                }
                catch (Exception ex)
                {
                    // Frames can get detached at any time resulting in errors.
                    var logger = (
                        (CDPSession)realm.Environment.Client
                    ).LoggerFactory?.CreateLogger<Accessibility>();
                    logger?.ErrorGettingIframeAccessibilitySnapshot(ex);
                }
            }

            await Task.WhenAll(node.Children.Select(child => PopulateIframesAsync(child, options)))
                .ConfigureAwait(false);
        }

        private void CollectInterestingNodes(
            List<AXNode> collection,
            AXNode node,
            bool insideControl
        )
        {
            if (node.IsInteresting(insideControl) || node.IframeSnapshot != null)
            {
                collection.Add(node);
            }

            if (node.IsLeafNode())
            {
                return;
            }

            insideControl = insideControl || node.IsControl();
            foreach (var child in node.Children)
            {
                CollectInterestingNodes(collection, child, insideControl);
            }
        }

        private SerializedAXNode[] SerializeTree(AXNode node, List<AXNode> whitelistedNodes = null)
        {
            var children = new List<SerializedAXNode>();
            foreach (var child in node.Children)
            {
                children.AddRange(SerializeTree(child, whitelistedNodes));
            }

            if (whitelistedNodes?.Contains(node) == false)
            {
                return children.ToArray();
            }

            var serializedNode = node.Serialize();
            if (children.Count > 0)
            {
                serializedNode.Children = [.. children];
            }

            if (node.IframeSnapshot != null)
            {
                serializedNode.Children ??= [];
                var childrenList = new List<SerializedAXNode>(serializedNode.Children)
                {
                    node.IframeSnapshot,
                };
                serializedNode.Children = [.. childrenList];
            }

            return [serializedNode];
        }
    }
}
