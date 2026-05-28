# PoE2 Mod Group System — Technical Specification

## Purpose

This spec defines the rules governing **mod groups** (also called **mod families**) in Path of Exile 2's item modifier system. Use this to validate whether a set of modifiers can legally coexist on a single item.

---

## Core Concepts

### Modifier (Mod)

A modifier is a single affix on an item. Every explicit modifier has the following relevant properties:

```
Modifier {
  id: string              // Internal unique identifier (e.g. "LocalIncreasedPhysicalDamagePercent5")
  name: string            // Display name / stat text (e.g. "+37 to Maximum Life")
  type: "prefix" | "suffix"
  mod_group: string       // The exclusion group this mod belongs to (e.g. "IncreasedLife")
  tags: string[]          // Descriptive labels (e.g. ["life", "defences"]) — NOT exclusion rules
  tier: number            // Tier level (1 = best, higher = weaker)
  required_ilvl: number   // Minimum item level required to roll this mod
  stat_min: number        // Minimum stat value
  stat_max: number        // Maximum stat value
  spawn_weight: object    // Tag-based spawn weight map (determines if/how likely mod appears on a base)
}
```

### Mod Group (Mod Family)

A **mod group** is a string identifier shared by one or more modifiers. It is the **sole mechanism for mutual exclusion** between mods on a single item.

```
mod_group: string  // e.g. "IncreasedLife", "AllSkillGemLevel", "FireSkillGemLevel"
```

---

## Rules

### Rule 1: One Mod Per Group (HARD CONSTRAINT)

> **Only one modifier from any given mod group may exist on an item at any time.**

All modifiers sharing the same `mod_group` value are mutually exclusive. If an item already has a mod from group `"IncreasedLife"`, no other mod with `mod_group: "IncreasedLife"` can be added.

This is the rule that creates the **tier system**: all tiers of a stat (e.g. T1 through T8 of "+X to Maximum Life") share the same mod group. You roll one tier — not multiple.

```
// ILLEGAL — same mod group
{ mod_group: "IncreasedLife", name: "+37 to Maximum Life",  tier: 5 }
{ mod_group: "IncreasedLife", name: "+89 to Maximum Life",  tier: 1 }

// LEGAL — different mod groups
{ mod_group: "IncreasedLife",      name: "+89 to Maximum Life" }
{ mod_group: "LifeAndManaHybrid",  name: "+34 to Maximum Life, +21 to Maximum Mana" }
```

### Rule 2: Prefix/Suffix Slot Limits (HARD CONSTRAINT)

| Item Rarity | Max Prefixes | Max Suffixes | Max Total Explicits |
|---|---|---|---|
| Normal | 0 | 0 | 0 |
| Magic | 1 | 1 | 2 |
| Rare | 3 | 3 | 6 |
| Jewel (Rare) | 2 | 2 | 4 |

A mod cannot be added if its `type` (prefix or suffix) has reached the slot cap.

### Rule 3: Item Level Gating (HARD CONSTRAINT)

A modifier can only appear on an item if:

```
item.ilvl >= modifier.required_ilvl
```

### Rule 4: Spawn Weight / Base Type Eligibility (SOFT CONSTRAINT — affects rolling, not hard legality)

Each mod has a `spawn_weight` map keyed by **base type tags** (e.g. `str_armour`, `bow`, `wand`, `ring`). If the spawn weight resolves to `0` for a given base, the mod **cannot appear** on that base at all.

```
// Example: a mod that can appear on bows but not wands
spawn_weight: {
  "bow": 1000,
  "wand": 0,
  "default": 0
}
```

### Rule 5: Tags Do NOT Enforce Exclusion

**This is critical.** Mod `tags` (e.g. `["gem", "caster", "speed", "fire"]`) are **descriptive metadata only**. They serve these purposes:

- **Crafting weight manipulation**: Essences, catalysts, fossils, and omens reference tags to increase, decrease, or zero-out spawn weights during crafting.
- **Targeted crafting**: PoE2 Omens (e.g. Omen of Homogenising Exaltation) can restrict the next added mod to one that shares at least one tag with an existing mod on the item.
- **UI filtering**: Used by tools like poe2db and craftofexile for browsing/filtering.

**Tags never prevent two mods from coexisting.** Multiple mods with the `"gem"` tag, the `"speed"` tag, or any other tag can all exist on the same item simultaneously, as long as they don't violate Rules 1-4.

```
// LEGAL — both have "gem" tag but different mod groups
{ mod_group: "AllSkillGemLevel",  tags: ["gem"],                name: "+1 to Level of All Skill Gems" }
{ mod_group: "FireSkillGemLevel", tags: ["gem", "fire", "elemental"], name: "+1 to Level of All Fire Skill Gems" }
```

---

## Validation Algorithm

To determine if a modifier `new_mod` can be added to an `item`:

