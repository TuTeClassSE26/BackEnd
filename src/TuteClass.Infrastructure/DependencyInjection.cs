using System.Text;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Application.Services.Communication;
using TuteClass.Application.Services.Communication.Models;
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
using TuteClass.Infrastructure.Realtime;
using TuteClass.Infrastructure.Repositories;
using TuteClass.Infrastructure.Services;

namespace TuteClass.Infrastructure;

public static class DependencyInjection
{
    private static bool ValidPaymentUrl(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback));
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.SectionName));
        services.AddOptions<ExternalServices.PayOS.PayOsOptions>()
            .Bind(configuration.GetSection("PayOS"))
            .Validate(o => !o.Enabled || (!string.IsNullOrWhiteSpace(o.ClientId) && !string.IsNullOrWhiteSpace(o.ApiKey) &&
                !string.IsNullOrWhiteSpace(o.ChecksumKey) && ValidPaymentUrl(o.ReturnUrl) && ValidPaymentUrl(o.CancelUrl)),
                "Enabled PayOS requires credentials and HTTPS return/cancel URLs (HTTP allowed on loopback).").ValidateOnStart();
        services.AddHttpClient<IPaymentGateway, ExternalServices.PayOS.PayOsPaymentGateway>(client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddScoped<IServicePlanRepository, ServicePlanRepository>();
        services.AddScoped<ISubscriptionOrderRepository, SubscriptionOrderRepository>();
        services.AddScoped<ITeacherSubscriptionRepository, TeacherSubscriptionRepository>();
        services.AddScoped<IAiCreditRepository, AiCreditRepository>();
        services.Configure<TuteClass.Application.Services.AiCredits.AiCreditOptions>(
            configuration.GetSection(TuteClass.Application.Services.AiCredits.AiCreditOptions.SectionName));
        services.AddTransient<ExternalServices.Ai.AiUsageCaptureHandler>();
        services.AddTransient<ExternalServices.Ai.AiRunIdHandler>();
        services.AddHostedService<AiCreditReservationExpiryService>();
        services.AddHostedService<BackgroundJobs.SubscriptionPaymentReconciliationWorker>();
        services.AddHostedService<BackgroundJobs.TuitionBillingWorker>();
        services.AddHostedService<BackgroundJobs.StudentInsightMonthlyRefreshWorker>();
        services.AddSingleton<BackgroundJobs.ClassInsightReviewQueue>();
        services.AddSingleton<TuteClass.Application.Common.Interfaces.IClassInsightReviewQueue>(
            sp => sp.GetRequiredService<BackgroundJobs.ClassInsightReviewQueue>());
        services.AddHostedService<BackgroundJobs.ClassInsightReviewWorker>();
        services.AddScoped<IDataSeeder, ServicePlanSeeder>();
        services.AddScoped<IDataSeeder, TeacherSubscriptionSeeder>();
        services.Configure<AiServiceOptions>(configuration.GetSection(AiServiceOptions.SectionName));
        services.AddOptions<StemVisualOptions>().Bind(configuration.GetSection("StemVisual"))
            .Validate(o => !o.Enabled || o.ProfilesAccepted, "StemVisual v2 profiles must be accepted before enabling producer.")
            .Validate(o => !o.Enabled || o.AcceptedTemplates.Count > 0 && o.AcceptedTemplates.All(t => !string.IsNullOrWhiteSpace(t.Key) && !string.IsNullOrWhiteSpace(t.Value))
                && !string.IsNullOrWhiteSpace(o.RendererVersion) && !string.IsNullOrWhiteSpace(o.ConfigVersion), "Visual producer requires accepted template/renderer/config versions.")
            .Validate(o => o.HashProfile == "stem-snapshot-draft-1" && o.Policy is "off" or "auto" or "required",
                "Unsupported STEM snapshot profile or visual policy.")
            .Validate(o => o.DeadlineMinutes > 0 && o.MaxArtifactBytes > 0 && o.UrlExpiryMinutes > 0
                && o.UrlExpiryMinutes <= 60 && o.AllowedPrefix == "stem-visual/" && !string.IsNullOrWhiteSpace(o.StorageProfileId),
                "Invalid STEM visual storage/deadline limits.").ValidateOnStart();
        services.AddScoped<IStemVisualRepository, StemVisualRepository>();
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
            var envBucket = configuration["OBJECT_STORAGE_BUCKET"] ?? configuration["AWS_S3_BUCKET"];
            if (!string.IsNullOrWhiteSpace(envBucket)) options.BucketName = envBucket;

            var envRegion = configuration["OBJECT_STORAGE_REGION"] ?? configuration["AWS_REGION"];
            if (!string.IsNullOrWhiteSpace(envRegion)) options.Region = envRegion;

            var envEndpoint = configuration["OBJECT_STORAGE_ENDPOINT"] ?? configuration["AWS_S3_ENDPOINT_URL"];
            if (!string.IsNullOrWhiteSpace(envEndpoint)) options.ServiceUrl = envEndpoint;

            var envAccessKey = configuration["OBJECT_STORAGE_ACCESS_KEY"] ?? configuration["AWS_ACCESS_KEY_ID"];
            if (!string.IsNullOrWhiteSpace(envAccessKey)) options.AccessKey = envAccessKey;

            var envSecretKey = configuration["OBJECT_STORAGE_SECRET_KEY"] ?? configuration["AWS_SECRET_ACCESS_KEY"];
            if (!string.IsNullOrWhiteSpace(envSecretKey)) options.SecretKey = envSecretKey;

            var envSessionToken = configuration["OBJECT_STORAGE_SESSION_TOKEN"] ?? configuration["AWS_SESSION_TOKEN"];
            if (!string.IsNullOrWhiteSpace(envSessionToken)) options.SessionToken = envSessionToken;

            var envForcePath = configuration["OBJECT_STORAGE_FORCE_PATH_STYLE"];
            if (!string.IsNullOrWhiteSpace(envForcePath) && bool.TryParse(envForcePath, out var forcePath))
            {
                options.ForcePathStyle = forcePath;
            }

            if (int.TryParse(configuration["OBJECT_STORAGE_READ_TIMEOUT_SECONDS"] ?? configuration["AWS_S3_READ_TIMEOUT_SECONDS"], out var readTimeout))
            {
                options.ReadTimeoutSeconds = readTimeout;
            }

            if (int.TryParse(configuration["OBJECT_STORAGE_MAX_RETRIES"], out var maxRetryCount))
            {
                options.MaxRetryCount = Math.Max(0, maxRetryCount);
            }
            else if (int.TryParse(configuration["AWS_S3_MAX_ATTEMPTS"], out var maxAttempts))
            {
                // AWS_MAX_ATTEMPTS includes the initial attempt; the SDK option counts retries only.
                options.MaxRetryCount = Math.Max(0, maxAttempts - 1);
            }
        });
        services.AddOptions<ExamImportOptions>()
            .Validate(options => options.MaxFileSizeMb > 0, "ExamImport:MaxFileSizeMb must be positive.")
            .Validate(options => options.MaxDocxEntryCount > 0, "ExamImport:MaxDocxEntryCount must be positive.")
            .Validate(options => options.MaxDocxUncompressedSizeMb > 0, "ExamImport:MaxDocxUncompressedSizeMb must be positive.")
            .Validate(options => options.MaxDocxXmlPartSizeBytes > 0, "ExamImport:MaxDocxXmlPartSizeBytes must be positive.")
            .ValidateOnStart();
        services.AddOptions<ObjectStorageOptions>()
            .Validate(options => !string.IsNullOrWhiteSpace(options.BucketName), "ObjectStorage:BucketName is required.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.Region), "ObjectStorage:Region is required.")
            .Validate(options => string.IsNullOrWhiteSpace(options.ServiceUrl) ||
                                 (Uri.TryCreate(options.ServiceUrl, UriKind.Absolute, out var endpoint) &&
                                  (endpoint.Scheme == Uri.UriSchemeHttp ||
                                   endpoint.Scheme == Uri.UriSchemeHttps)),
                "ObjectStorage:ServiceUrl must be an absolute HTTP(S) URI.")
            .Validate(options => options.ReadTimeoutSeconds > 0,
                "ObjectStorage:ReadTimeoutSeconds must be positive.")
            .Validate(options => options.MaxRetryCount >= 0, "ObjectStorage:MaxRetryCount must not be negative.")
            .Validate(options => string.IsNullOrWhiteSpace(options.AccessKey) == string.IsNullOrWhiteSpace(options.SecretKey),
                "Object storage access key and secret key must be configured together.")
            .Validate(options => string.IsNullOrWhiteSpace(options.SessionToken) || !string.IsNullOrWhiteSpace(options.AccessKey),
                "An object storage session token requires explicit access credentials.")
            .ValidateOnStart();
        services.Configure<ChatStorageOptions>(options =>
        {
            configuration.GetSection(ChatStorageOptions.SectionName).Bind(options);
            if (string.IsNullOrWhiteSpace(options.BucketName))
            {
                options.BucketName = configuration["OBJECT_STORAGE_BUCKET"]
                    ?? configuration["AWS_S3_BUCKET"]
                    ?? configuration["ObjectStorage:BucketName"]
                    ?? string.Empty;
            }

            if (string.IsNullOrWhiteSpace(options.Region))
            {
                options.Region = configuration["OBJECT_STORAGE_REGION"]
                    ?? configuration["AWS_REGION"]
                    ?? configuration["ObjectStorage:Region"]
                    ?? "ap-southeast-1";
            }

            if (string.IsNullOrWhiteSpace(options.KeyPrefix))
            {
                options.KeyPrefix = "chat/";
            }

            if (options.TemporaryUploadTtlHours <= 0)
            {
                options.TemporaryUploadTtlHours = 24;
            }
        });
        services.AddOptions<ChatStorageOptions>()
            .Validate(options => !string.IsNullOrWhiteSpace(options.BucketName), "ChatStorage:BucketName is required.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.Region), "ChatStorage:Region is required.")
            .Validate(options => options.TemporaryUploadTtlHours > 0, "ChatStorage:TemporaryUploadTtlHours must be positive.")
            .ValidateOnStart();
        services.Configure<RabbitMqOptions>(options =>
        {
            configuration.GetSection(RabbitMqOptions.SectionName).Bind(options);
            var envUrl = configuration["RABBITMQ_URL"];
            if (!string.IsNullOrWhiteSpace(envUrl)) options.Url = envUrl;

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

            var commandExchange = configuration["RABBITMQ_COMMAND_EXCHANGE"];
            if (!string.IsNullOrWhiteSpace(commandExchange)) options.CommandExchangeName = commandExchange;

            var eventExchange = configuration["RABBITMQ_EVENT_EXCHANGE"];
            if (!string.IsNullOrWhiteSpace(eventExchange)) options.EventExchangeName = eventExchange;

            var retryExchange = configuration["RABBITMQ_RETRY_EXCHANGE"];
            if (!string.IsNullOrWhiteSpace(retryExchange)) options.RetryExchangeName = retryExchange;

            var deadLetterExchange = configuration["RABBITMQ_DEAD_LETTER_EXCHANGE"];
            if (!string.IsNullOrWhiteSpace(deadLetterExchange)) options.DeadLetterExchangeName = deadLetterExchange;

            var eventQueue = configuration["RABBITMQ_BACKEND_EVENT_QUEUE"];
            if (!string.IsNullOrWhiteSpace(eventQueue)) options.EventQueueName = eventQueue;

            var retryQueue = configuration["RABBITMQ_BACKEND_EVENT_RETRY_QUEUE"];
            if (!string.IsNullOrWhiteSpace(retryQueue)) options.EventRetryQueueName = retryQueue;

            var deadLetterQueue = configuration["RABBITMQ_BACKEND_DEAD_LETTER_QUEUE"];
            if (!string.IsNullOrWhiteSpace(deadLetterQueue)) options.EventDeadLetterQueueName = deadLetterQueue;

            var commandRoutingKey = configuration["RABBITMQ_COMMAND_ROUTING_KEY"];
            if (!string.IsNullOrWhiteSpace(commandRoutingKey)) options.CommandRoutingKey = commandRoutingKey;

            var eventRoutingKey = configuration["RABBITMQ_EVENT_ROUTING_KEY"];
            if (!string.IsNullOrWhiteSpace(eventRoutingKey)) options.EventRoutingKey = eventRoutingKey;

            if (int.TryParse(configuration["RABBITMQ_OUTBOX_MAX_RETRIES"], out var outboxMaxRetries))
                options.OutboxMaxRetryCount = outboxMaxRetries;
            if (int.TryParse(configuration["RABBITMQ_OUTBOX_RETRY_DELAY_SECONDS"], out var outboxRetryDelay))
                options.OutboxRetryDelaySeconds = outboxRetryDelay;
            if (int.TryParse(configuration["RABBITMQ_OUTBOX_POLL_INTERVAL_MS"], out var pollInterval))
                options.OutboxPollIntervalMilliseconds = pollInterval;
            if (int.TryParse(configuration["RABBITMQ_OUTBOX_BATCH_SIZE"], out var batchSize))
                options.OutboxBatchSize = batchSize;
            if (int.TryParse(configuration["RABBITMQ_OUTBOX_CLAIM_LEASE_SECONDS"], out var leaseSeconds))
                options.OutboxClaimLeaseSeconds = leaseSeconds;
            if (int.TryParse(configuration["RABBITMQ_PUBLISHER_CONFIRM_TIMEOUT_SECONDS"], out var confirmTimeout))
                options.PublisherConfirmTimeoutSeconds = confirmTimeout;
            if (int.TryParse(configuration["RABBITMQ_MAX_RETRIES"], out var consumerMaxRetries))
                options.ConsumerMaxRetryCount = consumerMaxRetries;
            if (int.TryParse(configuration["RABBITMQ_RETRY_DELAY_MS"], out var retryDelayMs))
                options.ConsumerRetryDelayMilliseconds = retryDelayMs;
            if (ushort.TryParse(configuration["RABBITMQ_PREFETCH_COUNT"], out var prefetchCount))
                options.ConsumerPrefetchCount = prefetchCount;
            if (int.TryParse(configuration["RABBITMQ_RECONNECT_DELAY_SECONDS"], out var reconnectDelay))
                options.ConsumerReconnectDelaySeconds = reconnectDelay;

            var envEnabled = configuration["RABBITMQ_ENABLED"];
            if (!string.IsNullOrWhiteSpace(envEnabled) && bool.TryParse(envEnabled, out var enabled))
            {
                options.Enabled = enabled;
            }
        });
        services.AddOptions<RabbitMqOptions>()
            .Validate(options => string.IsNullOrWhiteSpace(options.Url) ||
                                 (Uri.TryCreate(options.Url, UriKind.Absolute, out var brokerUri) &&
                                  brokerUri.Scheme is "amqp" or "amqps"),
                "RabbitMQ:Url must be an absolute AMQP(S) URI.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.Url) ||
                                 (!string.IsNullOrWhiteSpace(options.HostName) &&
                                  options.Port is > 0 and <= 65535 &&
                                  !string.IsNullOrWhiteSpace(options.UserName) &&
                                  !string.IsNullOrWhiteSpace(options.VirtualHost)),
                "RabbitMQ host, port, username, and virtual host are required when URL is not configured.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.CommandExchangeName) &&
                                 !string.IsNullOrWhiteSpace(options.EventExchangeName) &&
                                 !string.IsNullOrWhiteSpace(options.RetryExchangeName) &&
                                 !string.IsNullOrWhiteSpace(options.DeadLetterExchangeName) &&
                                 !string.IsNullOrWhiteSpace(options.EventQueueName) &&
                                 !string.IsNullOrWhiteSpace(options.EventRetryQueueName) &&
                                 !string.IsNullOrWhiteSpace(options.EventDeadLetterQueueName),
                "RabbitMQ exchange and queue names are required.")
            .Validate(options => new[]
                {
                    options.CommandExchangeName,
                    options.EventExchangeName,
                    options.RetryExchangeName,
                    options.DeadLetterExchangeName
                }.Distinct(StringComparer.Ordinal).Count() == 4,
                "RabbitMQ command, event, retry, and dead-letter exchanges must be distinct.")
            .Validate(options => new[]
                {
                    options.EventQueueName,
                    options.EventRetryQueueName,
                    options.EventDeadLetterQueueName
                }.Distinct(StringComparer.Ordinal).Count() == 3,
                "RabbitMQ event, retry, and dead-letter queues must be distinct.")
            .Validate(options => options.CommandRoutingKey == ExamImportAiContract.RequestedRoutingKey &&
                                 options.EventRoutingKey == ExamImportAiContract.EventBindingPattern,
                "RabbitMQ routing keys must match the exam import v1 contract.")
            .Validate(options => options.OutboxMaxRetryCount > 0 && options.OutboxRetryDelaySeconds > 0 &&
                                 options.OutboxPollIntervalMilliseconds > 0 && options.OutboxBatchSize > 0 &&
                                 options.OutboxClaimLeaseSeconds > 0 && options.PublisherConfirmTimeoutSeconds > 0,
                "RabbitMQ outbox settings must be positive.")
            .Validate(options => options.OutboxClaimLeaseSeconds >
                                 (long)options.OutboxBatchSize * options.PublisherConfirmTimeoutSeconds,
                "RabbitMQ outbox claim lease must exceed the worst-case confirm time for one batch.")
            .Validate(options => options.ConsumerMaxRetryCount >= 0 && options.ConsumerRetryDelayMilliseconds >= 1000 &&
                                 options.ConsumerPrefetchCount > 0 && options.ConsumerReconnectDelaySeconds > 0,
                "RabbitMQ consumer settings are invalid.")
            .ValidateOnStart();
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
        })
            .AddHttpMessageHandler<ExternalServices.Ai.AiUsageCaptureHandler>()
            .AddHttpMessageHandler<ExternalServices.Ai.AiRunIdHandler>();

        services.AddHttpClient<IEssayGradingAiClient, EssayGradingAiClient>((_, client) =>
        {
            var options = configuration.GetSection(AiServiceOptions.SectionName).Get<AiServiceOptions>()
                          ?? new AiServiceOptions();

            if (!string.IsNullOrWhiteSpace(options.BaseUrl))
            {
                client.BaseAddress = new Uri(options.BaseUrl);
            }

            client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds > 0 ? options.TimeoutSeconds : 300);
        })
            .AddHttpMessageHandler<ExternalServices.Ai.AiUsageCaptureHandler>()
            .AddHttpMessageHandler<ExternalServices.Ai.AiRunIdHandler>();

        services.AddHttpClient<IQuestionTagger, QuestionTaggingAiClient>((_, client) =>
        {
            var options = configuration.GetSection(AiServiceOptions.SectionName).Get<AiServiceOptions>()
                          ?? new AiServiceOptions();

            if (!string.IsNullOrWhiteSpace(options.BaseUrl))
            {
                client.BaseAddress = new Uri(options.BaseUrl);
            }

            client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds > 0 ? options.TimeoutSeconds : 300);
        })
            .AddHttpMessageHandler<ExternalServices.Ai.AiUsageCaptureHandler>()
            .AddHttpMessageHandler<ExternalServices.Ai.AiRunIdHandler>();

        services.AddHttpClient<IStudentAssessmentCommentAiClient, StudentAssessmentCommentAiClient>((_, client) =>
        {
            var options = configuration.GetSection(AiServiceOptions.SectionName).Get<AiServiceOptions>()
                          ?? new AiServiceOptions();

            if (!string.IsNullOrWhiteSpace(options.BaseUrl))
            {
                client.BaseAddress = new Uri(options.BaseUrl);
            }

            client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds > 0 ? options.TimeoutSeconds : 300);
        })
            .AddHttpMessageHandler<ExternalServices.Ai.AiUsageCaptureHandler>()
            .AddHttpMessageHandler<ExternalServices.Ai.AiRunIdHandler>();

        services.AddHttpClient<ILearningPathAiClient, LearningPathAiClient>((_, client) =>
        {
            var options = configuration.GetSection(AiServiceOptions.SectionName).Get<AiServiceOptions>()
                          ?? new AiServiceOptions();

            if (!string.IsNullOrWhiteSpace(options.BaseUrl))
            {
                client.BaseAddress = new Uri(options.BaseUrl);
            }

            client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds > 0 ? options.TimeoutSeconds : 300);
        })
            .AddHttpMessageHandler<ExternalServices.Ai.AiUsageCaptureHandler>()
            .AddHttpMessageHandler<ExternalServices.Ai.AiRunIdHandler>();

        services.AddHttpClient<IScopedInsightAiClient, ScopedInsightAiClient>((_, client) =>
        {
            var options = configuration.GetSection(AiServiceOptions.SectionName).Get<AiServiceOptions>()
                          ?? new AiServiceOptions();

            if (!string.IsNullOrWhiteSpace(options.BaseUrl))
            {
                client.BaseAddress = new Uri(options.BaseUrl);
            }

            client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds > 0 ? options.TimeoutSeconds : 300);
        })
            .AddHttpMessageHandler<ExternalServices.Ai.AiUsageCaptureHandler>()
            .AddHttpMessageHandler<ExternalServices.Ai.AiRunIdHandler>();

        services.Configure<TuteClass.Application.Services.Analytics.AssessmentPipelineOptions>(
            configuration.GetSection(TuteClass.Application.Services.Analytics.AssessmentPipelineOptions.SectionName));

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
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var accessToken = context.Request.Query["access_token"];
                    var path = context.HttpContext.Request.Path;
                    if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs/app"))
                    {
                        context.Token = accessToken;
                    }

                    return Task.CompletedTask;
                }
            };
        });

        services.AddMemoryCache();
        services.AddSingleton<IUserAccessCache, UserAccessCache>();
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
                ForcePathStyle = storageOptions.ForcePathStyle,
                Timeout = TimeSpan.FromSeconds(storageOptions.ReadTimeoutSeconds),
                MaxErrorRetry = storageOptions.MaxRetryCount
            };

            if (!string.IsNullOrWhiteSpace(storageOptions.ServiceUrl))
            {
                config.ServiceURL = storageOptions.ServiceUrl;
                config.AuthenticationRegion = storageOptions.Region;
            }
            else
            {
                config.RegionEndpoint = RegionEndpoint.GetBySystemName(storageOptions.Region);
            }

            if (!string.IsNullOrWhiteSpace(storageOptions.AccessKey) && !string.IsNullOrWhiteSpace(storageOptions.SecretKey))
            {
                if (!string.IsNullOrWhiteSpace(storageOptions.SessionToken))
                {
                    return new AmazonS3Client(
                        new SessionAWSCredentials(storageOptions.AccessKey, storageOptions.SecretKey, storageOptions.SessionToken),
                        config);
                }

                return new AmazonS3Client(new BasicAWSCredentials(storageOptions.AccessKey, storageOptions.SecretKey), config);
            }

            return new AmazonS3Client(config);
        });
        services.AddScoped<IObjectStorageService, S3ObjectStorageService>();
        services.AddSingleton<IChatFileInspector, ChatFileInspector>();
        services.AddScoped<IChatAttachmentStorage, S3ChatAttachmentStorage>();
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddScoped<IAuthLinkBuilder, AuthLinkBuilder>();

        services.AddScoped<AuditableEntityInterceptor>();

        services.AddDbContext<ApplicationDbContext>((sp, options) =>
        {
            options.UseNpgsql(
                configuration.GetConnectionString("DefaultConnection"),
                npgsqlOptions => npgsqlOptions.UseVector());
            options.AddInterceptors(sp.GetRequiredService<AuditableEntityInterceptor>());
        });

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.TryAddScoped<INotificationRealtimePublisher, NoOpNotificationRealtimePublisher>();
        services.TryAddScoped<IChatRealtimePublisher, NoOpChatRealtimePublisher>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IUserTokenRepository, UserTokenRepository>();

        // Module skeletons — extend these types; do not register duplicates.
        services.AddScoped<IClassRepository, ClassRepository>();
        services.AddScoped<IClassTermRepository, ClassTermRepository>();
        services.AddScoped<IScheduleRepository, ScheduleRepository>();
        services.AddScoped<ISubjectRepository, SubjectRepository>();
        services.AddScoped<ICurriculumRepository, CurriculumRepository>();
        services.AddScoped<ITuitionRepository, TuitionRepository>();
        services.AddScoped<IMaterialRepository, MaterialRepository>();
        services.AddScoped<IAssignmentRepository, AssignmentRepository>();
        services.AddScoped<IQuestionBankRepository, QuestionBankRepository>();
        services.AddScoped<IAnalyticsRepository, AnalyticsRepository>();
        services.AddScoped<ILearningPathRepository, LearningPathRepository>();
        services.AddScoped<ICommunicationRepository, CommunicationRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<INotificationOutboxRepository, NotificationOutboxRepository>();
        services.AddScoped<IAiRequestRepository, AiRequestRepository>();
        services.AddScoped<IExamImportJobRepository, ExamImportJobRepository>();
        services.AddScoped<IOutboxRepository, OutboxRepository>();
        services.AddScoped<IProcessedEventRepository, ProcessedEventRepository>();

        services.AddSingleton<IRabbitMqConnection, RabbitMqConnection>();
        services.AddScoped<IRabbitMqPublisher, RabbitMqPublisher>();
        services.AddScoped<IOutboxProcessor, OutboxProcessor>();
        services.AddScoped<IExamImportEventMessageProcessor, ExamImportEventMessageProcessor>();
        services.AddScoped<IEssayGradingEventMessageProcessor, EssayGradingEventMessageProcessor>();

        services.AddHostedService<InvitationExpirationBackgroundService>();
        services.AddHostedService<CompletedAttendanceBackgroundService>();
        services.AddHostedService<AssignmentDeadlineNotificationBackgroundService>();
        services.AddHostedService<OutboxPublisherBackgroundService>();
        services.AddHostedService<ExamImportRabbitMqConsumer>();
        services.Configure<NotificationWorkerOptions>(
            configuration.GetSection(NotificationWorkerOptions.SectionName));
        services.AddHostedService<NotificationOutboxProcessor>();
        services.AddHostedService<EssayGradingRabbitMqConsumer>();
        services.Configure<ChatWorkerOptions>(
            configuration.GetSection(ChatWorkerOptions.SectionName));
        services.AddHostedService<ChatOutboxProcessor>();
        services.AddHostedService<ChatAttachmentCleanupProcessor>();
        services.AddHostedService<ChatMembershipReconcileProcessor>();

        services.AddScoped<IDataSeeder, RoleSeeder>();
        services.AddScoped<IDataSeeder, SubjectSeeder>();
        services.AddScoped<IDataSeeder, CurriculumSeeder>();
        services.AddScoped<IDataSeeder, UserSeeder>();
        services.AddScoped<IDataSeeder, TeacherTwoSeeder>();
        services.AddScoped<IDataSeeder, ClassSeeder>();
        services.AddScoped<IDataSeeder, ClassWorkspaceSeeder>();
        services.AddScoped<IDataSeeder, ScheduleSeeder>();
        services.AddScoped<IDataSeeder, ExamImportReviewSeeder>();
        services.AddScoped<IDataSeeder, AssignmentSeeder>();
        services.AddScoped<IDataSeeder, StudentAssessmentDemoSeeder>();
        services.AddScoped<IDataSeeder, StudentAssessmentTaxonomySeeder>();
        services.AddScoped<IDataSeeder, LearningBankSeeder>();
        services.AddScoped<DbSeeder>();

        return services;
    }
}
