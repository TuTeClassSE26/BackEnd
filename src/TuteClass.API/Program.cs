using TuteClass.API.Configuration;
using TuteClass.API;
using TuteClass.API.Middlewares;
using TuteClass.Application;
using TuteClass.Infrastructure;
using TuteClass.Infrastructure.Persistence.Seeders;

EnvFileLoader.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApiServices(builder.Configuration); 

var app = builder.Build();

var uploadsRoot = Path.Combine(app.Environment.ContentRootPath, "wwwroot", "uploads");
Directory.CreateDirectory(Path.Combine(uploadsRoot, "avatars"));

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseCors();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

await DbSeeder.InitializeAsync(app.Services);

app.Run();
