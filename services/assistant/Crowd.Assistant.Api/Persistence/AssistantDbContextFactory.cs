using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Crowd.Assistant.Api.Persistence
{
    /// <summary>Chi dung cho `dotnet ef migrations` — khong chay luc ung dung chay.</summary>
    public sealed class AssistantDbContextFactory : IDesignTimeDbContextFactory<AssistantDbContext>
    {
        public AssistantDbContext CreateDbContext(string[] args)
        {
            DbContextOptionsBuilder<AssistantDbContext> b = new DbContextOptionsBuilder<AssistantDbContext>();
            b.UseNpgsql("Host=localhost;Port=5413;Database=assistant_db;Username=assistant_user;Password=dev_assistant_pw");
            return new AssistantDbContext(b.Options);
        }
    }
}
