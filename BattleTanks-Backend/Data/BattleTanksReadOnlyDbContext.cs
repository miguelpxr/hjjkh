using Microsoft.EntityFrameworkCore;
using BattleTanks_Backend.Models;

namespace BattleTanks_Backend.Data;

public class BattleTanksReadOnlyDbContext : DbContext
{
    public BattleTanksReadOnlyDbContext(DbContextOptions<BattleTanksReadOnlyDbContext> options)
        : base(options) { }

    public DbSet<Player> Players => Set<Player>();
    public DbSet<GameSession> GameSessions => Set<GameSession>();
    public DbSet<Score> Scores => Set<Score>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Player>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).IsRequired().HasMaxLength(50);
            e.Property(x => x.Email).IsRequired().HasMaxLength(120);
            e.HasIndex(x => x.Email).IsUnique();
            e.HasIndex(x => x.TotalScore).HasDatabaseName("IX_Players_TotalScore_Desc").IsDescending();
            e.HasIndex(x => x.Wins).HasDatabaseName("IX_Players_Wins");
        });

        modelBuilder.Entity<Score>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Player)
             .WithMany(p => p.Scores)
             .HasForeignKey(x => x.PlayerId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.PlayerId, x.Date }).HasDatabaseName("IX_Scores_PlayerId_Date");
            e.HasIndex(x => x.Points).HasDatabaseName("IX_Scores_Points_Desc").IsDescending();
        });

        modelBuilder.Entity<GameSession>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.State).HasDatabaseName("IX_GameSessions_State");
            e.HasIndex(x => x.SelectedMap).HasDatabaseName("IX_GameSessions_SelectedMap");
        });
    }
}
public class ShardingStrategy
{
    public static string GetConnectionStringForRegion(string region, IConfiguration config)
    {
        return region.ToUpperInvariant() switch
        {
            "NA" => config.GetConnectionString("BattleTanksDb_NA")
                    ?? config.GetConnectionString("BattleTanksDb")!,
            "EU" => config.GetConnectionString("BattleTanksDb_EU")
                    ?? config.GetConnectionString("BattleTanksDb")!,
            _ => config.GetConnectionString("BattleTanksDb")!
        };
    }
}