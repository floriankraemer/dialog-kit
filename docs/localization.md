# Localization

All player-visible text is a `LocalizedText(Key, Fallback)`. The key identifies the string in translation tables. The fallback is the authored text in the source language. If a key has no translation for the locale, the runtime shows the fallback.

## Key scheme

| Text | Key |
| --- | --- |
| Line, option, prompt or AI fallback of a dialog node | `dlg.{graph}.{node}` |
| An option inside a choice node | `dlg.{graph}.{node}.{option}` |
| Character name | `chr.{id}.name` |
| Faction name | `fac.{id}.name` |

Example keys for the village content:

```
dlg.merchant_intro.greet
dlg.merchant_intro.menu.ask_caravan
chr.merchant.name
fac.thieves_guild.name
```

Keys are derived from ids, so renaming a node or option changes its key and orphans its translations. Rename ids deliberately.

If an author gives no key, the tools fill in the key from the scheme when saving or exporting.

## Workflow

1. Author in the source language. The fallback holds this text.
2. Export a CSV in Godot's translation format: the first column is the key, then one column per locale. Use the editor's export command or the MCP tool `dialog_export_localization`.
3. Send the CSV to translators. They fill the locale columns and leave keys alone.
4. Import the CSV into the Godot project. Godot turns it into translation resources.

Cells that start with `=`, `+`, `-`, `@`, a tab or a carriage return get a leading apostrophe when written, so spreadsheets do not run them as formulas. The reader removes that apostrophe again; texts round-trip unchanged. A CSV header that lists a locale twice is rejected.
5. Set the locale in the game. `GodotLocalizer` reads from `TranslationServer`. Outside Godot, load the same data into `InMemoryLocalizer`.
6. Check for gaps with `dialog_missing_translations`, or with `DialogValidator` and `ValidationOptions.Locales`.

Re-export after content changes. New keys are added, existing translations are kept, and keys that no longer exist are listed so you can drop them.

## Placeholders

`ILocalizer.Translate` replaces `{name}` placeholders from the `args` dictionary. Write `Welcome back, {player}.` in the fallback and keep the same placeholder in every translation.

## Missing translation checks

`ValidationOptions.Locales` lists the locales to check. For each, the validator reports a warning with code and node or option id for every key the `ILocalizer` does not know (`HasKey`). MCP's `dialog_missing_translations` returns the same data as a list for one or more locales. Add this check to CI for release builds.

## AI locale

The session `locale` is also the language the AI should answer in. `PersonaPromptBuilder` tells the model to write in that locale. The authored `Fallback` is used when AI is off, so translate the fallback keys like any other text.

AI-generated lines have no key and no translation table entry. They are generated per call in the requested locale. Quality varies across locales and models, so check the languages you ship. Standing tier names in the prompt come from `StandingTier.Name` translated for the locale.

## Tips

- Keep sentences whole. Do not build text by joining several keys, since word order differs between languages.
- Keep fallbacks in one source language across the project.
- Avoid `Fallback` text in option ids and node ids. Ids are for machines.
