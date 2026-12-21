using AwesomeAssertions;

namespace Soenneker.Json.LowercaseValue.Tests;

public class ConverterTests
{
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
}
