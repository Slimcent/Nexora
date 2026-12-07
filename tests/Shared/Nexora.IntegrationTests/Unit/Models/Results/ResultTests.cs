using Nexora.Models.Enums;
using Nexora.Models.Results;
using Xunit;

namespace Nexora.IntegrationTests.Unit.Models.Results;

public class ResultTests
{
    [Theory]
    [InlineData(ResultStatus.Success)]
    [InlineData(ResultStatus.Created)]
    [InlineData(ResultStatus.NoContent)]
    public void SuccessfulResultsRetainTheirStatusAndValue(ResultStatus status)
    {
        Result<string> result = status switch
        {
            ResultStatus.Success => Result<string>.Success("value"),
            ResultStatus.Created => Result<string>.Created("value"),
            _ => Result<string>.NoContent()
        };

        Assert.Equal(status, result.Status);
        Assert.True(result.IsSuccess);
        Assert.Equal(status == ResultStatus.NoContent ? null : "value", result.Value);
        Assert.Null(result.Error);
        Assert.Throws<InvalidOperationException>(() => Result<int>.FromFailure(result));
    }

    [Theory]
    [InlineData(ResultStatus.ValidationError)]
    [InlineData(ResultStatus.NotFound)]
    [InlineData(ResultStatus.Conflict)]
    [InlineData(ResultStatus.Unauthorized)]
    [InlineData(ResultStatus.Forbidden)]
    public void FromFailurePreservesTheStatusAndErrorsAcrossTypes(ResultStatus status)
    {
        const string message = "Request rejected";
        Dictionary<string, string[]> errors = new() { ["name"] = ["Name is required."] };
        Result<int> result = status switch
        {
            ResultStatus.ValidationError => Result<int>.ValidationError(message, errors),
            ResultStatus.NotFound => Result<int>.NotFound(message),
            ResultStatus.Conflict => Result<int>.Conflict(message),
            ResultStatus.Unauthorized => Result<int>.Unauthorized(message),
            _ => Result<int>.Forbidden(message)
        };

        Result<string> propagated = Result<string>.FromFailure(result);

        Assert.False(result.IsSuccess);
        Assert.False(propagated.IsSuccess);
        Assert.Equal(status, propagated.Status);
        Assert.Null(propagated.Value);
        Assert.Equal(message, propagated.Error);
        Assert.Same(status == ResultStatus.ValidationError ? errors : null, propagated.Errors);
    }
}
