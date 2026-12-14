# Localization

All player-visible text is a `LocalizedText(Key, Fallback)`. The key identifies the string in translation tables. The fallback is the authored text in the source language. If a key has no translation for the locale, the runtime shows the fallback.

## Key scheme

`LocalizationKeys` builds the keys from ids.

| Text | Key | Builder |
| --- | --- | --- |
| Line text, or the fallback of an AI line | `dlg.{graph}.{node}` | `LocalizationKeys.Line` |
| Prompt of a choice node | `dlg.{graph}.{node}.prompt` | `LocalizationKeys.Prompt` |
| Text of a choice option | `dlg.{graph}.{node}.{option}` | `LocalizationKeys.Option` |
| Disabled reason of an option | `dlg.{graph}.{node}.{option}.disabled` | `LocalizationKeys.OptionDisabled` |
| Character name | `chr.{id}.name` | `LocalizationKeys.Character` |
| Faction name | `fac.{id}.name` | `LocalizationKeys.Faction` |

Example keys from the demo content:

```
dlg.mara_main.greet
dlg.mara_main.menu
dlg.mara_main.menu.browse
chr.mara_trader.name
fac.lantern_guild.name
```

Keys are derived from ids, so renaming a node or option changes its key and orphans its translations. Rename ids deliberately.

`LocalizationKeyAssigner.Assign` fills in keys for texts that have none. It changes only texts with an empty key and a non-empty fallback, keeps existing keys, and returns a new graph, character or faction. The MCP tool `dialog_export_localization` runs it before it exports, and the editor can fill a key from the scheme in the node form.

