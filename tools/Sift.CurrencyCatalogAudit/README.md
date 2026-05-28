# Sift.CurrencyCatalogAudit

Internal season-start scanner for stackable loot IDs and socketable IDs.

It fetches the current PoE2DB `Stackable Currency` and `Augment` pages, parses
currency, rune, soul core, idol, and other socketable item IDs from base item metadata links, and compares them
against `CurrencyItemCatalog`.

```powershell
dotnet run --project .\tools\Sift.CurrencyCatalogAudit -- --output .\artifacts\currency-catalog-audit.md --fail-on-drift
```

Use `--input-html <path>` to audit a saved page snapshot without network access.
