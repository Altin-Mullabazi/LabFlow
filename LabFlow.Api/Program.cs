using LabFlow.Api.Composition;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

// Composition root: këtu lidhen portat e Application me implementimet e Infrastructure (DIP / Separated Interface).
builder.Services.AddLabFlow(builder.Configuration);

var app = builder.Build();

app.UseHttpsRedirection();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Run();
