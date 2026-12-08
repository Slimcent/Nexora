using System.Net.Mime;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Nexora.Models.Enums;
using Nexora.Models.Results;

namespace Nexora.Api.Extensions;

public static class ResultActionResultExtensions
{
    public static IActionResult ToActionResult<T>(this Result<T> result, HttpContext context, string? location = null)
    {
        return result.Status switch
        {
            ResultStatus.Success => new OkObjectResult(WrapSuccess(result.Value)),
            ResultStatus.Created => new CreatedResult(location, WrapSuccess(result.Value)),
            ResultStatus.NoContent => new NoContentResult(),
            ResultStatus.ValidationError => CreateProblem(result, context, StatusCodes.Status400BadRequest),
            ResultStatus.NotFound => CreateProblem(result, context, StatusCodes.Status404NotFound),
            ResultStatus.Conflict => CreateProblem(result, context, StatusCodes.Status409Conflict),
            ResultStatus.Unauthorized => CreateProblem(result, context, StatusCodes.Status401Unauthorized),
            ResultStatus.Forbidden => CreateProblem(result, context, StatusCodes.Status403Forbidden),
            _ => throw new InvalidOperationException($"Unsupported result status: {result.Status}")
        };
    }

    private static object WrapSuccess<T>(T? value)
    {
        Type? type = value?.GetType();
        if (type is { IsGenericType: true } && type.GetGenericTypeDefinition() == typeof(SuccessResponse<>))
        {
            return value!;
        }

        return new SuccessResponse<T> { Data = value };
    }

    private static IActionResult CreateProblem<T>(Result<T> result, HttpContext context, int statusCode)
    {
        ProblemDetailsFactory factory = context.RequestServices.GetRequiredService<ProblemDetailsFactory>();
        ProblemDetails problem;
        if (result.Errors is { Count: > 0 } errors)
        {
            ModelStateDictionary modelState = new() { MaxAllowedErrors = int.MaxValue };
            foreach ((string field, string[] messages) in errors)
            {
                foreach (string message in messages)
                {
                    modelState.AddModelError(field, message);
                }
            }

            problem = factory.CreateValidationProblemDetails(context, modelState, statusCode, detail: result.Error);
        }
        else
        {
            problem = factory.CreateProblemDetails(context, statusCode, detail: result.Error);
        }

        return new JsonResult(problem) { StatusCode = statusCode, ContentType = MediaTypeNames.Application.ProblemJson };
    }
}