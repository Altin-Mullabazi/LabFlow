using System.Text.Json;
using LabFlow.Api.Middleware;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LabFlow.Tests.Api.Middleware;

public class HttpExceptionHandlerTests
{
    public static TheoryData<Exception, int> Mapped => new()
    {
        { new NotFoundException("Report 5 was not found."), 404 },
        { new ForbiddenException("Not your report."), 403 },
        { new ConflictException("Duplicate personal number."), 409 },
        { new ConcurrencyException("Changed by someone else."), 409 },
        { new ValidationException("Phone number is required."), 400 },
        { new DomainException("A cancelled request cannot be changed."), 422 }
    };

    [Theory]
    [MemberData(nameof(Mapped))]
    public async Task Known_exceptions_become_their_status_code_with_a_problem_details_body(Exception exception, int status)
    {
        var context = NewContext();

        var handled = await NewHandler(context).TryHandleAsync(context, exception, CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(status, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType);
        using var body = JsonDocument.Parse(ReadBody(context));
        Assert.Equal(status, body.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(exception.Message, body.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Other_exceptions_are_left_to_the_default_handler()
    {
        var context = NewContext();

        var handled = await NewHandler(context).TryHandleAsync(
            context, new InvalidOperationException("internal detail"), CancellationToken.None);

        Assert.False(handled);
        Assert.Equal(0, context.Response.Body.Length);
    }

    private static HttpExceptionHandler NewHandler(HttpContext context) =>
        new(context.RequestServices.GetRequiredService<IProblemDetailsService>());

    private static DefaultHttpContext NewContext()
    {
        var services = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Headers.Accept = "application/json";
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static string ReadBody(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return new StreamReader(context.Response.Body).ReadToEnd();
    }
}
