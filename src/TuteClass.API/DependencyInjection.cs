using System.Text.Json.Serialization;
using Microsoft.OpenApi.Models;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TuteClass.API.Configuration;
using TuteClass.API.Hubs;
using TuteClass.API.Realtime;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Communication;
using TuteClass.Application.Services.Communication.Validators;

namespace TuteClass.API;

public static class DependencyInjection
{
    public static IServiceCollection AddApiServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddControllers(options =>
            {
                options.ModelBinderProviders.Insert(0, new UtcDateTimeModelBinderProvider());
            })
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
                options.JsonSerializerOptions.Converters.Add(new UtcDateTimeJsonConverter());
            });
        services.AddAuthorization();

        var configuredMaxMb = configuration.GetValue<int?>($"{ExamImportOptions.SectionName}:MaxFileSizeMb") ?? 50;
        if (int.TryParse(configuration["EXAM_IMPORT_MAX_FILE_SIZE_MB"], out var environmentMaxMb) && environmentMaxMb > 0)
        {
            configuredMaxMb = environmentMaxMb;
        }

        var multipartLimitBytes = Math.Max(
            checked((long)(configuredMaxMb + 1) * 1024 * 1024),
            ChatAttachmentRules.MaxMultipartBytes);
        services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = multipartLimitBytes);
        services.Configure<KestrelServerOptions>(options => options.Limits.MaxRequestBodySize = multipartLimitBytes);

        var frontendOrigin = configuration["AuthLinks:FrontendBaseUrl"] ?? "http://localhost:8081";
        var corsOrigins = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            frontendOrigin.TrimEnd('/'),
            "http://localhost:3000",
            "http://localhost:8081"
        };
        services.AddCors(options =>
        {
            options.AddDefaultPolicy(policy =>
                policy.WithOrigins(corsOrigins.ToArray())
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials());
        });

        services.AddSingleton<IUserIdProvider, NameIdentifierUserIdProvider>();
        services.AddSignalR(options =>
        {
            options.KeepAliveInterval = TimeSpan.FromSeconds(15);
            options.ClientTimeoutInterval = TimeSpan.FromSeconds(30);
        });
        services.Replace(ServiceDescriptor.Scoped<INotificationRealtimePublisher, NotificationRealtimePublisher>());
        services.Replace(ServiceDescriptor.Scoped<IChatRealtimePublisher, ChatRealtimePublisher>());

        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.CustomSchemaIds(type => type.FullName?.Replace("+", "."));

            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "Bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "Enter JWT Bearer token format: Bearer {your token}"
            });

            options.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecurityScheme
                    {
                        Reference = new OpenApiReference
                        {
                            Type = ReferenceType.SecurityScheme,
                            Id = "Bearer"
                        }
                    },
                    Array.Empty<string>()
                }
            });
        });

        return services;
    }
}
