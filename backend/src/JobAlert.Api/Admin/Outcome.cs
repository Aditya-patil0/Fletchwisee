using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace JobAlert.Api.Admin;

/// <summary>The result of an admin operation: a value, or a status code with a message for the admin.</summary>
public sealed record Outcome<T>(T? Value, int Status, string? Title, string? Code = null)
{
    public static Outcome<T> Ok(T value) => new(value, StatusCodes.Status200OK, null);

    public static Outcome<T> Fail(int status, string title) => new(default, status, title);

    /// <summary>A failure the app must tell apart from others, sent as the "code" of the problem, for example <c>otp_required</c>.</summary>
    public static Outcome<T> Fail(int status, string title, string code) => new(default, status, title, code);
}

public static class OutcomeExtensions
{
    public static ActionResult<T> ToResult<T>(this ControllerBase controller, Outcome<T> outcome)
    {
        if (outcome.Title is null) return controller.Ok(outcome.Value);
        if (outcome.Code is null) return controller.Problem(statusCode: outcome.Status, title: outcome.Title);
        var problem = controller.ProblemDetailsFactory.CreateProblemDetails(controller.HttpContext, outcome.Status, outcome.Title);
        problem.Extensions["code"] = outcome.Code;
        return new ObjectResult(problem) { StatusCode = outcome.Status };
    }

    /// <summary>True when the database refused a row because of a unique index, for example two admins adding the same slug at once.</summary>
    public static bool IsUniqueViolation(this Exception exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
