using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PharmacySystem.Domain.Entities;
using PharmacySystem.Domain.Enums;

namespace PharmacySystem.Infrastructure.Data;

public static class IdentityDataSeeder
{
    public static async Task SeedAdminUserAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();

        var email = configuration["SeedAdmin:Email"];
        var password = configuration["SeedAdmin:Password"];
        var numeroDoc = configuration["SeedAdmin:NumeroDoc"];
        var razonSocial = configuration["SeedAdmin:RazonSocial"];

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                $"No se encontraron las variables SeedAdmin:Email o SeedAdmin:Password. Directorio actual: {Directory.GetCurrentDirectory()}");
        }

        var existingUser = await userManager.FindByEmailAsync(email);
        if (existingUser != null)
            return;

        var adminUser = new Usuario
        {
            Id = Guid.Parse("33333333-3333-3333-3333-333333333333"),
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            Documento = TipoDocumento.RUC,
            NumeroDoc = numeroDoc ?? "00000000000",
            NombreCompletoRazonSocial = razonSocial ?? "Administración Central",
            SedeId = null,
            Activo = true
        };

        var result = await userManager.CreateAsync(adminUser, password);
        if (!result.Succeeded)
        {
            var errores = string.Join(" | ", result.Errors.Select(e => $"{e.Code}: {e.Description}"));
            throw new InvalidOperationException($"Falló la creación del usuario Gerente: {errores}");
        }

        var roleResult = await userManager.AddToRoleAsync(adminUser, "Gerente");
        if (!roleResult.Succeeded)
        {
            var errores = string.Join(" | ", roleResult.Errors.Select(e => $"{e.Code}: {e.Description}"));
            throw new InvalidOperationException($"Falló la asignación del rol Gerente: {errores}");
        }
    }
}