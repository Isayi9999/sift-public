using Microsoft.EntityFrameworkCore;
using Sift.Data.Entities;

namespace Sift.Data;

public class SiftDbContext : DbContext
{
    public SiftDbContext(DbContextOptions<SiftDbContext> options) : base(options)
    {
    }

    public DbSet<SettingEntity> Settings => Set<SettingEntity>();
    public DbSet<PriceCacheEntity> PriceCache => Set<PriceCacheEntity>();
    public DbSet<StashScanEntity> StashScans => Set<StashScanEntity>();
    public DbSet<StashItemEntity> StashItems => Set<StashItemEntity>();
    public DbSet<ChatCommandEntity> ChatCommands => Set<ChatCommandEntity>();
    public DbSet<CraftingModEntity> CraftingMods => Set<CraftingModEntity>();
    public DbSet<CraftingBaseItemEntity> CraftingBaseItems => Set<CraftingBaseItemEntity>();
    public DbSet<XpSessionEntity> XpSessions => Set<XpSessionEntity>();
    public DbSet<XpSnapshotEntity> XpSnapshots => Set<XpSnapshotEntity>();
    public DbSet<LevelUpEntity> LevelUps => Set<LevelUpEntity>();
    public DbSet<ZoneVisitEntity> ZoneVisits => Set<ZoneVisitEntity>();
    public DbSet<ZoneMapModEntity> ZoneMapMods => Set<ZoneMapModEntity>();
    public DbSet<ZoneCurrencyDeltaEntity> ZoneCurrencyDeltas => Set<ZoneCurrencyDeltaEntity>();
    public DbSet<UnknownInventoryItemEntity> UnknownInventoryItems => Set<UnknownInventoryItemEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SettingEntity>(entity =>
        {
            entity.ToTable("Settings");
            entity.HasKey(e => e.Key);
        });

        modelBuilder.Entity<PriceCacheEntity>(entity =>
        {
            entity.ToTable("PriceCache");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.League, e.Category, e.ItemName }).IsUnique();
        });

        modelBuilder.Entity<StashScanEntity>(entity =>
        {
            entity.ToTable("StashScans");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.League, e.TabId }).IsUnique();
        });

        modelBuilder.Entity<StashItemEntity>(entity =>
        {
            entity.ToTable("StashItems");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.League, e.ChaosValue });
        });

        modelBuilder.Entity<ChatCommandEntity>(entity =>
        {
            entity.ToTable("ChatCommands");
            entity.HasKey(e => e.Id);
        });

        modelBuilder.Entity<CraftingModEntity>(entity =>
        {
            entity.ToTable("CraftingMods");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.ModId).IsUnique();
            entity.HasIndex(e => e.ModGroup);
        });

        modelBuilder.Entity<CraftingBaseItemEntity>(entity =>
        {
            entity.ToTable("CraftingBaseItems");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.BaseItemId).IsUnique();
            entity.HasIndex(e => new { e.Name, e.ItemClass });
        });

        modelBuilder.Entity<XpSessionEntity>(entity =>
        {
            entity.ToTable("XpSessions");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.CharacterName);
            entity.HasIndex(e => new { e.CharacterName, e.Id });
            entity.Property(e => e.Label).HasMaxLength(120);
        });

        modelBuilder.Entity<XpSnapshotEntity>(entity =>
        {
            entity.ToTable("XpSnapshots");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.SessionId);
            entity.HasIndex(e => new { e.SessionId, e.Id });
        });

        modelBuilder.Entity<LevelUpEntity>(entity =>
        {
            entity.ToTable("LevelUps");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.SessionId);
        });

        modelBuilder.Entity<ZoneVisitEntity>(entity =>
        {
            entity.ToTable("ZoneVisits");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.SessionId);
            entity.HasIndex(e => e.ZoneName);
            entity.HasIndex(e => new { e.SessionId, e.Id });
            entity.HasIndex(e => new { e.SessionId, e.ExitedAt });
            entity.HasIndex(e => e.InstanceId);
        });

        modelBuilder.Entity<ZoneMapModEntity>(entity =>
        {
            entity.ToTable("ZoneMapMods");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.ZoneVisitId);
            entity.HasIndex(e => e.ModName);
        });

        modelBuilder.Entity<ZoneCurrencyDeltaEntity>(entity =>
        {
            entity.ToTable("ZoneCurrencyDeltas");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.ZoneVisitId);
            entity.HasIndex(e => e.ItemId);
        });

        modelBuilder.Entity<UnknownInventoryItemEntity>(entity =>
        {
            entity.ToTable("UnknownInventoryItems");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.CharacterName);
            entity.HasIndex(e => e.ItemId);
            entity.HasIndex(e => new { e.CharacterName, e.League, e.ZoneName, e.ItemId }).IsUnique();
        });
    }
}
