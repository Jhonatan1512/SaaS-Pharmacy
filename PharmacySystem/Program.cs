using FluentValidation;
using Mapster;
using MapsterMapper;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PharmacySystem.Api.Middlewares;
using PharmacySystem.Application.Interfaces;
using PharmacySystem.Application.Services;
using PharmacySystem.Application.Validatos;
using PharmacySystem.Domain.Entities;
using PharmacySystem.Domain.Interfaces;
using PharmacySystem.Infrastructure.Data;
using PharmacySystem.Infrastructure.Repositories;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using PharmacySystem.Application.Mappings;
using PharmacySystem.Application.Services.Ventas;
using DotNetEnv;

try
{
    // 1. Cargar .env SOLO si existe localmente (evita TraversePath() en IIS/MonsterASP.NET donde bloquea permisos)
    var localEnv = Path.Combine(AppContext.BaseDirectory, ".env");
    var rootEnv = Path.Combine(Directory.GetCurrentDirectory(), ".env");

    if (File.Exists(localEnv))
        Env.NoClobber().Load(localEnv);
    else if (File.Exists(rootEnv))
        Env.NoClobber().Load(rootEnv);
    else if (Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == "Development")
        Env.TraversePath().NoClobber().Load();

    var builder = WebApplication.CreateBuilder(args);

    // Add services to the container.
    builder.Services.AddMemoryCache();
    builder.Services.AddControllers();
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen();

    builder.Services.AddScoped<ISedeRepository, SedeRepository>();
    builder.Services.AddScoped<ISedeService, SedeService>();
    builder.Services.AddScoped<IIdentityUserService, IdentityUserService>();
    builder.Services.AddScoped<IUserService, UsuarioService>();
    builder.Services.AddScoped<IUsuarioRepository, UsuarioRepository>();
    builder.Services.AddScoped<ICredencialesFermaceutico, CredencialesFarmaceutico>();
    builder.Services.AddScoped<IAuthService, AuthService>();
    builder.Services.AddScoped<ITokenBlackListService, TokenBlackListService>();
    builder.Services.AddScoped<ITokenService, TokenService>();
    builder.Services.AddScoped<IProductoRepository, ProductoRepository>();
    builder.Services.AddScoped<IProductoService, ProductService>();
    builder.Services.AddScoped<ILoteRepository, LoteRepository>();
    builder.Services.AddScoped<ILoteService, LoteService>();
    builder.Services.AddScoped<IInventarioSedeRepository, InventarioSedeRepository>();
    builder.Services.AddScoped<IInventarioSedeService, InventarioSedeService>();
    builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
    builder.Services.AddScoped<IClienteRepository, ClienteRepository>();
    builder.Services.AddScoped<IClienteService, ClienteService>();
    builder.Services.AddScoped<ISerieComprobanteRepository, SerieComprobanteRepository>();
    builder.Services.AddScoped<ISerieComprobanteService, SerieComprobanteService>();
    builder.Services.AddScoped<ITurnoCajaRepository, TurnoCajaRepository>();
    builder.Services.AddScoped<ITurnoCajaService, TurnoCajaService>();
    builder.Services.AddScoped<IVentaRepository, VentaRepository>();
    builder.Services.AddScoped<IVentaService, VentaService>();
    builder.Services.AddScoped<IComprobanteValidacionService, ComprobanteValidacionService>();
    builder.Services.AddScoped<IPresentacionInventarioService, PresentacionInventarioService>();
    builder.Services.AddScoped<ICalculoTributarioVentaService, CalculoTributarioVentaService>();
    builder.Services.AddScoped<IProcesadorPagosVentaService, ProcesadorPagosVentaService>();
    builder.Services.AddScoped<ICrearDetalleVentaService, CrearDetalleVentaService>();
    builder.Services.AddScoped<IDetallesVentasService, DetallesVentasService>();
    builder.Services.AddScoped<ISolicitudReposicionRepository, SolicitudReposicionRepository>();
    builder.Services.AddScoped<ISolicitudReposicionService, SolicituReposicionService>();
    builder.Services.AddScoped<IPlantillaSolicitudService, PlantillaSolicitudService>();
    builder.Services.AddScoped<IAlertaReposicionService, AlertaReposicionService>();
    builder.Services.AddScoped<IProductoSedeConfigRepository, ProductoSedeConfigRepository>();
    builder.Services.AddScoped<IProductoSedeConfigService, ProductoSedeConfigService>();
    builder.Services.AddScoped<ISolicitudReposicionAdminService, SolicitudReposicionAdminService>();
    builder.Services.AddScoped<IInventarioAlmacenCentralRepository, InventarioAlmacenCentralRepository>();
    builder.Services.AddScoped<ITransaccionKardexRepository, TransaccionKardexRepository>();
    builder.Services.AddScoped<IAlmacenCentralService, AlmacenCentralService>();
    builder.Services.AddScoped<IAlertasAlmacenCentralSerivce, AlertasAlmacenCentralSerivce>();
    builder.Services.AddScoped<ITransaccionKardexService, TransaccionKardexService>();

    // Identity
    builder.Services.AddIdentity<Usuario, Role>(options =>
    {
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequireUppercase = false;
        options.Password.RequiredLength = 6;
    })
        .AddEntityFrameworkStores<ApplicationDbContext>()
        .AddDefaultTokenProviders();

    // Login (JWT)
    var jwtSettings = builder.Configuration.GetSection("Jwt");
    var jwtKey = jwtSettings["Key"]
        ?? throw new InvalidOperationException("Falta configurar Jwt:Key en appsettings o variables de entorno.");
    var key = Encoding.ASCII.GetBytes(jwtKey);

    builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
    })
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = jwtSettings["Issuer"],
                ValidAudience = jwtSettings["Audience"],
                IssuerSigningKey = new SymmetricSecurityKey(key)
            };
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = async context =>
                {
                    var blacklistService = context.HttpContext.RequestServices.GetRequiredService<ITokenBlackListService>();
                    string authHeader = context.Request.Headers["Authorization"].ToString();

                    if (!string.IsNullOrEmpty(authHeader))
                    {
                        string token = authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                            ? authHeader.Substring(7).Trim()
                            : authHeader.Trim();

                        if (await blacklistService.EsTokenInvalidoAsync(token))
                        {
                            context.Fail("Token invalido, ha cerrado sesión");
                            context.HttpContext.Response.StatusCode = StatusCodes.Status401Unauthorized;
                            context.HttpContext.Response.ContentType = "application/json";

                            await context.HttpContext.Response.WriteAsJsonAsync(new
                            {
                                error = "Unauthorized",
                                mensaje = "La sesión a expirado o fue cerrada"
                            });
                        }
                    }
                }
            };
        });

    // Mapster
    var config = TypeAdapterConfig.GlobalSettings;
    builder.Services.AddSingleton(config);
    builder.Services.AddScoped<IMapper, ServiceMapper>();
    new MapsterConfig().RegisterMappings();

    // Validators
    builder.Services.AddControllers(options =>
    {
        options.Filters.Add<ValidationFilter>();
    })
        .ConfigureApiBehaviorOptions(options =>
        {
            options.SuppressModelStateInvalidFilter = true;
        });
    builder.Services.AddValidatorsFromAssemblyContaining<SedeValidatorDto>();

    // BD Conexión
    var connectionString = builder.Configuration.GetConnectionString("DefaultConexion")
        ?? throw new InvalidOperationException("Falta configurar ConnectionStrings:DefaultConexion.");

    builder.Services.AddDbContext<ApplicationDbContext>(options =>
        options.UseSqlServer(
            connectionString,
            sqlOptions => sqlOptions.EnableRetryOnFailure()));

    // configuración de CORS
    var rawOrigins = builder.Configuration["Cors:AllowedOrigins"];

    if (string.IsNullOrWhiteSpace(rawOrigins))
    {
        rawOrigins = "http://localhost:4200,https://web-pharmacy-sand.vercel.app";
    }

    var allowedOrigins = rawOrigins
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(origin => origin.TrimEnd('/'))
        .ToArray();

    builder.Services.AddCors(options =>
    {
        options.AddPolicy("AllowAngularFrontend", policy =>
        {
            policy.WithOrigins(allowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod();
        });
    });

    var app = builder.Build();

    // 2. Migraciones y Seeder ANTES de levantar el pipeline HTTP
    using (var scope = app.Services.CreateScope())
    {
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await dbContext.Database.MigrateAsync();
    }

    await IdentityDataSeeder.SeedAdminUserAsync(app.Services);

    // 3. Pipeline HTTP
    app.UseMiddleware<ExceptionMiddleware>();

    app.UseSwagger();
    app.UseSwaggerUI();

    app.UseHttpsRedirection();

    app.UseCors("AllowAngularFrontend");

    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();

    app.Run();
}
catch (Exception ex)
{
    var errorFile = Path.Combine(AppContext.BaseDirectory, "startup-error.txt");
    File.WriteAllText(errorFile, $"[{DateTime.UtcNow:O}]\n{ex}");
    throw;
}