using FluentValidation;
using Mediator;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shared.Builders;
using Shared.Interfaces;
using Shared.Llm;
using Shared.Middleware;

namespace Shared.Extensions;

public static class ApplicationExtensions
{
    private static readonly TimeSpan OllamaHttpTimeoutMargin = TimeSpan.FromSeconds(30);

    public static IServiceCollection AddSharedModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatorsFromAssemblies(AppDomain.CurrentDomain.GetAssemblies());
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(FeatureRequestValidatorBehavior<,>));

        services.AddScoped<IChatClientBuilder, ChatClientBuilder>();

        // Ollama: one shared request limit, plus defaults (context window, thinking) added to every request
        var ollamaSettings = OllamaSettings.FromConfiguration(configuration);
        services.AddSingleton(ollamaSettings);
        services.AddSingleton<OllamaRequestLimiter>();
        services.AddTransient<OllamaRequestDefaultsHandler>();

        // http clients
        services
            .AddHttpClient(
                "ollama",
                // OllamaGuardedChatClient enforces the real timeout; this is a backstop for calls made outside it.
                client => client.Timeout = ollamaSettings.Timeout + OllamaHttpTimeoutMargin
            )
            .AddHttpMessageHandler<OllamaRequestDefaultsHandler>();

        return services;
    }
}
