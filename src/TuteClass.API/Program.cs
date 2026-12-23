using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using TuteClass.API.Configuration;
using TuteClass.API;
using TuteClass.API.Middlewares;
using TuteClass.Application;
using TuteClass.Infrastructure;
using TuteClass.Infrastructure.FileStorage;
using TuteClass.Infrastructure.Persistence.Seeders;

EnvFileLoader.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApiServices(builder.Configuration);
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // The only client is the Docker nginx proxy, which is not a loopback address.
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

var fileStorageOptions = app.Services.GetRequiredService<IOptions<LocalFileStorageOptions>>().Value;
var uploadsRoot = Path.GetFullPath(
    Path.IsPathRooted(fileStorageOptions.RootFolder)
        ? fileStorageOptions.RootFolder
        : Path.Combine(app.Environment.ContentRootPath, fileStorageOptions.RootFolder));
Directory.CreateDirectory(Path.Combine(uploadsRoot, "avatars"));
Directory.CreateDirectory(Path.Combine(uploadsRoot, "classes"));

// if (app.Environment.IsDevelopment())
// {
//     app.UseSwagger();
//     app.UseSwaggerUI();
// }

app.UseSwagger();
app.UseSwaggerUI();

app.UseForwardedHeaders();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadsRoot),
    RequestPath = fileStorageOptions.RequestPath
});
app.UseCors();

app.UseAuthentication();
app.UseMiddleware<AccountStatusMiddleware>();
app.UseMiddleware<ClassStatusMiddleware>();
app.UseAuthorization();

app.MapControllers();
app.MapHub<TuteClass.API.Hubs.AppHub>("/hubs/app");

await DbSeeder.InitializeAsync(app.Services);

app.Run();
