using Nexora.Models.Enums;

namespace Nexora.Models.Results;

public sealed class Result<T>
{
    private Result(ResultStatus status, T? value, string? error, IReadOnlyDictionary<string, string[]>? errors = null)
    {
        Status = status;
        Value = value;
        Error = error;
        Errors = errors;
    }

    public ResultStatus Status { get; }
    public T? Value { get; }
    public string? Error { get; }
    public IReadOnlyDictionary<string, string[]>? Errors { get; }

    public bool IsSuccess => Status is ResultStatus.Success or ResultStatus.Created or ResultStatus.NoContent;

    public static Result<T> Success(T value) => new(ResultStatus.Success, value, null);

    public static Result<T> Created(T value) => new(ResultStatus.Created, value, null);

    public static Result<T> NoContent() => new(ResultStatus.NoContent, default, null);

    public static Result<T> ValidationError(string error, IReadOnlyDictionary<string, string[]>? errors = null) =>
        new(ResultStatus.ValidationError, default, error, errors);

    public static Result<T> NotFound(string error) => new(ResultStatus.NotFound, default, error);

    public static Result<T> Conflict(string error) => new(ResultStatus.Conflict, default, error);

    public static Result<T> Unauthorized(string error) => new(ResultStatus.Unauthorized, default, error);

    public static Result<T> Forbidden(string error) => new(ResultStatus.Forbidden, default, error);

    public static Result<T> FromFailure<TFailure>(Result<TFailure> result)
    {
        if (result.IsSuccess)
        {
            throw new InvalidOperationException("A successful result cannot be converted to a failure result.");
        }

        return new Result<T>(result.Status, default, result.Error, result.Errors);
    }
}