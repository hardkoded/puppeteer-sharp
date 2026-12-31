using System.Text.Json;
using NUnit.Framework;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.QueryHandlers;

namespace PuppeteerSharp.Tests.PSelectorParserTests
{
    public class PSelectorParserTests : PuppeteerBaseTest
    {
        private const string Spec = "PSelectorParser.test";
        private const string Suite = "PSelectorParser parsePSelectors";
        private const string Empty = Suite + " empty and whitespace selectors";
        private const string PureCss = Suite + " pure CSS selectors";
        private const string Nesting = Suite + " nesting selectors";
        private const string PseudoClasses = Suite + " pseudo-classes";
        private const string DeepCombinators = Suite + " deep combinators (>>> and >>>>)";
        private const string PPseudoElements = Suite + " P-pseudo-elements (::-p-*)";
        private const string Arguments = Suite + " argument unquoting and escaping";
        private const string SelectorLists = Suite + " selector lists (commas)";
        private const string HasAria = Suite + " hasAria";
        private const string Malformed = Suite + " malformed selectors";

        [
            Test,
            PuppeteerTest(Spec, Empty, "returns empty list for empty and whitespace-only strings")
        ]
        public void ReturnsEmptyListForEmptyAndWhitespaceOnlyStrings()
        {
            foreach (var input in new[] { "", "   ", "\t\n\r " })
            {
                ExpectParsed(input, [], isPureCss: true);
            }
        }

