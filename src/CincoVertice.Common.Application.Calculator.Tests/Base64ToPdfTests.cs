using System.Text;
using CincoVertice.Common.Application.Calculator.Models;
using Xunit;

namespace CincoVertice.Common.Application.Calculator.Tests;

public class Base64ToPdfTests
{
    private static readonly byte[] _pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n%%EOF\n");

    private readonly ExpressionCalculator _calculator = new(TimeProvider.System);

    [Theory]
    [InlineData("")]
    [InlineData("data:application/pdf;base64,")]
    public void Base64ToPdf_GivesThePdfToSave_WithNoValue(string prefix)
    {
        // Act
        CalculationResult result =
            _calculator.Calculate($"base64topdf(\"{prefix}{Convert.ToBase64String(_pdf)}\")");

        // Assert: a file is no value to keep as the last answer
        Assert.Equal(_pdf, result.File!.Content);
        Assert.Equal(".pdf", result.File.Extension);
        Assert.Equal("A PDF of 15 bytes", result.Text);
        Assert.Null(result.Value);
    }

    [Theory]
    [InlineData("base64topdf(\"aGVsbG8=\")", "That base64 isn't a PDF's")]
    [InlineData("base64topdf(\"#!\")", "That isn't base64")]
    [InlineData("x = base64topdf(\"JVBERi0=\")", "base64topdf() goes alone on its line")]
    [InlineData("base64topdf()", "Function 'base64topdf' expects 1 argument")]
    public void Base64ToPdf_OfWhatIsntAPdf_OrNotAlone_SaysSo(string expression, string message)
    {
        // Act
        var error = Assert.Throws<ExpressionException>(() => _calculator.Calculate(expression));

        // Assert
        Assert.StartsWith(message, error.Message);
    }
}
