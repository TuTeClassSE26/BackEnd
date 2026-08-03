using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Infrastructure.ExternalServices.Ai;
using TuteClass.Infrastructure.Services;

namespace TuteClass.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<AiServiceOptions>(configuration.GetSection(AiServiceOptions.SectionName));

        services.AddHttpClient<IAiService, AiServiceClient>((sp, client) =>
        {
            var options = configuration.GetSection(AiServiceOptions.SectionName).Get<AiServiceOptions>()
                          ?? new AiServiceOptions();

            if (!string.IsNullOrWhiteSpace(options.BaseUrl))
            {
                client.BaseAddress = new Uri(options.BaseUrl);
            }

            client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
        });

        services.AddSingleton<IDateTime, SystemDateTime>();
        services.AddScoped<ICurrentUser, CurrentUserStub>();
        services.AddScoped<IFileStorage, FileStorageStub>();

        return services;
    }
}
