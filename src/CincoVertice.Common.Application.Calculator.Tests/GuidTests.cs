using CincoVertice.Common.Application.Calculator.Models;
using Xunit;

namespace CincoVertice.Common.Application.Calculator.Tests;

public class GuidTests
{
    private readonly ExpressionCalculator _calculator = new(TimeProvider.System);

    [Fact]
    public void Guid_IsANewGuid_LowercaseWithHyphens_AsAText()
    {
        // Act
        CalculationResult result = _calculator.Calculate("GUID()");

        // Assert: any letter case, and a text that can be kept
        Assert.Matches("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$", result.Text);
        Assert.True(System.Guid.TryParse(result.Text, out _));
        Assert.Equal(CalculatorValue.FromText(result.Text), result.Value);
    }

    [Fact]
    public void Guid_IsAnotherOne_EachTime()
    {
        // Act
        string first = _calculator.Calculate("guid()").Text;
        string second = _calculator.Calculate("guid()").Text;

        // Assert
        Assert.NotEqual(first, second);
    }

    [Theory]
    [InlineData("guid(1)", "Function 'guid' expects no arguments")]
    [InlineData("guid() + 1", "Can't add a text and a number")]
    [InlineData("guid = 2", "'guid' is a function, so it can't be given a value")]
    public void Guid_IsAText_ThatCantBeCalculatedWith(string expression, string message)
    {
        // Act
        var error = Assert.Throws<ExpressionException>(() => _calculator.Calculate(expression));

        // Assert
        Assert.StartsWith(message, error.Message);
    }

    [Fact]
    public void Guid_KeptInAName_IsTheSameOne()
    {
        // Arrange
        CalculationResult kept = _calculator.Calculate("id = guid()");

        // Act
        var names = new Dictionary<string, CalculatorValue> { ["id"] = kept.Value! };
        CalculationResult result = _calculator.Calculate("id", names);

        // Assert
        Assert.Equal(kept.Text, result.Text);
    }
}
