using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Data.Entities;

namespace Sift.Data.Repositories;

public class CraftingDataRepository : ICraftingDataRepository
{
    private readonly IDbContextFactory<SiftDbContext> _contextFactory;
    private bool _tableEnsured;

    public CraftingDataRepository(IDbContextFactory<SiftDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<IReadOnlyList<ModDefinition>> GetModsAsync(CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var entities = await db.CraftingMods.AsNoTracking().ToListAsync(ct);
        return entities.Select(ToModel).ToList();
    }

    public async Task SaveModsAsync(IReadOnlyList<ModDefinition> mods, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        await db.CraftingMods.ExecuteDeleteAsync(ct);

        db.ChangeTracker.AutoDetectChangesEnabled = false;
        try
        {
            var entities = mods.Select(mod => new CraftingModEntity
            {
                ModId = mod.ModId,
                Name = mod.Name,
                SlotType = mod.SlotType.ToString(),
                ModGroup = mod.Group,
                RequiredLevel = mod.RequiredLevel,
                Tier = mod.Tier,
                StatsJson = JsonSerializer.Serialize(mod.Stats),
                Text = mod.Text,
                Weight = mod.Weight,
                WeightIsEstimated = mod.WeightIsEstimated,
                IsEssenceOnly = mod.IsEssenceOnly,
                TagsJson = JsonSerializer.Serialize(mod.Tags),
                SpawnWeightsJson = JsonSerializer.Serialize(mod.SpawnWeights),
                AddsTagsJson = JsonSerializer.Serialize(mod.AddsTags),
            }).ToList();

            db.CraftingMods.AddRange(entities);
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            db.ChangeTracker.AutoDetectChangesEnabled = true;
        }
    }

    public async Task<IReadOnlyList<CraftingBaseItem>> GetBaseItemsAsync(CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var entities = await db.CraftingBaseItems.AsNoTracking().ToListAsync(ct);
        return entities.Select(e => new CraftingBaseItem
        {
            Id = e.BaseItemId,
            Name = e.Name,
            ItemClass = e.ItemClass,
            Tags = JsonSerializer.Deserialize<List<string>>(e.TagsJson) ?? [],
            DropLevel = e.DropLevel,
            Implicits = e.ImplicitsJson is not null
                ? JsonSerializer.Deserialize<List<string>>(e.ImplicitsJson) ?? []
                : [],
        }).ToList();
    }

    public async Task SaveBaseItemsAsync(IReadOnlyList<CraftingBaseItem> items, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        await db.CraftingBaseItems.ExecuteDeleteAsync(ct);

        db.ChangeTracker.AutoDetectChangesEnabled = false;
        try
        {
            var entities = items.Select(item => new CraftingBaseItemEntity
            {
                BaseItemId = item.Id,
                Name = item.Name,
                ItemClass = item.ItemClass,
                TagsJson = JsonSerializer.Serialize(item.Tags),
                DropLevel = item.DropLevel,
                ImplicitsJson = item.Implicits.Count > 0
                    ? JsonSerializer.Serialize(item.Implicits)
                    : null,
            }).ToList();

            db.CraftingBaseItems.AddRange(entities);
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            db.ChangeTracker.AutoDetectChangesEnabled = true;
        }
    }

    public async Task<DateTimeOffset?> GetLastSyncTimeAsync(CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var setting = await db.Settings.FirstOrDefaultAsync(s => s.Key == "CraftingDataLastSync", ct);
        if (setting is not null && DateTimeOffset.TryParse(setting.Value, out var dt))
            return dt;
        return null;
    }

    public async Task SetLastSyncTimeAsync(DateTimeOffset time, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var setting = await db.Settings.FirstOrDefaultAsync(s => s.Key == "CraftingDataLastSync", ct);
        if (setting is not null)
        {
            setting.Value = time.ToString("O");
        }
        else
        {
            db.Settings.Add(new SettingEntity
            {
                Key = "CraftingDataLastSync",
                Value = time.ToString("O"),
            });
        }
        await db.SaveChangesAsync(ct);
    }

    private static ModDefinition ToModel(CraftingModEntity e)
    {
        return new ModDefinition
        {
            ModId = e.ModId,
            Name = e.Name,
            SlotType = Enum.Parse<ModSlotType>(e.SlotType),
            Group = e.ModGroup,
            RequiredLevel = e.RequiredLevel,
            Tier = e.Tier,
            Stats = JsonSerializer.Deserialize<List<StatRange>>(e.StatsJson) ?? [],
            Text = e.Text,
            Weight = e.Weight,
            WeightIsEstimated = e.WeightIsEstimated,
            IsEssenceOnly = e.IsEssenceOnly,
            Tags = JsonSerializer.Deserialize<List<string>>(e.TagsJson) ?? [],
            SpawnWeights = JsonSerializer.Deserialize<List<SpawnWeight>>(e.SpawnWeightsJson) ?? [],
            AddsTags = JsonSerializer.Deserialize<List<string>>(e.AddsTagsJson) ?? [],
        };
    }

    private async Task EnsureTablesAsync(SiftDbContext db, CancellationToken ct)
    {
        if (_tableEnsured) return;

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "CraftingMods" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "ModId" TEXT NOT NULL,
                "Name" TEXT NOT NULL,
                "SlotType" TEXT NOT NULL,
                "ModGroup" TEXT NOT NULL,
                "RequiredLevel" INTEGER NOT NULL,
                "Tier" INTEGER NOT NULL,
                "StatsJson" TEXT NOT NULL,
                "Text" TEXT NULL,
                "Weight" INTEGER NOT NULL,
                "WeightIsEstimated" INTEGER NOT NULL DEFAULT 1,
                "IsEssenceOnly" INTEGER NOT NULL DEFAULT 0,
                "TagsJson" TEXT NOT NULL,
                "SpawnWeightsJson" TEXT NOT NULL,
                "AddsTagsJson" TEXT NOT NULL
            )
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_CraftingMods_ModId"
            ON "CraftingMods" ("ModId")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_CraftingMods_ModGroup"
            ON "CraftingMods" ("ModGroup")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "CraftingBaseItems" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "BaseItemId" TEXT NOT NULL,
                "Name" TEXT NOT NULL,
                "ItemClass" TEXT NOT NULL,
                "TagsJson" TEXT NOT NULL,
                "DropLevel" INTEGER NOT NULL,
                "ImplicitsJson" TEXT NULL
            )
            """, ct);

        try
        {
            await db.Database.ExecuteSqlRawAsync("""
                ALTER TABLE "CraftingBaseItems" ADD COLUMN "ImplicitsJson" TEXT NULL
                """, ct);
        }
        catch { }

        await db.Database.ExecuteSqlRawAsync("""
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_CraftingBaseItems_BaseItemId"
            ON "CraftingBaseItems" ("BaseItemId")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_CraftingBaseItems_Name_ItemClass"
            ON "CraftingBaseItems" ("Name", "ItemClass")
            """, ct);

        _tableEnsured = true;
    }
}
