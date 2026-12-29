using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PuppeteerSharp.Bidi;
using WebDriverBiDi;
using WebDriverBiDi.JsonConverters;

namespace PuppeteerSharp.Tests.UtilitiesTests;

public class BidiJsonSerializerContextTests
{
    [Test]
    public void AllCustomCommandsShouldBeRegistered()
    {
        var options = CreateAotOptions();
        var commands = typeof(BidiJsonSerializerContext)
            .Assembly.GetTypes()
            .Where(type => !type.IsAbstract && type.IsSubclassOf(typeof(CommandParameters)))
            .ToList();

        Assert.That(commands, Is.Not.Empty);

        var missing = commands
            .SelectMany(type => new[] { type, GetResultType(type) })
            .Where(type => !options.TryGetTypeInfo(type, out _))
            .Select(type => type.FullName);

        Assert.That(
            missing,
            Is.Empty,
            "Add a [JsonSerializable] entry to BidiJsonSerializerContext for each of these types."
        );
    }

    [Test]
    public void ShouldDescribeTheCdpArguments() =>
        Assert.That(
            BidiJsonSerializerContext.Default.GetTypeInfo(typeof(JsonElement)),
            Is.Not.Null,
            "BidiCdpSession sends each CDP argument as a JsonElement."
        );

    [Test]
    public void BidiCodeShouldNotSendAnonymousTypes()
    {
        var files = Directory.GetFiles(
            GetBidiSourceDirectory(),
            "*.cs",
            SearchOption.AllDirectories
        );
        Assert.That(files, Is.Not.Empty);

        Assert.That(
            files.Where(path => Regex.IsMatch(File.ReadAllText(path), @"\bnew\s*\{")),
            Is.Empty,
            "A source-generated context can't describe an anonymous type, so sending one fails in "
                + "Native AOT. Use a type registered in SystemTextJsonSerializationContext instead."
        );
    }

    // What the driver uses when reflection-based serialization is disabled, as in Native AOT.
    private static JsonSerializerOptions CreateAotOptions() =>
        new()
        {
            TypeInfoResolver = JsonTypeInfoResolver.Combine(
                WebDriverBiDiJsonSerializerContext.Default,
                BidiJsonSerializerContext.Default
            ),
        };

    private static string GetBidiSourceDirectory([CallerFilePath] string testPath = null) =>
        Path.GetFullPath(
            Path.Combine(Path.GetDirectoryName(testPath), "..", "..", "PuppeteerSharp", "Bidi")
        );

    private static Type GetResultType(Type commandType)
    {
        var type = commandType;
        while (
            !type.IsGenericType || type.GetGenericTypeDefinition() != typeof(CommandParameters<>)
        )
        {
            type = type.BaseType;
        }

        return type.GetGenericArguments()[0];
    }
}
