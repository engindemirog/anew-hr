namespace AnewHr.Persistence.Services;

/// <summary>
/// A database identity is missing, misnamed or holds more than it may (spec 0012, ADR-0003). Its message is
/// written by this code only: it names settings, roles and causes, never a connection string or a password,
/// so it may be logged as it is.
/// </summary>
public sealed class DatabaseIdentityException(string message) : InvalidOperationException(message);
