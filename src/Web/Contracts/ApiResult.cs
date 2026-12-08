namespace Web.Contracts;

public sealed record ApiResult(
    bool Ok,
    string? Message = null,
    Dictionary<string, string[]>? Errors = null,
    int? StatusCode = null)
{
    public bool IsNotFound => StatusCode == 404;
}

public sealed record ApiResult<T>(
    bool Ok,
    T? Value = default,
    string? Message = null,
    Dictionary<string, string[]>? Errors = null,
    int? StatusCode = null)
{
    public bool IsNotFound => StatusCode == 404;
}

public sealed record ProblemResponse(
    string? Type, string? Title, int? Status,
    string? Detail, string? Instance,
    Dictionary<string, string[]>? Errors);
