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

public sealed record ValidationProblemResponse(
    string? Title,
    string? Detail,
    int? Status,
    Dictionary<string, string[]>? Errors);
