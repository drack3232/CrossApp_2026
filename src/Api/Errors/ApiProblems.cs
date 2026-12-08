using Microsoft.AspNetCore.Http.HttpResults;

namespace Api.Errors;

public static class ApiProblems
{
    public static ProblemHttpResult OrderNotFound(string id) =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Замовлення не знайдено",
            detail: $"Замовлення з id '{id}' не існує.");
}
