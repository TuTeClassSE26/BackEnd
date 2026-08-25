using System.Text;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.ExamImports;
using TuteClass.Infrastructure.BackgroundServices;
using TuteClass.Infrastructure.ExternalServices.Ai;
using TuteClass.Infrastructure.ExternalServices.Email;
using TuteClass.Infrastructure.ExternalServices.Google;
using TuteClass.Infrastructure.FileStorage;
using TuteClass.Infrastructure.Identity;
using TuteClass.Infrastructure.Messaging;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Interceptors;
using TuteClass.Infrastructure.Persistence.Seeders;
using TuteClass.Infrastructure.Repositories;
using TuteClass.Infrastructure.Services;

namespace TuteClass.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.SectionName));
        services.Configure<AiServiceOptions>(configuration.GetSection(AiServiceOptions.SectionName));
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.Configure<AuthLinkOptions>(configuration.GetSection(AuthLinkOptions.SectionName));
        services.Configure<GoogleOAuthOptions>(configuration.GetSection(GoogleOAuthOptions.SectionName));
        services.Configure<LocalFileStorageOptions>(configuration.GetSection(LocalFileStorageOptions.SectionName));
        services.Configure<ExamImportOptions>(options =>
        {
            configuration.GetSection(ExamImportOptions.SectionName).Bind(options);
            var envMaxMb = configuration["EXAM_IMPORT_MAX_FILE_SIZE_MB"];
            if (!string.IsNullOrWhiteSpace(envMaxMb) && int.TryParse(envMaxMb, out var maxMb) && maxMb > 0)
            {
                options.MaxFileSizeMb = maxMb;
            }
        });
        services.Configure<ObjectStorageOptions>(options =>
        {
            configuration.GetSection(ObjectStorageOptions.SectionName).Bind(options);
            var envBucket = configuration["OBJECT_STORAGE_BUCKET"] ?? configuration["S3_BUCKET"];
            if (!string.IsNullOrWhiteSpace(envBucket)) options.BucketName = envBucket;

            var envRegion = configuration["OBJECT_STORAGE_REGION"] ?? configuration["AWS_REGION"];
            if (!string.IsNullOrWhiteSpace(envRegion)) options.Region = envRegion;

            var envEndpoint = configuration["OBJECT_STORAGE_ENDPOINT"] ?? configuration["S3_ENDPOINT"];
            if (!string.IsNullOrWhiteSpace(envEndpoint)) options.ServiceUrl = envEndpoint;

            var envAccessKey = configuration["OBJECT_STORAGE_ACCESS_KEY"] ?? configuration["AWS_ACCESS_KEY_ID"];
            if (!string.IsNullOrWhiteSpace(envAccessKey)) options.AccessKey = envAccessKey;

            var envSecretKey = configuration["OBJECT_STORAGE_SECRET_KEY"] ?? configuration["AWS_SECRET_ACCESS_KEY"];
            if (!string.IsNullOrWhiteSpace(envSecretKey)) options.SecretKey = envSecretKey;

            var envForcePath = configuration["OBJECT_STORAGE_FORCE_PATH_STYLE"];
            if (!string.IsNullOrWhiteSpace(envForcePath) && bool.TryParse(envForcePath, out var forcePath))
            {
                options.ForcePathStyle = forcePath;
            }
        });
        services.Configure<RabbitMqOptions>(options =>
        {
            configuration.GetSection(RabbitMqOptions.SectionName).Bind(options);
            var envHost = configuration["RABBITMQ_HOST"];
            if (!string.IsNullOrWhiteSpace(envHost)) options.HostName = envHost;

            var envPort = configuration["RABBITMQ_PORT"];
            if (!string.IsNullOrWhiteSpace(envPort) && int.TryParse(envPort, out var port) && port > 0)
            {
                options.Port = port;
            }

            var envUser = configuration["RABBITMQ_USERNAME"];
            if (!string.IsNullOrWhiteSpace(envUser)) options.UserName = envUser;

            var envPass = configuration["RABBITMQ_PASSWORD"];
            if (!string.IsNullOrWhiteSpace(envPass)) options.Password = envPass;

            var envExchange = configuration["RABBITMQ_EXCHANGE"];
            if (!string.IsNullOrWhiteSpace(envExchange)) options.ExchangeName = envExchange;

            var envEnabled = configuration["RABBITMQ_ENABLED"];
            if (!string.IsNullOrWhiteSpace(envEnabled) && bool.TryParse(envEnabled, out var enabled))
            {
                options.Enabled = enabled;
            }
        });
        services.AddOptions<InvitationExpirationOptions>()
            .Bind(configuration.GetSection(InvitationExpirationOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHttpClient<IAiService, AiServiceClient>((_, client) =>
        {
            var options = configuration.GetSection(AiServiceOptions.SectionName).Get<AiServiceOptions>()
                          ?? new AiServiceOptions();

            if (!string.IsNullOrWhiteSpace(options.BaseUrl))
            {
                client.BaseAddress = new Uri(options.BaseUrl);
            }

            client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
        });

        services.AddHttpClient<IGoogleOAuthService, GoogleOAuthService>(client =>
        {
            client.BaseAddress = new Uri("https://oauth2.googleapis.com/");
            client.Timeout = TimeSpan.FromSeconds(10);
        });

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        var jwtOptions = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
            ?? new JwtOptions();

        var signingKey = string.IsNullOrWhiteSpace(jwtOptions.SecretKey) || jwtOptions.SecretKey.Length < 32
            ? null
            : new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SecretKey));

        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            options.RequireHttpsMetadata = false;
            options.SaveToken = true;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtOptions.Issuer,
                ValidateAudience = true,
                ValidAudience = jwtOptions.Audience,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = signingKey,
                ClockSkew = TimeSpan.FromSeconds(30)
            };
        });

        services.AddHttpContextAccessor();
        services.AddSingleton<IDateTime, SystemDateTime>();
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<ISecureTokenGenerator, SecureTokenGenerator>();
        services.AddSingleton<ITokenHasher, TokenHasher>();
        services.AddScoped<ITokenService, JwtTokenService>();
        services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
        services.AddScoped<IFileStorage, LocalFileStorage>();
        services.AddSingleton<IAmazonS3>(sp =>
        {
            var storageOptions = sp.GetRequiredService<IOptions<ObjectStorageOptions>>().Value;
            var config = new AmazonS3Config
            {
                RegionEndpoint = RegionEndpoint.GetBySystemName(storageOptions.Region ?? "ap-southeast-1"),
                ForcePathStyle = storageOptions.ForcePathStyle,
                Timeout = TimeSpan.FromSeconds(storageOptions.TimeoutSeconds > 0 ? storageOptions.TimeoutSeconds : 30)
            };

            if (!string.IsNullOrWhiteSpace(storageOptions.ServiceUrl))
            {
                config.ServiceURL = storageOptions.ServiceUrl;
            }

            if (!string.IsNullOrWhiteSpace(storageOptions.AccessKey) && !string.IsNullOrWhiteSpace(storageOptions.SecretKey))
            {
                return new AmazonS3Client(new BasicAWSCredentials(storageOptions.AccessKey, storageOptions.SecretKey), config);
            }

            return new AmazonS3Client(new AnonymousAWSCredentials(), config);
        });
        services.AddScoped<IObjectStorageService, S3ObjectStorageService>();
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddScoped<IAuthLinkBuilder, AuthLinkBuilder>();

        services.AddScoped<AuditableEntityInterceptor>();

        services.AddDbContext<ApplicationDbContext>((sp, options) =>
        {
            options.UseNpgsql(configuration.GetConnectionString("DefaultConnection"));
            options.AddInterceptors(sp.GetRequiredService<AuditableEntityInterceptor>());
        });

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IUserTokenRepository, UserTokenRepository>();

        // Module skeletons — extend these types; do not register duplicates.
        services.AddScoped<IClassRepository, ClassRepository>();
        services.AddScoped<IScheduleRepository, ScheduleRepository>();
        services.AddScoped<ISubjectRepository, SubjectRepository>();
        services.AddScoped<ITuitionRepository, TuitionRepository>();
        services.AddScoped<IMaterialRepository, MaterialRepository>();
        services.AddScoped<IAssignmentRepository, AssignmentRepository>();
        services.AddScoped<IQuestionBankRepository, QuestionBankRepository>();
        services.AddScoped<IAnalyticsRepository, AnalyticsRepository>();
        services.AddScoped<ICommunicationRepository, CommunicationRepository>();
        services.AddScoped<IAiRequestRepository, AiRequestRepository>();
        services.AddScoped<IExamImportJobRepository, ExamImportJobRepository>();
        services.AddScoped<IOutboxRepository, OutboxRepository>();
        services.AddScoped<IProcessedEventRepository, ProcessedEventRepository>();

        services.AddSingleton<IRabbitMqConnection, RabbitMqConnection>();
        services.AddScoped<IRabbitMqPublisher, RabbitMqPublisher>();

        services.AddHostedService<InvitationExpirationBackgroundService>();
        services.AddHostedService<OutboxPublisherBackgroundService>();
        services.AddHostedService<ExamImportRabbitMqConsumer>();

        services.AddScoped<IDataSeeder, RoleSeeder>();
        services.AddScoped<IDataSeeder, SubjectSeeder>();
        services.AddScoped<IDataSeeder, UserSeeder>();
        services.AddScoped<IDataSeeder, ClassSeeder>();
        services.AddScoped<IDataSeeder, ClassWorkspaceSeeder>();
        services.AddScoped<IDataSeeder, ScheduleSeeder>();
        services.AddScoped<DbSeeder>();

        return services;
    }
}
