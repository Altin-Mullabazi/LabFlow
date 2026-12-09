using LabFlow.Api.Composition;
using LabFlow.Api.Middleware;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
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

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
