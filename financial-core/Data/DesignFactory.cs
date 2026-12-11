using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LifeVerse.FinancialCore.Data;

/// <summary>For "dotnet ef migrations": the model only, no real connection is opened.</summary>
public sealed class DesignFactory : IDesignTimeDbContextFactory<FinancialDb>
{
    public FinancialDb CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<FinancialDb>().UseNpgsql("Host=localhost;Database=design").Options);
}
