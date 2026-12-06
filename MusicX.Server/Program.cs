using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using MusicX.Server.Hubs;
using MusicX.Server.Services;
using MusicX.Server.Shared.Extensions;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSignalR(options => options.EnableDetailedErrors = true).AddProtobufProtocol();
builder.Services.AddMemoryCache();
builder.Services.AddAuthorization();
builder.Services.AddMvc(options => options.EnableEndpointRouting = false);
builder.Services.AddRazorPages();
builder.Services.AddHealthChecks();

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
}).AddJwtBearer(o =>
{
    o.TokenValidationParameters = new()
    {
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidAudience = builder.Configuration["Jwt:Audience"],
        IssuerSigningKey = new SymmetricSecurityKey
            (Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"] ?? "d/5e0f0BjM85Y4LyLiuEli57Np/FW15ixhrLtzueYmPzVBLhJc0DvWeQLMYulnGqpGQvfpx4xnvRkUHmn5+Qtg==")),
        ValidateIssuer = false,
        ValidateAudience = false,
        ValidateLifetime = false,
        ValidateIssuerSigningKey = true
    };
});

builder.Services.AddSingleton<SessionService>();
builder.Services.AddTransient<ListenTogetherService>();

var app = builder.Build();

// Слушаем на всех интерфейсах, порт 5000
app.Urls.Add("http://0.0.0.0:5000");

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseMvc(routeBuilder => routeBuilder.MapRoute("default", "{controller}/{action=Index}"));

app.MapHealthChecks("/healthz");

app.MapControllers();
app.MapRazorPages();
app.MapHub<ListenTogetherHub>("/hubs/listen").RequireAuthorization();

app.MapPost("/token",
            [AllowAnonymous] async (HttpContext context) =>
            {
                long userId = 0;
                try
                {
                    using var reader = new StreamReader(context.Request.Body);
                    var body = await reader.ReadToEndAsync();
                    if (!string.IsNullOrWhiteSpace(body))
                    {
                        body = body.Trim();
                        if (long.TryParse(body, out var rawNumber))
                        {
                            userId = rawNumber;
                        }
                        else
                        {
                            using var doc = System.Text.Json.JsonDocument.Parse(body);
                            if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Number)
                            {
                                userId = doc.RootElement.GetInt64();
                            }
                            else if (doc.RootElement.TryGetProperty("userId", out var prop))
                            {
                                userId = prop.GetInt64();
                            }
                        }
                    }
                }
                catch { }

                var issuer = builder.Configuration["Jwt:Issuer"] ?? "VeloxListenTogether";
                var audience = builder.Configuration["Jwt:Audience"] ?? "VeloxListenTogether";
                var key = Encoding.UTF8.GetBytes
                    (builder.Configuration["Jwt:Key"] ?? "d/5e0f0BjM85Y4LyLiuEli57Np/FW15ixhrLtzueYmPzVBLhJc0DvWeQLMYulnGqpGQvfpx4xnvRkUHmn5+Qtg==");
                var tokenDescriptor = new SecurityTokenDescriptor
                {
                    Subject = new(new[]
                    {
                        new Claim("Id", Guid.NewGuid().ToString()),
                        new Claim(JwtRegisteredClaimNames.NameId, userId.ToString()),
                        new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                        new Claim("sub", userId.ToString()),
                        new Claim(JwtRegisteredClaimNames.Jti,
                                  Guid.NewGuid().ToString())
                    }),
                    Issuer = issuer,
                    Audience = audience,
                    SigningCredentials = new(new SymmetricSecurityKey(key),
                                             SecurityAlgorithms.HmacSha512Signature)
                };
                
                var tokenHandler = new JwtSecurityTokenHandler();
                var token = tokenHandler.CreateToken(tokenDescriptor);
                var stringToken = tokenHandler.WriteToken(token);
                
                return Results.Ok(stringToken);
            });

app.MapPost("/metrics/{**path}", () => Results.Ok());

app.MapGet("/activeSession", [AllowAnonymous] (SessionService sessionService) =>
{
    var session = sessionService.GetActiveSessions().FirstOrDefault();
    return session != null ? Results.Ok(session.Owner.ConnectionId) : Results.NotFound();
});

app.Run();