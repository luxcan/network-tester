namespace NetworkTester.Domain.Validation;

/// <summary>One message shown under one field; <see cref="Field"/> is the validator's field name.</summary>
public sealed record ValidationMessage(string Field, string Text);
