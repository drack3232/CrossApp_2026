using System.Text.Json;
using Api.Endpoints;
using Api.Errors;
using FluentValidation;
using Infrastructure;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);

builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context =>
        context.ProblemDetails.Instance ??= context.HttpContext.Request.Path);
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

builder.Services.AddValidatorsFromAssemblyContaining<Program>();

const string WebCorsPolicy = "web";
var webOrigin = builder.Configuration["Cors:WebOrigin"] ?? "http://localhost:5090";
builder.Services.AddCors(options => options.AddPolicy(WebCorsPolicy, policy => policy
    .WithOrigins(webOrigin)
    .AllowAnyHeader()
    .AllowAnyMethod()));

builder.Services.AddInfrastructure(
    builder.Configuration.GetConnectionString("AppDb") ?? "Data Source=data/app.db",
    builder.Environment.ContentRootPath);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.Services.InitializeDatabase(seed: true);
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors(WebCorsPolicy);

app.MapGet("/health", () => TypedResults.Ok(new { status = "ok" }));
app.MapOrders();

app.Run();

public partial class Program { }
