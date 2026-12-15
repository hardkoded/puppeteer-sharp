#if !CDP_ONLY

using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using PuppeteerSharp.Bidi;
using WebDriverBiDi.Script;

namespace PuppeteerSharp.Tests.BidiSerializerTests;

public class BidiSerializerTests
{
    private static string Json(LocalValue value) =>
        JsonSerializer.Serialize(value, value.GetType());

    [Test]
    public void ShouldSerializePlainObjectsContainingBigInt()
    {
        var actual = BidiSerializer.Serialize(
            new Dictionary<string, object> { ["a"] = BigInteger.One }
        );

        Assert.That(
            Json(actual),
            Is.EqualTo(
                Json(
                    LocalValue.Object(
                        new Dictionary<string, LocalValue>
                        {
                            ["a"] = LocalValue.BigInt(BigInteger.One),
                        }
                    )
                )
            )
        );
    }

    [Test]
    public void ShouldSerializeNestedObjectsAndArraysContainingBigInt()
    {
        var actual = BidiSerializer.Serialize(
            new Dictionary<string, object>
            {
                ["a"] = new Dictionary<string, object> { ["b"] = BigInteger.One },
                ["c"] = new List<object> { new BigInteger(2) },
            }
        );

        var expected = LocalValue.Object(
            new Dictionary<string, LocalValue>
            {
                ["a"] = LocalValue.Object(
                    new Dictionary<string, LocalValue> { ["b"] = LocalValue.BigInt(BigInteger.One) }
                ),
                ["c"] = LocalValue.Array([LocalValue.BigInt(new BigInteger(2))]),
            }
        );
        Assert.That(Json(actual), Is.EqualTo(Json(expected)));
    }

    [Test]
    public void ShouldSerializeSharedNonCircularReferences()
    {
        var sharedObj = new Dictionary<string, object> { ["x"] = BigInteger.One };
        var expectedSharedObj = LocalValue.Object(
            new Dictionary<string, LocalValue> { ["x"] = LocalValue.BigInt(BigInteger.One) }
        );

        Assert.That(
            Json(
                BidiSerializer.Serialize(
                    new Dictionary<string, object> { ["a"] = sharedObj, ["b"] = sharedObj }
                )
            ),
            Is.EqualTo(
                Json(
                    LocalValue.Object(
                        new Dictionary<string, LocalValue>
                        {
                            ["a"] = expectedSharedObj,
                            ["b"] = expectedSharedObj,
                        }
                    )
                )
            )
        );
        Assert.That(
            Json(BidiSerializer.Serialize(new List<object> { sharedObj, sharedObj })),
            Is.EqualTo(Json(LocalValue.Array([expectedSharedObj, expectedSharedObj])))
        );

        var sharedArr = new List<object> { BigInteger.One };
        var expectedSharedArr = LocalValue.Array([LocalValue.BigInt(BigInteger.One)]);

        Assert.That(
            Json(
                BidiSerializer.Serialize(
                    new Dictionary<string, object> { ["a"] = sharedArr, ["b"] = sharedArr }
                )
            ),
            Is.EqualTo(
                Json(
                    LocalValue.Object(
                        new Dictionary<string, LocalValue>
                        {
                            ["a"] = expectedSharedArr,
                            ["b"] = expectedSharedArr,
                        }
                    )
                )
            )
        );
        Assert.That(
            Json(BidiSerializer.Serialize(new List<object> { sharedArr, sharedArr })),
            Is.EqualTo(Json(LocalValue.Array([expectedSharedArr, expectedSharedArr])))
        );
    }

    [Test]
    public void ShouldRejectCircularObjects()
    {
        var obj = new Dictionary<string, object>();
        obj["self"] = obj;

        var ex = Assert.Throws<PuppeteerException>(() => BidiSerializer.Serialize(obj));
        Assert.That(ex.Message, Does.Contain("Recursive objects are not allowed."));
    }

    [Test]
    public void ShouldRejectCircularArrays()
    {
        var arr = new List<object>();
        arr.Add(arr);

        var ex = Assert.Throws<PuppeteerException>(() => BidiSerializer.Serialize(arr));
        Assert.That(ex.Message, Does.Contain("Recursive objects are not allowed."));
    }
}

#endif
