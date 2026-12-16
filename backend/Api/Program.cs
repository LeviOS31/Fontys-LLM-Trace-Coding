using Api.Endpoints.AssessmentCriteria;
using Api.Endpoints.AxialCode;
using Api.Endpoints.JudgeTemplates;
using Api.Endpoints.Projects;
using Api.Endpoints.ProjectVersions;
using Api.Endpoints.Settings;
using Api.Endpoints.Statistics;
using Api.Endpoints.Traces;
using Api.Endpoints.RawLLMOutput;
using AxialCodes.Extensions;
using JudgeTemplates.Extensions;
using System.IO.Compression;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.ResponseCompression;
using Projects.Extensions;
using RawLLMOutputs.Extensions;
using Serilog;
using Settings.Extensions;
using Shared.Extensions;
using Statistics.Extensions;
using Traces.Extensions;
using Api.Endpoints.Judge;
using Judge.Extensions;

var builder = WebApplication.CreateBuilder(args);

// Configure max file size to 500MB
const long maxFileSize = 500 * 1024 * 1024;
builder.WebHost.ConfigureKestrel(serverOptions =>
{
    serverOptions.Limits.MaxRequestBodySize = maxFileSize;
});
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = maxFileSize;
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddMediator(options => options.ServiceLifetime = ServiceLifetime.Scoped);
builder.Services.AddSharedModule(builder.Configuration);
builder.Services.AddProjectsModule(builder.Configuration);
builder.Services.AddTracesModule(builder.Configuration);
builder.Services.AddStatisticsModule(builder.Configuration);
builder.Services.AddAxialCodesModule(builder.Configuration);
builder.Services.AddSettingsModule(builder.Configuration);
builder.Services.AddJudgeTemplatesModule(builder.Configuration);
builder.Services.AddRawLLMOutputModule(builder.Configuration);
builder.Services.AddJudgeModule(builder.Configuration);

// Cors
var origins = builder.Configuration["Cors:AllowedOrigins"]?.Split(',');

builder.Services.AddCors(options =>
{
    options.AddPolicy(
        "Default",
        policy =>
        {
            policy.WithOrigins(origins!).AllowAnyHeader().AllowAnyMethod();
        }
    );
});

// Response compression: trace JSON (spans, attributes, messages) is large and very repetitive, so it
// shrinks a lot. Fastest level: the time saved on the network is much larger than the time spent compressing.
builder.Services.AddResponseCompression(options =>
{
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
});
builder.Services.Configure<BrotliCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);

// Logging
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration) // optional but recommended
    .WriteTo.Console()
    .CreateLogger();

builder.Host.UseSerilog();

var app = builder.Build();

app.UseResponseCompression();

app.UseSwagger();
app.UseSwaggerUI();

// Cors
app.UseCors("Default");

// Endpoints
app.MapAssessmentCriteriaEndpoints();
app.MapProjectsEndpoints();
app.MapProjectVersionsEndpoints();
app.MapSettingsEndpoints();
app.MapTracesEndpoint();
app.MapStatisticsEndpoint();
app.MapAxialCodeEndpoint();
app.MapJudgeTemplatesEndpoint();
app.MapRawLLMDataEndpoints();
app.MapJudgeEndpoint();

await app.RunAsync();
