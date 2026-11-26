using CincoVertice.Common.Application.Calculator.Models;
using Xunit;

namespace CincoVertice.Common.Application.Calculator.Tests;

public class EncodingTests
{
    private readonly ExpressionCalculator _calculator = new(TimeProvider.System);

    [Theory]
    [InlineData("md5(\"abc\")", "900150983cd24fb0d6963f7d28e17f72")]
    [InlineData("MD5(\"\")", "d41d8cd98f00b204e9800998ecf8427e")]
    [InlineData("sha1(\"abc\")", "a9993e364706816aba3e25717850c26c9cd0d89d")]
    [InlineData("sha256(\"abc\")", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
    [InlineData("base64(\"hello\")", "aGVsbG8=")]
    [InlineData("base64(\"ñ\")", "w7E=")]
    [InlineData("base64decode(\"aGVsbG8=\")", "hello")]
    [InlineData("base64decode(\" aGVs\nbG8 \")", "hello")]
    [InlineData("base64decode(\"Pz8-\")", "??>")]
    [InlineData("hex(255)", "0xFF")]
    [InlineData("hex(0)", "0x0")]
    [InlineData("hex(-26)", "-0x1A")]
    [InlineData("bin(5)", "0b101")]
    [InlineData("hex(\"FF\")", "255")]
    [InlineData("hex(\"0x1a\")", "26")]
    [InlineData("bin(\"0b101\")", "5")]
    [InlineData("hex(\"ff\") + 1", "256")]
    public void Functions_GiveTheirText(string expression, string expected)
    {
        // Act / Assert
        Assert.Equal(expected, _calculator.Calculate(expression).Text);
    }

    [Fact]
    public void AHash_IsAText_AndTakesANameKeepingOne()
    {
        // Arrange
        var names = new Dictionary<string, CalculatorValue> { ["word"] = CalculatorValue.FromText("abc") };

        // Act
        CalculationResult result = _calculator.Calculate("md5(word)", names);

        // Assert
        Assert.Equal("900150983cd24fb0d6963f7d28e17f72", result.Text);
        Assert.Equal(CalculatorValueKind.Text, result.Value!.Kind);
    }

    [Theory]
    [InlineData("md5(1)", "Expected a text, in quotes")]
    [InlineData("md5()", "Function 'md5' expects 1 argument")]
    [InlineData("hex(1.5)", "hex() needs a whole number")]
    [InlineData("hex(\"FG\")", "'FG' isn't a hexadecimal number")]
    [InlineData("bin(\"102\")", "'102' isn't a binary number")]
    [InlineData("base64decode(\"#!\")", "That isn't base64")]
    [InlineData("base64decode(\"//79\")", "That base64 isn't text")]
    [InlineData("hex(255) + 1", "Can't add a text and a number")]
    public void Functions_GivenWhatTheyCantUse_SaySo(string expression, string message)
    {
        // Act
        var error = Assert.Throws<ExpressionException>(() => _calculator.Calculate(expression));

        // Assert
        Assert.StartsWith(message, error.Message);
    }
}
