using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Shared.Application.Infrastructures.Authorization;
using Xunit;

namespace Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;

public class AuthorizationRequestReaderTests
{
    private static readonly IReadOnlyDictionary<string, bool> Properties = new Dictionary<string, bool>
    {
        ["UserId"] = true,
        ["OrganisationId"] = false
    };

    [Fact]
    public void QueryReadsRequiredAndOptionalFieldsCaseInsensitively()
    {
        QueryCollection query = new(new Dictionary<string, StringValues>
        {
            ["REQUEST.userid"] = "subject",
            ["request.ORGANISATIONid"] = "organisation",
            ["request.other"] = "ignored"
        });

        Assert.True(AuthorizationRequestReader.TryReadQueryProperties(query, Properties, out Dictionary<string, string?> values));
        Assert.Equal("subject", values["UserId"]);
        Assert.Equal("organisation", values["OrganisationId"]);

        query = new QueryCollection(new Dictionary<string, StringValues> { ["userId"] = "subject" });
        Assert.True(AuthorizationRequestReader.TryReadQueryProperties(query, Properties, out values));
        Assert.Null(values["OrganisationId"]);
    }

    [Theory]
    [InlineData("?organisationId=a")]
    [InlineData("?userId=%20")]
    [InlineData("?userId=a&userId=b")]
    [InlineData("?userId=a&USERID=a")]
    [InlineData("?request.userId=a&organisationId=b")]
    [InlineData("?userId=a&organisationId=b&OrganisationId=c")]
    public void QueryRejectsMissingRepeatedOrMixedScopeFields(string rawQuery)
    {
        DefaultHttpContext context = new();
        context.Request.QueryString = new QueryString(rawQuery);

        Assert.False(AuthorizationRequestReader.TryReadQueryProperties(context.Request.Query, Properties, out _));
    }

    [Theory]
    [InlineData("""{"USERid":"subject"}""")]
    [InlineData("""{"USERid":"subject","OrganisationId":null}""")]
    public void JsonAcceptsAbsentAndExplicitlyNullOptionalFields(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        Assert.True(AuthorizationRequestReader.TryReadJsonProperties(document.RootElement, Properties, out Dictionary<string, string?> values));
        Assert.Equal("subject", values["UserId"]);
        Assert.Null(values["OrganisationId"]);
    }

    [Theory]
    [InlineData("""{"OrganisationId":"a"}""")]
    [InlineData("""{"UserId":null}""")]
    [InlineData("""{"UserId":42}""")]
    [InlineData("""{"UserId":[]}""")]
    [InlineData("""{"UserId":"subject","OrganisationId":false}""")]
    [InlineData("""{"UserId":"subject","OrganisationId":{}}""")]
    [InlineData("""{"UserId":"subject","USERID":"other"}""")]
    [InlineData("""{"UserId":"subject","OrganisationId":null,"organisationID":"other"}""")]
    [InlineData("""[]""")]
    public void JsonRejectsInvalidScopeFields(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        Assert.False(AuthorizationRequestReader.TryReadJsonProperties(document.RootElement, Properties, out _));
    }

    [Theory]
    [InlineData("""{"userId":"subject"}""", true)]
    [InlineData("""{"userId":""", false)]
    [InlineData("""{"userId":"subject","extra":[[[[[[[[[]]]]]]]]]}""", false)]
    public async Task BodyIsRewoundAfterSuccessfulAndFailedReads(string json, bool valid)
    {
        DefaultHttpContext context = new();
        context.Request.ContentType = "application/json; charset=utf-8";
        using MemoryStream stream = new(Encoding.UTF8.GetBytes(json));
        context.Request.Body = stream;

        Dictionary<string, string?>? values = await AuthorizationRequestReader.ReadJsonBodyAsync(context.Request, Properties, CancellationToken.None);

        Assert.Equal(valid, values is not null);
        Assert.Equal(0, context.Request.Body.Position);
        using StreamReader reader = new(context.Request.Body);
        Assert.Equal(json, await reader.ReadToEndAsync());
    }

    [Theory]
    [InlineData(true, true, false)]
    [InlineData(true, false, false)]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    public async Task RejectsOversizedBodiesEvenWithoutContentLength(bool seekable, bool contentLengthKnown, bool previouslyBuffered)
    {
        byte[] bytes = Encoding.UTF8.GetBytes("""{"userId":"subject"}""" + new string(' ', 16 * 1024));
        DefaultHttpContext context = new();
        context.Request.ContentType = "application/json";
        using MemoryStream stream = seekable ? new MemoryStream(bytes) : new NonSeekableBody(bytes);
        context.Request.Body = stream;
        context.Request.ContentLength = contentLengthKnown ? bytes.Length : null;
        if (previouslyBuffered)
        {
            context.Request.EnableBuffering();
        }

        Assert.Null(await AuthorizationRequestReader.ReadJsonBodyAsync(context.Request, Properties, CancellationToken.None));
        Assert.Equal(0, context.Request.Body.Position);
        await context.Request.Body.DisposeAsync();
    }

    private sealed class NonSeekableBody : MemoryStream
    {
        public NonSeekableBody(byte[] bytes) : base(bytes) { }

        public override bool CanSeek => false;
    }
}