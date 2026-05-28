using Microsoft.EntityFrameworkCore;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Data.Entities;

namespace Sift.Data.Repositories;

public class StashScanRepository : IStashScanRepository
{
    private readonly IDbContextFactory<SiftDbContext> _contextFactory;
    private bool _tableEnsured;

    public StashScanRepository(IDbContextFactory<SiftDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<string?> GetItemHashAsync(string league, string tabId, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var entity = await db.StashScans
            .FirstOrDefaultAsync(e => e.League == league && e.TabId == tabId, ct);
        return entity?.ItemHash;
    }

    public async Task SaveItemHashAsync(string league, string tabId, string itemHash, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var entity = await db.StashScans
            .FirstOrDefaultAsync(e => e.League == league && e.TabId == tabId, ct);

        if (entity is not null)
        {
            entity.ItemHash = itemHash;
            entity.LastScanned = DateTimeOffset.UtcNow;
        }
        else
        {
            db.StashScans.Add(new StashScanEntity
            {
                League = league,
                TabId = tabId,
                ItemHash = itemHash,
                LastScanned = DateTimeOffset.UtcNow
            });
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task SaveValuableItemsAsync(string league, IReadOnlyList<ValuableStashItem> items, CancellationToken ct = default)
    {
        if (items.Count == 0) return;

        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var tabIds = items.Select(i => i.TabId).Distinct().ToList();
        var existing = await db.StashItems
            .Where(e => e.League == league && tabIds.Contains(e.TabId))
            .ToListAsync(ct);
        db.StashItems.RemoveRange(existing);

        foreach (var item in items)
        {
            db.StashItems.Add(new StashItemEntity
            {
                League = league,
                TabId = item.TabId,
                TabName = item.TabName,
                ItemId = item.ItemId,
                Name = item.Name,
                TypeLine = item.TypeLine,
                Rarity = item.Rarity.ToString(),
                ItemLevel = item.ItemLevel,
                ChaosValue = item.ChaosValue,
                DivineValue = item.DivineValue,
                Source = item.Source,
                Confidence = item.Confidence,
                MinValue = item.MinValue,
                MaxValue = item.MaxValue,
                Icon = item.Icon,
                ValuedAt = item.ValuedAt
            });
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ValuableStashItem>> GetValuableItemsAsync(string league, double minChaosValue, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var entities = await db.StashItems
            .Where(e => e.League == league && e.ChaosValue >= minChaosValue)
            .OrderByDescending(e => e.ChaosValue)
            .ToListAsync(ct);

        return entities.Select(e => new ValuableStashItem
        {
            ItemId = e.ItemId,
            Name = e.Name,
            TypeLine = e.TypeLine,
            Rarity = Enum.TryParse<ItemRarity>(e.Rarity, out var r) ? r : ItemRarity.Normal,
            ItemLevel = e.ItemLevel,
            TabId = e.TabId,
            TabName = e.TabName,
            ChaosValue = e.ChaosValue,
            DivineValue = e.DivineValue,
            Source = e.Source,
            Confidence = e.Confidence,
            MinValue = e.MinValue,
            MaxValue = e.MaxValue,
            Icon = e.Icon,
            ValuedAt = e.ValuedAt
        }).ToList();
    }

    public async Task ClearLeagueDataAsync(string league, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var scans = await db.StashScans.Where(e => e.League == league).ToListAsync(ct);
        db.StashScans.RemoveRange(scans);

        var items = await db.StashItems.Where(e => e.League == league).ToListAsync(ct);
        db.StashItems.RemoveRange(items);

        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateItemValueAsync(string league, string itemId, double chaosValue, double? divineValue, string source, string confidence, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var entity = await db.StashItems
            .FirstOrDefaultAsync(e => e.League == league && e.ItemId == itemId, ct);

        if (entity is not null)
        {
            entity.ChaosValue = chaosValue;
            entity.DivineValue = divineValue;
            entity.Source = source;
            entity.Confidence = confidence;
            entity.ValuedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task EnsureTablesAsync(SiftDbContext db, CancellationToken ct)
    {
        if (_tableEnsured) return;

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "StashScans" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "League" TEXT NOT NULL,
                "TabId" TEXT NOT NULL,
                "ItemHash" TEXT NOT NULL,
                "LastScanned" TEXT NOT NULL
            )
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_StashScans_League_TabId"
            ON "StashScans" ("League", "TabId")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "StashItems" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "League" TEXT NOT NULL,
                "TabId" TEXT NOT NULL,
                "TabName" TEXT NOT NULL,
                "ItemId" TEXT NOT NULL,
                "Name" TEXT NOT NULL,
                "TypeLine" TEXT NOT NULL,
                "Rarity" TEXT NOT NULL,
                "ItemLevel" INTEGER NULL,
                "ChaosValue" REAL NOT NULL,
                "DivineValue" REAL NULL,
                "Source" TEXT NOT NULL,
                "Confidence" TEXT NOT NULL,
                "MinValue" REAL NULL,
                "MaxValue" REAL NULL,
                "Icon" TEXT NULL,
                "ValuedAt" TEXT NOT NULL
            )
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_StashItems_League_ChaosValue"
            ON "StashItems" ("League", "ChaosValue")
            """, ct);

        _tableEnsured = true;
    }
}
