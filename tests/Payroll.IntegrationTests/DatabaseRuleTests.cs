using Microsoft.Data.SqlClient;
using Xunit;

namespace Payroll.IntegrationTests;

/// <summary>Uses its own database, because it checks the dummy data exactly as loaded.</summary>
public class DatabaseRuleTests(LocalDbFixture database) : IClassFixture<LocalDbFixture>
{
    [Fact] // IT-01: runs the twenty checks in 04_verify.sql
    public void DatabaseRules_AllPass()
    {
        using var connection = database.Open();
        var results = new List<(string Id, string Result, string Detail)>();
        foreach (var batch in database.Batches("04_verify.sql"))
        {
            using var command = new SqlCommand(batch, connection);
            using var reader = command.ExecuteReader();
            while (reader.Read()) results.Add((reader.GetString(0), reader.GetString(2), reader.GetString(3)));
        }
        Assert.Equal(20, results.Count);
        Assert.All(results, r => Assert.True(r.Result == "PASS", $"{r.Id}: {r.Detail}"));
    }
}
