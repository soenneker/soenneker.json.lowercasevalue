using AwesomeAssertions;
using Soenneker.Extensions.String;
using System.Text.Json;

namespace Soenneker.Json.LowercaseValue.Tests;

public class ConverterTests
{
    [Test]
    public void Mixed_unicode_matches_invariant_fast_casing_on_read_and_write()
    {
        string prefix = new string('A', 1024);
        foreach (string input in new[] { "A\U00010400É", "É\U00010400A", "ǅⅢA", "é" + prefix, prefix + "ΩÉ", "É" + prefix })
        {
            string expected = input.ToLowerInvariantFast();
            TestClass? result = JsonSerializer.Deserialize<TestClass>("{\"Test\":" + JsonSerializer.Serialize(input) + "}");
            result!.Test.Should().Be(expected);

            using JsonDocument json = JsonDocument.Parse(JsonSerializer.Serialize(new TestClass { Test = input }));
            json.RootElement.GetProperty("Test").GetString().Should().Be(expected);
        }
    }

    [Test]
    public void Should_convert_with_systemtextjson()
    {
        var testClass = new TestClass { Test = "BLAH", Test1 = "BLAR", TestBool = true };

        string result = System.Text.Json.JsonSerializer.Serialize(testClass);
        result.Should().NotBeNull();
        result.Should().Contain("true");
        result.Should().Contain("BLAR");
        result.Should().Contain("blah");
    }

    [Test]
    public void Should_lowercase_during_deserialization()
    {
        TestClass? result = System.Text.Json.JsonSerializer.Deserialize<TestClass>(
            """{"Test":"MiXeD","Test1":"UNCHANGED","TestBool":false}""");

        result.Should().NotBeNull();
        result!.Test.Should().Be("mixed");
        result.Test1.Should().Be("UNCHANGED");
    }

    [Test]
    public void LongAsciiValuesAreLowercasedOnReadAndWrite()
    {
        string upper = new string('A', 1025);
        string lower = new string('a', 1025);
        string json = System.Text.Json.JsonSerializer.Serialize(new TestClass { Test = upper });
        json.Should().Contain(lower);

        var result = System.Text.Json.JsonSerializer.Deserialize<TestClass>("{\"Test\":\"" + upper + "\"}");
        result!.Test.Should().Be(lower);
    }

    [Test]
    public void Should_lowercase_escaped_and_long_values()
    {
        string suffix = new string('A', 1024);
        var result = System.Text.Json.JsonSerializer.Deserialize<TestClass>(
            "{\"Test\":\"Mi\\u0058eD\\n" + suffix + "\"}");

        result!.Test.Should().Be("mixed\n" + new string('a', 1024));
    }

    [Test]
    public void Should_preserve_unicode_casing_for_escaped_values()
    {
        var result = System.Text.Json.JsonSerializer.Deserialize<TestClass>("""{"Test":"\u00C9COLE"}""");

        result!.Test.Should().Be("\u00E9cole");
    }
}
