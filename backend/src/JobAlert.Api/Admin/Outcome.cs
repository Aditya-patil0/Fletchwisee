using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace JobAlert.Api.Admin;

/// <summary>The result of an admin operation: a value, or a status code with a message for the admin.</summary>
public sealed record Outcome<T>(T? Value, int Status, string? Title)
{
    public static Outcome<T> Ok(T value) => new(value, StatusCodes.Status200OK, null);

    public static Outcome<T> Fail(int status, string title) => new(default, status, title);
}

public static class OutcomeExtensions
{
    public static ActionResult<T> ToResult<T>(this ControllerBase controller, Outcome<T> outcome) =>
        outcome.Title is null
            ? controller.Ok(outcome.Value)
            : controller.Problem(statusCode: outcome.Status, title: outcome.Title);

    /// <summary>True when the database refused a row because of a unique index, for example two admins adding the same slug at once.</summary>
    public static bool IsUniqueViolation(this Exception exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
