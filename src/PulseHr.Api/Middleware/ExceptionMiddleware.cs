using System.Text.Json;
using Microsoft.Extensions.Localization;
using PulseHr.Api.Resources;

namespace PulseHr.Api.Middleware;

public class ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger,
    IStringLocalizerFactory localizerFactory)
{
    private readonly IStringLocalizer _loc = localizerFactory.Create(typeof(SharedResources));

    public async Task InvokeAsync(HttpContext ctx)
    {
        try
        {
            await next(ctx);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception: {Message}", ex.Message);
            ctx.Response.StatusCode = StatusCodes.Status500InternalServerError;
            ctx.Response.ContentType = "application/json";
            var body = JsonSerializer.Serialize(new { error = _loc["UnexpectedError"].Value });
            await ctx.Response.WriteAsync(body);
        }
    }
}
