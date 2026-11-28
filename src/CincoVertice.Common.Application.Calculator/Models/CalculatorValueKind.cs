namespace CincoVertice.Common.Application.Calculator.Models;

/// <summary>
///     What a <see cref="CalculatorValue"/> is.
/// </summary>
public enum CalculatorValueKind
{
    Number,
    Date,

    /// <summary>
    ///     A length of time, such as 30 days, 2 weeks, 3 months or 2 h 30 min, added to or taken from a date or a time.
    /// </summary>
    Duration,

    /// <summary>A text a function gives, such as ipconfig()'s; it can be kept, but not calculated with.</summary>
    Text,

    /// <summary>A time of day, such as 17:30 or now; moved past midnight, it says by how many days.</summary>
    Time,
}
