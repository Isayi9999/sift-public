# Sift Reward Catalog Audit

Internal season-prep tool for checking the leveling reward catalog before release.

This is not app UI. Run it locally when a new patch/season lands, review the generated markdown, then update `LevelingRewardCatalog` and `reward-catalog-source.json` as needed.

## Commands

Release audit command:

```powershell
dotnet run --project .\tools\Sift.RewardCatalogAudit -- --fail-on-drift --strict-extras --output .\artifacts\reward-catalog-audit.md
```

Scan local patch notes while auditing:

```powershell
dotnet run --project .\tools\Sift.RewardCatalogAudit -- --fail-on-drift --strict-extras --patch-notes .\docs\patch-notes.txt --output .\artifacts\season-audit.md
```

Scan a patch-note URL:

```powershell
dotnet run --project .\tools\Sift.RewardCatalogAudit -- --fail-on-drift --strict-extras --patch-notes-url https://www.pathofexile.com/forum --output .\artifacts\season-audit.md
```

The snapshot is intended to be exhaustive. Use `--strict-extras` for release checks so any new catalog row must also be added to `reward-catalog-source.json`.

The audit also fails on duplicate catalog IDs, duplicate exact catalog rows, duplicate source rows, and source anchors that match more than one catalog row.