        [Test, PuppeteerTest(Spec, Empty, "trims leading and trailing whitespace around selectors")]
        public void TrimsLeadingAndTrailingWhitespaceAroundSelectors()
        {
            ExpectPureCss("  div  ", "div");
            ExpectPureCss("\n\t div > span \t\n", "div>span");
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                PureCss,
                "parses standard CSS selectors and normalizes combinator whitespace"
            )
        ]
        public void ParsesStandardCssSelectorsAndNormalizesCombinatorWhitespace()
        {
            (string Input, string Expected)[] cases =
            [
                ("div", null),
                ("*", null),
                ("#my-id", null),
                (".foo.bar", null),
                ("custom-element#id.a.b", null),
                ("svg|rect", null),
                ("div span", null),
                ("div    span", "div span"),
                ("div > span", "div>span"),
                ("a > b + c ~ d e", "a>b+c~d e"),
                ("[disabled]", null),
                ("input[type=\"text\"]", null),
                ("[title*=\"hello\" i]", null),
            ];
            foreach (var (input, expected) in cases)
            {
                ExpectPureCss(input, expected);
            }
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                PureCss,
                "does not treat P-selector syntax inside attribute values as custom syntax"
            )
        ]
        public void DoesNotTreatPSelectorSyntaxInsideAttributeValuesAsCustomSyntax()
        {
            string[] cases =
            [
                "[data-x=\">>>\"]",
                "[data-x=\">>>>\"]",
                "[data-x=\"::-p-text(foo)\"]",
                "[data-x=\"::-p-aria(Submit)\"]",
                "[data-x=\"a, b\"]",
                "[data-x=\":hover\"]",
                "[data-x=\"a \\\"quoted\\\" b\"]",
            ];
            foreach (var input in cases)
            {
                ExpectPureCss(input);
            }
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                PureCss,
                "treats standard and non-p vendor pseudo-elements as pure CSS"
            )
        ]
        public void TreatsStandardAndNonPVendorPseudoElementsAsPureCss()
        {
            string[] cases =
            [
                "div::before",
                "::part(button)",
                "::slotted(div > span)",
                "::-webkit-scrollbar",
                "::-pfoo(bar)",
                "::-p",
            ];
            foreach (var input in cases)
            {
                ExpectPureCss(input);
            }
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                PureCss,
                "parses escaped characters and non-ASCII identifiers as pure CSS"
            )
        ]
        public void ParsesEscapedCharactersAndNonAsciiIdentifiersAsPureCss()
        {
            string[] cases =
            [
                ".hover\\:bg-red-500",
                ".w-1\\/2",
                "#a\\.b\\>c",
                ".a\\>\\>\\>b",
                ".日本語#über",
                ".\\31 23",
                ".🚀#🎉",
                ".\\🚀",
                "[data-x=\"\\🚀\"]",
            ];
            foreach (var input in cases)
            {
                ExpectPureCss(input);
            }

            ExpectPureCss(
                "::part(foo)::before:hover",
                "::part(foo)::before:hover",
                hasPseudoClasses: true
            );
        }

        [Test, PuppeteerTest(Spec, PureCss, "parses column combinator || and relative selectors")]
        public void ParsesColumnCombinatorAndRelativeSelectors()
        {
            (string Input, string Expected)[] cases =
            [
                ("col.selected || td", "col.selected||td"),
                ("> div", ">div"),
                ("+ span", "+span"),
                ("~ p", "~p"),
            ];
            foreach (var (input, expected) in cases)
            {
                ExpectPureCss(input, expected);
            }
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                PureCss,
                "discards CSS comments without treating comment content as syntax"
            )
        ]
        public void DiscardsCssCommentsWithoutTreatingCommentContentAsSyntax()
        {
            ExpectParsed("/* only comment */", [], isPureCss: true);
            ExpectPureCss("div/*comment*/.foo", "div.foo");
            ExpectPureCss("div /* comment */ .foo", "div .foo");
            ExpectPureCss("div /* >>> ::-p-aria(x) :hover , */ > span", "div>span");
        }

        [Test, PuppeteerTest(Spec, Nesting, "parses pure CSS nesting selectors")]
        public void ParsesPureCssNestingSelectors()
        {
            ExpectPureCss("& > div", "&>div");
            ExpectPureCss("&");
            ExpectPureCss("&.active");
            ExpectPureCss("div & span");
        }

        [Test, PuppeteerTest(Spec, Nesting, "parses nested selectors with p-selector syntax")]
        public void ParsesNestedSelectorsWithPSelectorSyntax() =>
            ExpectParsed("& > div >>> button", [A(A("&>div"), ">>>", A("button"))]);

        [
            Test,
            PuppeteerTest(
                Spec,
                Nesting,
                "parses nested selectors with pseudo classes and p-selector syntax"
            )
        ]
        public void ParsesNestedSelectorsWithPseudoClassesAndPSelectorSyntax() =>
            ExpectParsed(
                "& > div:focus >>>> button:focus",
                [A(A("&>div:focus"), ">>>>", A("button:focus"))],
                hasPseudoClasses: true
            );

        [
            Test,
            PuppeteerTest(
                Spec,
                PseudoClasses,
                "parses simple and functional pseudo-classes without splitting on inner commas"
            )
        ]
        public void ParsesSimpleAndFunctionalPseudoClassesWithoutSplittingOnInnerCommas()
        {
            string[] cases =
            [
                "div:focus",
                ":is(div, span)",
                "div:not(.a, .b)",
                "li:nth-child(2n+1 of .item)",
                "div:has(> span:not(.hidden))",
            ];
            foreach (var input in cases)
            {
                ExpectPureCss(input, input, hasPseudoClasses: true);
            }
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                PseudoClasses,
                "does not expand P-selector tokens inside functional pseudo-class arguments"
            )
        ]
        public void DoesNotExpandPSelectorTokensInsideFunctionalPseudoClassArguments()
        {
            ExpectPureCss(":is(a >>> b)", ":is(a >>> b)", hasPseudoClasses: true);
            ExpectPureCss(":not(::-p-aria(foo))", ":not(::-p-aria(foo))", hasPseudoClasses: true);
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                DeepCombinators,
                "parses descendant deep combinator >>> with and without spaces"
            )
        ]
        public void ParsesDescendantDeepCombinatorWithAndWithoutSpaces()
        {
            foreach (var input in new[] { "div >>> span", "div>>>span", "div \t\n >>> \t\n span" })
            {
                ExpectParsed(input, [A(A("div"), ">>>", A("span"))]);
            }
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                DeepCombinators,
                "parses child deep combinator >>>> with and without spaces"
            )
        ]
        public void ParsesChildDeepCombinatorWithAndWithoutSpaces()
        {
            foreach (var input in new[] { "div >>>> span", "div>>>>span" })
            {
                ExpectParsed(input, [A(A("div"), ">>>>", A("span"))]);
            }
        }

        [Test, PuppeteerTest(Spec, DeepCombinators, "parses chained and mixed deep combinators")]
        public void ParsesChainedAndMixedDeepCombinators()
        {
            ExpectParsed("a >>> b >>> c", [A(A("a"), ">>>", A("b"), ">>>", A("c"))]);
            ExpectParsed("a >>>> b >>>> c", [A(A("a"), ">>>>", A("b"), ">>>>", A("c"))]);
            ExpectParsed(
                "a >>> b >>>> c >>> d",
                [A(A("a"), ">>>", A("b"), ">>>>", A("c"), ">>>", A("d"))]
            );
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                DeepCombinators,
                "combines deep combinators with standard CSS combinators"
            )
        ]
        public void CombinesDeepCombinatorsWithStandardCssCombinators()
        {
            ExpectParsed("div > .a >>> span + p", [A(A("div>.a"), ">>>", A("span+p"))]);
            ExpectParsed("div span >>>> p ~ a", [A(A("div span"), ">>>>", A("p~a"))]);
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                DeepCombinators,
                "handles leading, trailing, standalone, and consecutive deep combinators"
            )
        ]
        public void HandlesLeadingTrailingStandaloneAndConsecutiveDeepCombinators()
        {
            ExpectParsed(">>> div", [A(A(), ">>>", A("div"))]);
            ExpectParsed(">>>> div", [A(A(), ">>>>", A("div"))]);
            ExpectParsed("div >>>", [A(A("div"), ">>>", A())]);
            ExpectParsed(">>>", [A(A(), ">>>", A())]);
            ExpectParsed("div >>> >>>> span", [A(A("div"), ">>>", A(), ">>>>", A("span"))]);
        }

        [Test, PuppeteerTest(Spec, DeepCombinators, "handles angle-bracket counts outside 3 and 4")]
        public void HandlesAngleBracketCountsOutside3And4()
        {
            // Two `>` characters are parsed as two standard child combinators.
            ExpectPureCss("div >> span", "div>>span");

            // Five `>` characters match `>>>>` followed by a standard `>` combinator.
            ExpectParsed("div >>>>> span", [A(A("div"), ">>>>", A(">span"))]);

            // Seven `>` characters match `>>>>` followed by `>>>`.
            ExpectParsed("div >>>>>>> span", [A(A("div"), ">>>>", A(), ">>>", A("span"))]);
        }

        [Test, PuppeteerTest(Spec, PPseudoElements, "parses built-in and custom P-pseudo-elements")]
        public void ParsesBuiltInAndCustomPPseudoElements()
        {
            (string Input, string Name, string Value)[] cases =
            [
                ("::-p-text(hello)", "text", "hello"),
                ("::-p-text-normalized(hello world)", "text-normalized", "hello world"),
                ("::-p-xpath(//div[@id=\"a\"])", "xpath", "//div[@id=\"a\"]"),
                ("::-p-aria(Submit)", "aria", "Submit"),
                (
                    "::-p-aria([name=\"Submit\"][role=\"button\"])",
                    "aria",
                    "[name=\"Submit\"][role=\"button\"]"
                ),
                ("::-p-custom_1(arg)", "custom_1", "arg"),
            ];
            foreach (var (input, name, value) in cases)
            {
                ExpectPValue(input, name, value);
            }
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                PPseudoElements,
                "handles empty or omitted arguments on P-pseudo-elements"
            )
        ]
        public void HandlesEmptyOrOmittedArgumentsOnPPseudoElements()
        {
            ExpectPValue("::-p-text()", "text", string.Empty);
            ExpectPValue("::-p-text", "text", string.Empty);
            ExpectPValue("::-p-aria()", "aria", string.Empty);
            ExpectPValue("::-p-aria", "aria", string.Empty);
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                PPseudoElements,
                "parses P-pseudo-elements interleaved with CSS selectors and combinators"
            )
        ]
        public void ParsesPPseudoElementsInterleavedWithCssSelectorsAndCombinators()
        {
            var textHello = P("text", "hello");
            (string Input, object[] Expected)[] cases =
            [
                ("div::-p-text(hello)", [A(A("div", textHello))]),
                ("::-p-text(hello).active", [A(A(textHello, ".active"))]),
                ("div.a::-p-text(hello).b", [A(A("div.a", textHello, ".b"))]),
                ("div ::-p-text(hello)", [A(A("div ", textHello))]),
                ("::-p-text(hello) span", [A(A(textHello, " span"))]),
                ("div > ::-p-text(hello) > span", [A(A("div>", textHello, ">span"))]),
                ("div::before::-p-text(hello)", [A(A("div::before", textHello))]),
            ];
            foreach (var (input, expected) in cases)
            {
                ExpectParsed(input, expected);
            }
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                PPseudoElements,
                "parses multiple P-pseudo-elements in one compound selector and across deep combinators"
            )
        ]
        public void ParsesMultiplePPseudoElementsInOneCompoundSelectorAndAcrossDeepCombinators()
        {
            ExpectParsed(
                "::-p-text(a)::-p-aria(b)",
                [A(A(P("text", "a"), P("aria", "b")))],
                hasAria: true
            );
            ExpectParsed(
                "div:hover >>> ::-p-text(hi) >>>> ::-p-aria(ok):focus",
                [
                    A(
                        A("div:hover"),
                        ">>>",
                        A(P("text", "hi")),
                        ">>>>",
                        A(P("aria", "ok"), ":focus")
                    ),
                ],
                hasPseudoClasses: true,
                hasAria: true
            );
        }

        [Test, PuppeteerTest(Spec, Arguments, "unquotes matching single and double quotes")]
        public void UnquotesMatchingSingleAndDoubleQuotes()
        {
            (string Input, string Value)[] cases =
            [
                ("::-p-text(\"hello world\")", "hello world"),
                ("::-p-text('hello world')", "hello world"),
                ("::-p-text(\"\")", string.Empty),
                ("::-p-text('')", string.Empty),
            ];
            foreach (var (input, value) in cases)
            {
                ExpectPValue(input, "text", value);
            }
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                Arguments,
                "preserves single-character, mismatched, and whitespace-padded quotes"
            )
        ]
        public void PreservesSingleCharacterMismatchedAndWhitespacePaddedQuotes()
        {
            (string Input, string Value)[] cases =
            [
                ("::-p-text(a)", "a"),
                ("::-p-text(\")", "\""),
                ("::-p-text(')", "'"),
                ("::-p-text(\"hello')", "\"hello'"),
                ("::-p-text('hello\")", "'hello\""),
                ("::-p-text( \"hello\" )", " \"hello\" "),
            ];
            foreach (var (input, value) in cases)
            {
                ExpectPValue(input, "text", value);
            }
        }

        [
            Test,
            PuppeteerTest(Spec, Arguments, "unescapes escaped quotes, backslashes, and parentheses")
        ]
        public void UnescapesEscapedQuotesBackslashesAndParentheses()
        {
            (string Input, string Value)[] cases =
            [
                ("::-p-text(\"say \\\"hi\\\"\")", "say \"hi\""),
                ("::-p-text('it\\'s')", "it's"),
                ("::-p-text(\"a\\\\b\")", "a\\b"),
                ("::-p-text(foo\\(bar\\))", "foo(bar)"),
                ("::-p-text(\\🚀)", "🚀"),
                ("::-p-text(\"a\" and \"b\")", "\"a\" and \"b\""),
                ("::-p-text(\"foo\\\")", "\"foo\""),
            ];
            foreach (var (input, value) in cases)
            {
                ExpectPValue(input, "text", value);
            }
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                Arguments,
                "preserves opposite quotes, balanced parentheses, and unbalanced quoted parentheses"
            )
        ]
        public void PreservesOppositeQuotesBalancedParenthesesAndUnbalancedQuotedParentheses()
        {
            (string Input, string Name, string Value)[] cases =
            [
                ("::-p-text(\"it's\")", "text", "it's"),
                ("::-p-text('say \"hi\"')", "text", "say \"hi\""),
                ("::-p-text(foo(bar))", "text", "foo(bar)"),
                (
                    "::-p-xpath(//div[contains(text(), \"foo\")])",
                    "xpath",
                    "//div[contains(text(), \"foo\")]"
                ),
                ("::-p-text(\"(unbalanced\")", "text", "(unbalanced"),
                ("::-p-text(\"unbalanced)\")", "text", "unbalanced)"),
            ];
            foreach (var (input, name, value) in cases)
            {
                ExpectPValue(input, name, value);
            }
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                Arguments,
                "does not interpret commas, combinators, pseudo-classes, or aria inside arguments"
            )
        ]
        public void DoesNotInterpretCommasCombinatorsPseudoClassesOrAriaInsideArguments()
        {
            (string Input, string Name, string Value)[] cases =
            [
                ("::-p-text(a, b)", "text", "a, b"),
                ("::-p-text(a >>> b)", "text", "a >>> b"),
                ("::-p-text(:hover)", "text", ":hover"),
                ("::-p-text(::-p-aria(Submit))", "text", "::-p-aria(Submit)"),
                ("::-p-xpath(//div/*)", "xpath", "//div/*"),
            ];
            foreach (var (input, name, value) in cases)
            {
                ExpectPValue(input, name, value);
            }
        }

        [Test, PuppeteerTest(Spec, Arguments, "handles unquoted apostrophes across selector lists")]
        public void HandlesUnquotedApostrophesAcrossSelectorLists()
        {
            ExpectParsed(
                "::-p-text(Don't click), ::-p-text(It's fine)",
                [A(A(P("text", "Don't click"))), A(A(P("text", "It's fine")))]
            );
            ExpectParsed(
                "::-p-text(café's), ::-p-text(it's)",
                [A(A(P("text", "café's"))), A(A(P("text", "it's")))]
            );
            ExpectParsed(
                "::-p-text(90's), ::-p-text(80's)",
                [A(A(P("text", "90's"))), A(A(P("text", "80's")))]
            );
            ExpectParsed(
                "::-p-text(🚀's), ::-p-text(🎉's)",
                [A(A(P("text", "🚀's"))), A(A(P("text", "🎉's")))]
            );
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                Arguments,
                "preserves line breaks inside P-pseudo-element arguments (#15982)"
            )
        ]
        public void PreservesLineBreaksInsidePPseudoElementArguments()
        {
            foreach (var sep in new[] { "\n", "\r", "\r\n", "\u2028", "\u2029" })
            {
                var text = $"Order{sep}confirmed";
                ExpectPValue($"::-p-text({text})", "text", text);
                ExpectPValue($"::-p-text(\"{text}\")", "text", text);
                ExpectPValue($"::-p-text('{text}')", "text", text);
                ExpectPValue($"::-p-xpath(//p{sep}[@id=\"a\"])", "xpath", $"//p{sep}[@id=\"a\"]");
                ExpectPValue($"::-p-aria({text})", "aria", text);
                ExpectPValue($"::-p-custom({text})", "custom", text);
            }
        }

        [Test, PuppeteerTest(Spec, SelectorLists, "parses pure CSS selector lists")]
        public void ParsesPureCssSelectorLists()
        {
            ExpectParsed("div, span, p", [A(A("div")), A(A("span")), A(A("p"))], isPureCss: true);
            ExpectParsed(
                "div, span:hover",
                [A(A("div")), A(A("span:hover"))],
                isPureCss: true,
                hasPseudoClasses: true
            );
        }

        [Test, PuppeteerTest(Spec, SelectorLists, "parses mixed CSS and P-selector lists")]
        public void ParsesMixedCssAndPSelectorLists()
        {
            ExpectParsed("div, span >>> p", [A(A("div")), A(A("span"), ">>>", A("p"))]);
            ExpectParsed("div >>> span, p", [A(A("div"), ">>>", A("span")), A(A("p"))]);
            ExpectParsed(
                "a >>> b, c >>>> d, ::-p-text(e), ::-p-aria(f)",
                [
                    A(A("a"), ">>>", A("b")),
                    A(A("c"), ">>>>", A("d")),
                    A(A(P("text", "e"))),
                    A(A(P("aria", "f"))),
                ],
                hasAria: true
            );
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                SelectorLists,
                "handles leading, trailing, standalone, and consecutive commas"
            )
        ]
        public void HandlesLeadingTrailingStandaloneAndConsecutiveCommas()
        {
            ExpectParsed(", div", [A(A()), A(A("div"))], isPureCss: true);
            ExpectParsed("div,", [A(A("div")), A(A())], isPureCss: true);
            ExpectParsed("div,, span", [A(A("div")), A(A()), A(A("span"))], isPureCss: true);
            ExpectParsed(",", [A(A()), A(A())], isPureCss: true);
        }

        [Test, PuppeteerTest(Spec, HasAria, "returns false if no aria query is present")]
        public void ReturnsFalseIfNoAriaQueryIsPresent() =>
            Assert.That(PSelectorParser.ParsePSelectors("div:focus").HasAria, Is.False);

        [Test, PuppeteerTest(Spec, HasAria, "returns true if an aria query is present")]
        public void ReturnsTrueIfAnAriaQueryIsPresent() =>
            Assert.That(
                PSelectorParser.ParsePSelectors("div:focus >>> ::-p-aria(Text)").HasAria,
                Is.True
            );

        [Test, PuppeteerTest(Spec, HasAria, "requires exact lowercase aria name")]
        public void RequiresExactLowercaseAriaName()
        {
            Assert.That(
                PSelectorParser.ParsePSelectors("::-p-aria-custom(Text)").HasAria,
                Is.False
            );
            Assert.That(PSelectorParser.ParsePSelectors("::-p-ARIA(Text)").HasAria, Is.False);
        }

        [Test, PuppeteerTest(Spec, HasAria, "detects aria in any branch of a selector list")]
        public void DetectsAriaInAnyBranchOfASelectorList() =>
            Assert.That(
                PSelectorParser.ParsePSelectors("div, span, ::-p-aria(Submit)").HasAria,
                Is.True
            );

        [Test, PuppeteerTest(Spec, Malformed, "throws on unexpected token sequences")]
        public void ThrowsOnUnexpectedTokenSequences()
        {
            string[] cases =
            [
                "div$span",
                "@media",
                "div..class",
                "div##id",
                "div[unclosed",
                "div::",
                "div:",
            ];
            foreach (var input in cases)
            {
                Assert.That(
                    () => PSelectorParser.ParsePSelectors(input),
                    Throws.TypeOf<PuppeteerException>(),
                    input
                );
            }
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                Malformed,
                "throws on unclosed parentheses or unterminated attribute strings"
            )
        ]
        public void ThrowsOnUnclosedParenthesesOrUnterminatedAttributeStrings()
        {
            string[] cases =
            [
                "::-p-text(unclosed",
                ":is(div",
                ":is(div[unclosed)",
                "div[data-x=\"unclosed]",
                "div[data-x=\"line1\nline2\"]",
                "div/*comment*/span",
                "div/*a*//*b*/span",
            ];
            foreach (var input in cases)
            {
                Assert.That(
                    () => PSelectorParser.ParsePSelectors(input),
                    Throws.TypeOf<PuppeteerException>(),
                    input
                );
            }
        }

        // Not in upstream: JavaScript reads past the end of a string without an error, C# throws.
        [Test]
        public void ParsesASelectorThatEndsWithAComment()
        {
            ExpectParsed("div >>> span/*x*/", [A(A("div"), ">>>", A("span"))]);
            ExpectPureCss("div:hover/*x*/", "div:hover", hasPseudoClasses: true);
            ExpectPureCss("div/*a*//*b*/", "div");
        }

        private static object[] A() => [];

        // The first item is apart, so that C# does not take a single nested array as the whole list.
        private static object[] A(object first, params object[] rest) => [first, .. rest];

        private static object P(string name, string value) => new { name, value };

        private static void ExpectPureCss(
            string input,
            string expected = null,
            bool hasPseudoClasses = false
        ) =>
            ExpectParsed(
                input,
                [A(A(expected ?? input))],
                isPureCss: true,
                hasPseudoClasses: hasPseudoClasses
            );

        private static void ExpectParsed(
            string input,
            object[] expected,
            bool isPureCss = false,
            bool hasPseudoClasses = false,
            bool hasAria = false
        ) =>
            Assert.That(
                PSelectorParser.ParsePSelectors(input),
                Is.EqualTo(
                    (JsonSerializer.Serialize(expected), isPureCss, hasPseudoClasses, hasAria)
                ),
                input
            );

        private static void ExpectPValue(string input, string name, string value) =>
            ExpectParsed(input, [A(A(P(name, value)))], hasAria: name == "aria");
    }
}
