using System.Reflection;
using Microsoft.EntityFrameworkCore.Migrations;

namespace PharmacySystem.Infrastructure.Data.Sql;

public static class SqlScriptsLoader
{
    public static void AplicarStoredProcedures(MigrationBuilder migrationBuilder)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var sqlResources = assembly.GetManifestResourceNames()
            .Where(name => name.Contains(".Data.Sql.StoredProcedures.") && name.EndsWith(".sql"))
            .OrderBy(name => name);

        foreach (var resourceName in sqlResources)
        {
            using var stream = assembly.GetManifestResourceStream(resourceName)!;
            using var reader = new StreamReader(stream);
            var sql = reader.ReadToEnd();

            if (!string.IsNullOrWhiteSpace(sql))
            {
                migrationBuilder.Sql(sql);
            }
        }
    }
}