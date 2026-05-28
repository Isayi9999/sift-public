using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Data.Entities;

namespace Sift.Data.Repositories;

public class PricingCacheRepository : IPricingCacheRepository
{
    private readonly IDbContextFactory<SiftDbContext> _contextFactory;
    private bool _tableEnsured;

    public PricingCacheRepository(IDbContextFactory<SiftDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<IReadOnlyList<CachedPriceEntry>> GetEntriesAsync(
        string league, PricingCategory category, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTableAsync(db, ct);

        var cat = category.ToString();
        var entities = await db.PriceCache
            .Where(e => e.League == league && e.Category == cat)
            .ToListAsync(ct);

        return entities.Select(e => new CachedPriceEntry
        {
            Name = e.ItemName,
            ChaosValue = e.ChaosValue,
            DivineValue = e.DivineValue,
            ListingCount = e.ListingCount,
            DetailsId = e.DetailsId,
            Icon = e.Icon,
            SparklineData = e.SparklineJson is not null
                ? JsonSerializer.Deserialize<double[]>(e.SparklineJson)
                : null,
            TotalChange = e.TotalChange,
            NinjaId = e.NinjaId,
            NinjaCategory = e.NinjaCategory,
            PrimaryCurrency = e.PrimaryCurrency,
            SecondaryCurrency = e.SecondaryCurrency,
            ExaltedPerDivine = e.ExaltedPerDivine,
            ChaosPerDivine = e.ChaosPerDivine,
            PrimaryValue = e.PrimaryValue,
            VolumePrimaryValue = e.VolumePrimaryValue,
            MaxVolumeCurrency = e.MaxVolumeCurrency,
            MaxVolumeRate = e.MaxVolumeRate
        }).ToList();
    }

    public async Task SaveEntriesAsync(
        string league, PricingCategory category, IReadOnlyList<CachedPriceEntry> entries, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTableAsync(db, ct);

        var cat = category.ToString();
        var now = DateTimeOffset.UtcNow;

        var existing = await db.PriceCache
            .Where(e => e.League == league && e.Category == cat)
            .ToListAsync(ct);
        db.PriceCache.RemoveRange(existing);

        foreach (var entry in entries)
        {
            db.PriceCache.Add(new PriceCacheEntity
            {
                League = league,
                Category = cat,
                ItemName = entry.Name,
                ChaosValue = entry.ChaosValue,
                DivineValue = entry.DivineValue,
                ListingCount = entry.ListingCount,
                DetailsId = entry.DetailsId,
                Icon = entry.Icon,
                SparklineJson = entry.SparklineData is not null
                    ? JsonSerializer.Serialize(entry.SparklineData)
                    : null,
                TotalChange = entry.TotalChange,
                NinjaId = entry.NinjaId,
                NinjaCategory = entry.NinjaCategory,
                PrimaryCurrency = entry.PrimaryCurrency,
                SecondaryCurrency = entry.SecondaryCurrency,
                ExaltedPerDivine = entry.ExaltedPerDivine,
                ChaosPerDivine = entry.ChaosPerDivine,
                PrimaryValue = entry.PrimaryValue,
                VolumePrimaryValue = entry.VolumePrimaryValue,
                MaxVolumeCurrency = entry.MaxVolumeCurrency,
                MaxVolumeRate = entry.MaxVolumeRate,
                FetchedAt = now
            });
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<DateTimeOffset?> GetLastFetchTimeAsync(
        string league, PricingCategory category, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTableAsync(db, ct);

        var cat = category.ToString();
        var entries = await db.PriceCache
            .Where(e => e.League == league && e.Category == cat)
            .Select(e => e.FetchedAt)
            .ToListAsync(ct);

        return entries.Count > 0 ? entries.Max() : null;
    }

    private async Task EnsureTableAsync(SiftDbContext db, CancellationToken ct)
    {
        if (_tableEnsured) return;

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "PriceCache" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "League" TEXT NOT NULL,
                "Category" TEXT NOT NULL,
                "ItemName" TEXT NOT NULL,
                "ChaosValue" REAL NOT NULL,
                "DivineValue" REAL NULL,
                "ListingCount" INTEGER NULL,
                "DetailsId" TEXT NULL,
                "Icon" TEXT NULL,
                "FetchedAt" TEXT NOT NULL
            )
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_PriceCache_League_Category_ItemName"
            ON "PriceCache" ("League", "Category", "ItemName")
            """, ct);

        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "PriceCache" ADD COLUMN "SparklineJson" TEXT NULL""", ct); } catch { }
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "PriceCache" ADD COLUMN "TotalChange" REAL NULL""", ct); } catch { }
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "PriceCache" ADD COLUMN "NinjaId" TEXT NULL""", ct); } catch { }
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "PriceCache" ADD COLUMN "NinjaCategory" TEXT NULL""", ct); } catch { }
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "PriceCache" ADD COLUMN "PrimaryCurrency" TEXT NULL""", ct); } catch { }
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "PriceCache" ADD COLUMN "SecondaryCurrency" TEXT NULL""", ct); } catch { }
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "PriceCache" ADD COLUMN "ExaltedPerDivine" REAL NULL""", ct); } catch { }
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "PriceCache" ADD COLUMN "ChaosPerDivine" REAL NULL""", ct); } catch { }
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "PriceCache" ADD COLUMN "PrimaryValue" REAL NULL""", ct); } catch { }
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "PriceCache" ADD COLUMN "VolumePrimaryValue" REAL NULL""", ct); } catch { }
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "PriceCache" ADD COLUMN "MaxVolumeCurrency" TEXT NULL""", ct); } catch { }
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "PriceCache" ADD COLUMN "MaxVolumeRate" REAL NULL""", ct); } catch { }

        _tableEnsured = true;
    }
}