```python
def can_add_modifier(item, new_mod):
    """
    Returns (bool, reason_string).
    item has: .rarity, .ilvl, .base_tags, .explicit_mods[]
    new_mod has: .type, .mod_group, .required_ilvl, .spawn_weight
    """

    # Rule 3: Item level check
    if item.ilvl < new_mod.required_ilvl:
        return False, f"Item level {item.ilvl} < required {new_mod.required_ilvl}"

    # Rule 2: Slot limit check
    existing_of_type = [m for m in item.explicit_mods if m.type == new_mod.type]
    max_slots = get_max_slots(item.rarity, new_mod.type)  # see Rule 2 table
    if len(existing_of_type) >= max_slots:
        return False, f"No open {new_mod.type} slots ({len(existing_of_type)}/{max_slots})"

    # Rule 1: Mod group exclusion check
    for existing_mod in item.explicit_mods:
        if existing_mod.mod_group == new_mod.mod_group:
            return False, f"Mod group '{new_mod.mod_group}' already present (from: {existing_mod.name})"

    # Rule 4: Spawn weight / base eligibility check
    resolved_weight = resolve_spawn_weight(new_mod.spawn_weight, item.base_tags)
    if resolved_weight == 0:
        return False, f"Spawn weight is 0 for this base type"

    return True, "Mod can be added"


def resolve_spawn_weight(spawn_weight_map, base_tags):
    """
    Resolve spawn weight by matching base tags against the mod's weight map.
    Tags are evaluated left-to-right (leftmost = highest priority).
    First match wins. If no match, use 'default' key (usually 0).
    """
    for tag in base_tags:  # base_tags are ordered by priority
        if tag in spawn_weight_map:
            return spawn_weight_map[tag]
    return spawn_weight_map.get("default", 0)
```

---

## Common Mod Group Patterns

These are examples to illustrate how mod groups are structured. Actual group names are defined in game data (check poe2db.tw for authoritative values).

### Tiered stat mods (all tiers in one group)

```
mod_group: "IncreasedLife"
  → T1: +80 to +89 Maximum Life
  → T2: +70 to +79 Maximum Life
  → ...
  → T8: +10 to +19 Maximum Life
```

All tiers are mutually exclusive. You get one.

### Hybrid mods (separate group from pure versions)

```
mod_group: "IncreasedPhysicalDamage"        → "179% increased Physical Damage"
mod_group: "PhysicalDamageAndAccuracyHybrid" → "79% increased Phys Damage, +150 Accuracy"
```

These are in **different groups**, so both can appear on the same weapon. This is how items achieve very high combined stats — pure mod + hybrid mod.

### Gem level mods (typically separate groups per scope)

```
mod_group: "AllSkillGemLevel"    → "+1 to Level of All Skill Gems"
mod_group: "FireSkillGemLevel"   → "+1 to Level of All Fire Skill Gems"
mod_group: "ColdSkillGemLevel"   → "+1 to Level of All Cold Skill Gems"
```

Each scope is a distinct group. An item can have `+1 All Skill Gems` AND `+1 Fire Skill Gems` simultaneously because they're in different groups. But it cannot have two different tiers of `+1 Fire Skill Gems`.

> **NOTE:** Always verify actual group names against current game data. Group names shown here are illustrative. The authoritative source is the datamined mod data from poe2db.tw or the game files.

---

## Interaction with Crafting Currencies

| Currency / Mechanic | How it interacts with mod groups |
|---|---|
| **Chaos Orb** | Removes one random mod, adds one random mod. New mod respects all rules (group exclusion, slot limits, ilvl, spawn weight). |
| **Exalted Orb** | Adds one mod. Must not conflict with existing mod groups. |
| **Orb of Annulment** | Removes one mod. Frees up that mod's group for future rolls. |
| **Essence** | Forces one specific mod (bypasses spawn weight for that mod, but the forced mod still occupies its group). Remaining mods roll normally respecting all rules. |


---

## Data Source Guidance

For implementation, mod group data should be sourced from:

1. **poe2db.tw** — Browse any item type's modifier list; each mod shows its group.
2. **craftofexile.com** (PoE2 mode) — Calculator shows group conflicts dynamically.
3. **Datamined game files** — The `Mods.dat` file contains the definitive `mod_group` field for every modifier.

When ingesting mod data, ensure each mod record includes its `mod_group` string. This is the only field needed to enforce the mutual exclusion rule.

---

## Summary of What Restricts What

| System | Does it restrict which mods can coexist? | Mechanism |
|---|---|---|
| **Mod Group** | **YES** — the primary exclusion system | One mod per group per item |
| **Prefix/Suffix slots** | **YES** — structural cap | Max 3 prefix + 3 suffix on rare |
| **Item Level** | **YES** — gating | Higher tier mods need higher ilvl |
| **Spawn Weight / Base Tags** | **YES** — eligibility | Weight of 0 = cannot appear on that base |
| **Mod Tags** (gem, speed, etc.) | **NO — never restricts coexistence** | Only used for crafting weight manipulation and targeted crafting |