The toolkit has a few texts of its own, with keys under `dialogkit.`. See [Built-in translations](#built-in-translations).

## Workflow

1. Author in the source language. The fallback holds this text.
2. Export a CSV in Godot's translation format: the first column is `keys`, then one column per locale. Use `dialog_export_localization` (see [mcp.md](mcp.md)), or call the classes yourself: `LocalizationEntryCollector.Collect` gathers the keyed texts, `LocalizationExporter.Merge` merges them into a `LocalizationTable`, and `CsvLocalizationWriter.Write` produces the CSV text.
3. Send the CSV to translators. They fill the locale columns and leave keys alone.
4. Load the translations in the game (see below).
5. Pass the session `locale` when you create a session.
6. Check for gaps with `dialog_missing_translations`, or with `DialogValidator` and `ValidationOptions`.

Cells that start with `=`, `+`, `-`, `@`, a tab or a carriage return get a leading apostrophe when `CsvLocalizationWriter` writes them, so spreadsheets do not run them as formulas. `CsvLocalizationReader` removes that apostrophe again, so texts round-trip unchanged. A CSV header that lists a locale twice is rejected with a `DialogException`.

Re-export after content changes. `LocalizationExporter.Merge` adds new keys, overwrites the source-locale column with the current authored text, keeps all other translations, and keeps keys that no longer exist in the source. It lists them as `Obsolete` so you can drop them by hand. Nothing is deleted for you. If one key has different source texts in two places, the collector reports a conflict (`LocalizationCollection.Conflicts`) and the first text wins.

## Localizers

`ILocalizer.Translate(text, locale, args)` is what the runtime calls. Two implementations ship:

| Class | Layer | Source of translations |
| --- | --- | --- |
| `InMemoryLocalizer` | `Localization`, pure C# | A `LocalizationTable`, read with `CsvLocalizationReader.Read(csvText)` |
| `GodotLocalizer` | `Godot` | Godot's `TranslationServer` (or one of its translation domains) |
| `PassThroughLocalizer` | `Core` | None. Returns the authored fallback. The default of `DialogServicesFactory.CreateInMemory` |

`InMemoryLocalizer` looks up the locale given (`de_AT`), then its base locales (`de`), then uses the fallback. An empty translation counts as missing. It does not depend on the current locale of the process, so it behaves the same in the editor, in headless tests and in an exported game. The demo uses it:

```csharp
var table = CsvLocalizationReader.Read(FileAccess.GetFileAsString("res://demo/i18n/dialog.csv"));
var localizer = new InMemoryLocalizer(table);
var services = DialogServicesFactory.CreateInMemory(load.Database, localizer);
```

`GodotLocalizer` reads the translations that Godot imported from your CSV files (Project Settings > Localization > Translations). It also looks up by the locale you ask for, not the server's current locale. A missing or empty translation, or a translation equal to the key, falls back to the authored text. Use it when your game already manages translations through Godot, and pass `new GodotLocalizer()` to `DialogServicesFactory.CreateInMemory` or to your own `DialogServices`.

`DialogRunner.StartDialog` and `StartForCharacter` take an optional locale. When it is empty, the runner uses `TranslationServer.GetLocale()`.

## Voice per locale

Voice files are looked up per locale, the same way texts are. `ConventionVoiceResolver` (pure C#, `DialogKit.Core`) builds candidate paths from a pattern and returns the first one that exists. The default pattern is `res://voice/{locale}/{key}`, where `{key}` is the text key of the line, option or choice prompt. In Godot the project setting `dialogkit/voice_pattern` holds the pattern and `dialogkit/voice_fallback_locale` holds an optional last-resort locale (empty = none).

Tokens: `{locale}`, `{key}`, `{speaker}`, `{graph}`, `{node}` and `{option}`. A pattern without a file extension is tried with `.ogg`, `.wav` and `.mp3` in that order. A pattern that ends in an extension is used as written.

Locale order for every candidate: the session locale (`de_AT`), then its language part (`de`), then the fallback locale. The first existing file wins. Texts without a key have no convention path.

A node can override the convention with an explicit path: `voice` on a line or AI line, `prompt_voice` on a choice and `voice` on an option. The override may contain `{locale}` and other tokens and goes through the same locale order. Use it for a file that is shared by several texts, or when the file name does not follow the key. For an AI line the voice belongs to the authored fallback text only. Generated text has no voice.

The resolver does not check that a voice file matches the translation. Re-record or re-name files when the text changes.

## Built-in translations

The toolkit itself emits a few texts. `addons/dialogkit/i18n/dialogkit.csv` has them in English (`en`) and German (`de`):

| Key | English | Where it appears |
| --- | --- | --- |
| `dialogkit.tier.hostile` | Hostile | Standing tier names (`StandingTiers.Default`), shown by your UI and put into the AI prompt |
| `dialogkit.tier.unfriendly` | Unfriendly | |
| `dialogkit.tier.neutral` | Neutral | |
| `dialogkit.tier.friendly` | Friendly | |
| `dialogkit.tier.honored` | Honored | |
| `dialogkit.tier.exalted` | Exalted | |
| `dialogkit.speaker.player` | You | `speakerName` of `DialogRunner.LineShown` for the speaker id `player` |
| `dialogkit.speaker.narrator` | Narrator | `speakerName` for the speaker id `narrator` |

Without this file the runtime still works: the tier names fall back to their English text and the player speaker name to "You". The narrator name has an empty fallback, so it is an empty string until a translation exists. If you add this file, the narrator name becomes "Narrator" or "Erzähler"; edit the cell to change that.

To use the texts, do one of these:

- In Godot, add `dialogkit.csv` under Project Settings > Localization > Translations, next to your own CSV files. Godot imports it like any other translation CSV.
- With `InMemoryLocalizer`, there is one table per localizer, so copy the rows of `dialogkit.csv` into your own translation CSV (same `keys,en,de` header, one row per key). Later exports with `dialog_export_localization` keep them and list them under `obsolete`, because no dialog uses those keys. That is expected.

For another language, add a column with the locale code and translate the cells. If you replace the tiers with your own `StandingTier` list, give them keys of your own and add them to your CSV.

`tests/DialogKit.Tests/Localization/BuiltinTranslationsTests.cs` checks that every tier of `StandingTiers.Default` has English and German text in this file.

## Placeholders

`ILocalizer.Translate` replaces `{name}` placeholders from its `args` dictionary. Write `Welcome back, {player}.` in the fallback and keep the same placeholder in every translation. A placeholder with no matching argument stays as written.

The session fills placeholders in every text it renders: line text, choice prompt, option texts, disabled reasons and the fallback of an AI line. Snapshot restore renders again with the current values.

Built-in names (`DefaultTextArguments`):

| Name | Value |
|---|---|
| `{character}` | Localized name of the character spoken to; empty without a character |
| `{player}` | The player id |
| `{variable}` | Each dialog-scoped variable declared in the graph's local variables, current value |

Add game values with an `ITextArgumentsProvider` in `DialogServices.TextArguments`. Providers run after the built-ins in list order, so they can add names or override the built-in ones:

```csharp
public sealed class GameTextArguments : ITextArgumentsProvider
{
    public void Contribute(DialogContext context, IDictionary<string, object?> args)
    {
        args["gold"] = _wallet.Gold;
        args["player"] = _profile.DisplayName;
    }
}

var services = DialogServicesFactory.CreateInMemory(content) with { TextArguments = new[] { new GameTextArguments() } };
```

Unknown placeholders stay as written. Numbers are formatted with the invariant culture.

## Missing translation checks

`ValidationOptions` has `Locales` (the locales to check) and `Localizer`. `DialogValidator` reports a `missing_translation` warning, with graph, node and option ids, for every keyed text that `Localizer.HasKey(key, locale)` does not know. It reports nothing when `Localizer` is null. A text with a fallback and no key gets the info issue `missing_key`.

```csharp
var issues = new DialogValidator().ValidateAll(db, registry,
    new ValidationOptions { Locales = new[] { "en", "de" }, Localizer = localizer });
```

`dialog_missing_translations` returns the same kind of data for one or more locales, read from the CSV in the content root. `MissingTranslations.Find(entries, localizer, locales)` is the class behind such checks. Add one of them to CI for release builds.

## AI locale

The session `locale` is also the language the AI should answer in. `PersonaPromptBuilder` writes `Reply in German (locale "de")` for known language codes and names the raw locale code for others. The authored `Fallback` is used when AI is off, so translate the fallback keys like any other text.

AI-generated lines have no key and no translation table entry. They are generated per call in the requested locale. Quality varies across locales and models, so check the languages you ship. The character name, faction name and standing tier name in the prompt are translated through the session's `ILocalizer`, so the built-in tier texts above also reach the AI.

## Tips

- Keep sentences whole. Do not build text by joining several keys, since word order differs between languages.
- Keep fallbacks in one source language across the project.
- Avoid `Fallback` text in option ids and node ids. Ids are for machines.
