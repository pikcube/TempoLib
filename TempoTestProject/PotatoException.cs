namespace TempoTestProject;

/// <summary>
/// Allows the user to throw potatoes.
/// </summary>
/// <param name="message">The message that describes the potato.</param>
public class PotatoException(string message) : Exception(message);