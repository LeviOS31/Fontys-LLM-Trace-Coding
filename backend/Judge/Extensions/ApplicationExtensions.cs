using Judge.Data;
using Judge.Features.JudgeTracesForAxialCode;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Judge.Extensions;

public static class ApplicationExtensions
{
    public static IServiceCollection AddJudgeModule(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        services.AddDbContext<JudgeDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("Default"))
        );

        // How many runs per item, and how their consistency and reasoning entropy are measured
        services.AddSingleton(JudgeMetricsSettings.FromConfiguration(configuration));

        return services;
    }
}