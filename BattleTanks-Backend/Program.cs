using BattleTanks_Backend.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using BattleTanks_Backend.Services;
using StackExchange.Redis;
using StackExchange.Profiling;          
using StackExchange.Profiling.Storage;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

builder.Services.AddMiniProfiler(options =>
{
    options.RouteBasePath      = "/profiler";
    options.ColorScheme        = StackExchange.Profiling.ColorScheme.Dark;
    options.PopupRenderPosition = StackExchange.Profiling.RenderPosition.BottomLeft;
    options.PopupShowTimeWithChildren = true;

    // perfilo solo cuando se llama con header X-Profile: true  
    options.ShouldProfile = request =>
        request.Headers.ContainsKey("X-Profile") ||
        request.Path.StartsWithSegments("/profiler");

    // y guardo en memoria ultimos 100 perfiles
    ((MemoryCacheStorage)options.Storage!).CacheDuration = TimeSpan.FromMinutes(60);
})
.AddEntityFramework();   // capturo queries EF Core automáticamente

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAngular", policy =>
    {
        policy
            .WithOrigins("http://localhost:4200")
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

builder.Services.AddSignalR();

var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtKey = jwtSection["Key"];

if (string.IsNullOrWhiteSpace(jwtKey))
    throw new InvalidOperationException("jwt key no está configurada en appsettings");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSection["Issuer"],
            ValidAudience = jwtSection["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.Zero
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var path = context.HttpContext.Request.Path;
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs/game"))
                    context.Token = accessToken;
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddScoped<BattleTanks_Backend.Services.JwtTokenService>();
builder.Services.AddScoped<Microsoft.AspNetCore.Identity.PasswordHasher<BattleTanks_Backend.Models.Player>>();
builder.Services.AddControllers();

//  EF Core + PostgreSQL pool de conexiones optimizado
builder.Services.AddDbContext<BattleTanksDbContext>(opt =>
    opt.UseNpgsql(
        builder.Configuration.GetConnectionString("BattleTanksDb")
        + ";Minimum Pool Size=5;Maximum Pool Size=100;Connection Idle Lifetime=300;Command Timeout=30",
        npgsql => npgsql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null)
    ));

// + Redis 
var redisConnection = ConnectionMultiplexer.Connect("localhost:6379");
builder.Services.AddSingleton<IConnectionMultiplexer>(redisConnection);
builder.Services.AddSingleton<RedisEventStore>();
builder.Services.AddSingleton<RedisCacheService>();

builder.Services.AddSingleton<MqttGameService>();

var app = builder.Build();

//  conectar MQTT al arrancar 
using (var scope = app.Services.CreateScope())
{
    var mqtt = scope.ServiceProvider.GetRequiredService<MqttGameService>();
    await mqtt.ConnectAsync();
}

//  cerificar Redis 
using (var scope = app.Services.CreateScope())
{
    var redis = scope.ServiceProvider.GetRequiredService<IConnectionMultiplexer>();
    var db = redis.GetDatabase();

    try
    {
        await db.PingAsync();
        Console.WriteLine("[Redis] Conectado exitosamente");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[Redis] Error: {ex.Message}");
    }
}

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.UseMiniProfiler();

app.UseCors("AllowAngular");

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/weatherforecast", () =>
{
    var summaries = new[] { "Freezing","Bracing","Chilly","Cool","Mild","Warm","Balmy","Hot","Sweltering","Scorching" };
    return Enumerable.Range(1, 5).Select(index =>
        new WeatherForecast(
            DateOnly.FromDateTime(DateTime.Now.AddDays(index)),
            Random.Shared.Next(-20, 55),
            summaries[Random.Shared.Next(summaries.Length)]
        )).ToArray();
});

app.MapHub<GameHub>("/hubs/game");

app.MapControllers();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<BattleTanksDbContext>();
    db.Database.EnsureCreated();
}

app.Run();

record WeatherForecast(DateOnly Date, int TemperatureC, string? Summary)
{
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
}