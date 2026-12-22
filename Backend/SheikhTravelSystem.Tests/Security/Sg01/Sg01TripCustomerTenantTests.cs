using System.Text.RegularExpressions;
using FluentAssertions;

namespace SheikhTravelSystem.Tests.Security.Sg01;

/// <summary>
/// A trip stores a CustomerId and every trip read joins Customers on that id alone
/// (<c>LEFT JOIN Customers c ON t.CustomerId = c.Id</c>). That join is only safe while a trip
/// can never point at another company's customer, so the write side must check the customer
/// against the caller's TenantId. Without it, a user could create or edit a trip with any
/// customer id and read that customer's name back from the trip list.
/// </summary>
public class Sg01TripCustomerTenantTests
{
    private static readonly string Backend = FindBackendRoot();

    [Fact]
    public void Trip_create_checks_the_customer_inside_the_callers_tenant()
    {
        var sql = Normalize(MethodBody("TripRepository.cs", "CreateAsync"));

        sql.Should().Contain("FROM Customers WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
            because: "a trip must not be created for another company's customer");
        sql.Should().Contain("new { Id = dto.CustomerId, TenantId = tenantId }");
        sql.Should().NotContain("FROM Customers WHERE Id = @Id AND IsDeleted = 0");
    }

    [Fact]
    public void Trip_update_checks_the_customer_inside_the_callers_tenant_before_writing()
    {
        var sql = Normalize(MethodBody("TripRepository.cs", "UpdateAsync"));

        var check = sql.IndexOf("WHERE c.Id = @CustomerId AND c.TenantId = @TenantId", StringComparison.Ordinal);
        var write = sql.IndexOf("UPDATE Trips SET", StringComparison.Ordinal);

        check.Should().BeGreaterThan(-1,
            because: "editing a trip must not re-point it at another company's customer");
        write.Should().BeGreaterThan(check, because: "the customer check has to run before the update");
        sql.Should().Contain("throw new NotFoundException(\"Customer\", dto.CustomerId)");
    }

    [Fact]
    public void No_repository_looks_a_customer_up_by_id_without_the_tenant()
    {
        var offenders = new List<string>();
        var root = Path.Combine(Backend, "SheikhTravelSystem.Infrastructure");

        foreach (var path in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            if (path.Contains("/obj/") || path.Contains("/bin/") || path.Contains("/Migrations/"))
                continue;
            if (Path.GetFileName(path) is "DatabaseSeeder.cs" or "DatabaseResetService.cs" or "DevDataService.cs")
                continue;

            var text = Normalize(File.ReadAllText(path));
            foreach (Match m in Regex.Matches(text, @"FROM Customers WHERE Id = @\w+[^""]*"))
            {
                if (!m.Value.Contains("TenantId = @TenantId", StringComparison.Ordinal))
                    offenders.Add($"{Path.GetFileName(path)}: {m.Value.Trim()}");
            }
        }

        offenders.Should().BeEmpty(
            because: "a customer id from the request must always be checked against the caller's company");
    }

    private static string MethodBody(string fileName, string methodName)
    {
        var path = Directory.EnumerateFiles(Backend, fileName, SearchOption.AllDirectories)
            .First(p => !p.Contains("/obj/") && !p.Contains("/bin/"));
        var text = File.ReadAllText(path);

        var declaration = Regex.Match(text, $@"\b(?:Task|Task<\w+>)\b[^\n;=]*\s{Regex.Escape(methodName)}\s*\(");
        declaration.Success.Should().BeTrue(because: $"{fileName} must still define {methodName}");

        var open = text.IndexOf('{', declaration.Index);
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0)
                return text[open..(i + 1)];
        }
        throw new InvalidOperationException($"Unbalanced braces in {fileName}::{methodName}");
    }

    private static string Normalize(string s) => Regex.Replace(s, @"\s+", " ");

    private static string FindBackendRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var backend = Path.Combine(dir.FullName, "Backend");
            if (Directory.Exists(Path.Combine(backend, "SheikhTravelSystem.Infrastructure")))
                return backend;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Could not locate Backend/ root.");
    }
}
