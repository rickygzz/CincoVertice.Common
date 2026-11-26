namespace CincoVertice.Common.Application.Calculator.Models;

/// <summary>A file a line gives, such as base64topdf()'s PDF, for the caller to save where the user chooses.</summary>
/// <param name="Content">The file's bytes.</param>
/// <param name="Kind">What it is, for the user: PDF.</param>
/// <param name="Extension">Its file name's: .pdf.</param>
public sealed record CalculatedFileModel(byte[] Content, string Kind, string Extension);
