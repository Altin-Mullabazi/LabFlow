using LabFlow.Api.Composition;
using LabFlow.Api.Middleware;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<HttpExceptionHandler>();
builder.Services.AddPortalRateLimiting(builder.Configuration);

// Composition root: këtu lidhen portat e Application me implementimet e Infrastructure (DIP / Separated Interface).
builder.Services.AddLabFlow(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();
app.UseHttpsRedirection();
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Run();
