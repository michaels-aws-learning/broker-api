using AlpacaLambda.Alpaca;
using AlpacaLambda.Auth0;
using Mallient.Common.Errors;

namespace AlpacaLambda;

public class Startup
{
    public Startup(IConfiguration configuration)
    {
        Configuration = configuration;
    }

    public IConfiguration Configuration { get; }

    // This method gets called by the runtime. Use this method to add services to the container
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddControllers();
        // Every error response (ours, framework 404s/validation, unhandled exceptions) uses one problem-details shape.
        services.AddProblemDetails(options => options.CustomizeProblemDetails = ApiProblem.Customize);
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddAlpacaBroker(Configuration);
        services.AddAuth0Management(Configuration);

        // CORS for the real (proxied) responses. API Gateway only answers the OPTIONS preflight;
        // every other response comes from here, so the browser needs the headers on these too.
        // CORS_ORIGINS is a comma-separated list set by the CDK stack (e.g. "https://app.wsmonday.com").
        var corsOrigins = (Configuration["CORS_ORIGINS"] ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        services.AddCors(options => options.AddDefaultPolicy(policy => policy
            .WithOrigins(corsOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()));
    }

    // This method gets called by the runtime. Use this method to configure the HTTP request pipeline
    public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
    {
        // Log unhandled exceptions and return a problem response instead of an HTML/empty error page.
        // (In Development the exception text is included in "detail".)
        app.UseExceptionHandler();
        // Give body-less error statuses (unknown route -> 404, wrong verb -> 405) a problem body too.
        app.UseStatusCodePages();

        if (env.IsDevelopment())
        {
            // API docs: Swagger UI at /swagger over docs/broker-api.openapi.json (Development only).
            app.Map("/swagger/broker-api.openapi.json", docs => docs.Run(context =>
            {
                context.Response.ContentType = "application/json";
                return context.Response.SendFileAsync(
                    Path.Combine(AppContext.BaseDirectory, "openapi", "broker-api.openapi.json"));
            }));
            app.UseSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/swagger/broker-api.openapi.json", "Broker API");
                options.DocumentTitle = "Broker API";
                options.DocExpansion(Swashbuckle.AspNetCore.SwaggerUI.DocExpansion.None);
                options.EnableTryItOutByDefault();
            });
        }

        app.UseHttpsRedirection();

        app.UseRouting();

        app.UseCors();

        app.UseAuthorization();

        app.UseEndpoints(endpoints =>
        {
            endpoints.MapControllers();
            endpoints.MapGet("/", async context =>
            {
                await context.Response.WriteAsync("Welcome to running ASP.NET Core on AWS Lambda");
            });
        });
    }
}