# AI support

AI is optional. A game without any AI configuration plays the authored text. AI adds two things: generated lines inside authored dialogs, and live role-play where the player types free text.

The rule behind both: the AI writes words, the content decides outcomes. The AI cannot invent quests, effects or events. It can only select outcomes the authors already wrote.

## Persona

Each `CharacterDef` has a `Persona`. All fields are free text and optional.

| Field | Use |
| --- | --- |
| `Description` | Who the character is: role, age, look, place in the village |
| `Personality` | Temperament and attitude |
| `SpeechStyle` | Vocabulary, rhythm, dialect, verbal habits |
| `Knowledge` | What the character knows and may talk about |
| `Secrets` | What the character hides. The prompt tells the AI not to reveal these unless the content allows it |
| `Goals` | What the character wants from the player |
| `Boundaries` | What the character never says or does. Use this for lore and content limits |
| `ExampleLines` | Sample lines that show the voice |

Example for the guard captain:

```json
{
  "description": "Captain of the village guard, 50, scarred, tired.",
  "personality": "Blunt, fair, distrusts the thieves' guild.",
  "speechStyle": "Short sentences. Military slang. Never uses contractions.",
  "knowledge": "Patrol routes, the missing caravan, rumors about the guild.",
  "secrets": "Takes a small weekly payment from the merchant.",
  "goals": "Wants the player to find the caravan.",
  "boundaries": "Never leaves the village in dialog. No modern words.",
  "exampleLines": ["State your business.", "The road is closed. Ask me why."]
}
```

## How the prompt is built

`PersonaPromptBuilder` creates the system prompt for an `AiRequest`. It joins these parts, skipping empty ones:

1. A fixed instruction block: stay in character, answer in the requested locale, keep to the length limit, never break the fourth wall.
2. The persona fields above.
3. Context: the character's effective standing and tier toward the player, the faction name if any, and the player's name.
4. The recent transcript (`DialogContext.Transcript`) so the AI continues the scene.
5. The task: the node's `Instruction` for AI lines, or the player's free text for role-play.

You can call the builder yourself with MCP `dialog_build_persona_prompt` to inspect the result without paying for a model call.

Names in the prompt come from the authored `LocalizedText` fallback or its translation for the session locale.

## AI line nodes

An `AiLineNode` has:

- `Speaker`: speaker id (null means the graph's character).
- `Instruction`: what the line should do, for example "Greet the player and mention the missing caravan."
- `Fallback`: authored `LocalizedText` used when the AI is off or fails. It is required in practice, since validation warns when it is empty.
- `MaxTokens`: output limit (default 200).
- `Next`: node after the line.

At runtime the session calls `ILineSynthesizer.SynthesizeAsync`. `AiLineSynthesizer` builds the prompt and calls the provider. If there is no synthesizer, if the call throws, or if `DialogServices.AiTimeout` (default 15 seconds) passes, the session uses `Fallback`. The resulting `LineStep.IsAiGenerated` tells your UI which path was taken. The generated text goes into the transcript and into the snapshot, so saves and replays show the same line.

Write the fallback so the dialog makes sense alone. Treat the AI line as a variation, not as a plot carrier.

## Live role-play

For free-text conversation, call `ICharacterRoleplayer.ReplyAsync(new RoleplayRequest(context, playerText, availableOptions))`. `CharacterRoleplayer` is the default implementation.

`AvailableOptions` are the enabled `PresentedOption`s of the current choice. The prompt lists them by id and text and asks the model to answer in character and to pick the id of the option that best matches what the player meant, or none. The result is a `RoleplayReply(Text, MatchedOptionId)`.

Your game then does this:

1. Show `Text` as the character's answer.
2. If `MatchedOptionId` is not null, call `session.ChooseAsync(MatchedOptionId)`. The normal path runs: conditions, effects, events, quest changes.
3. If it is null, stay on the choice and let the player keep talking.

The matched id is checked against the options the session actually offers. An id the model made up, or an option that is disabled, is treated as no match. So the AI cannot grant a reward or start a quest that the author did not attach to an option the player could pick.

## Providers

| Provider | Class | Configuration |
| --- | --- | --- |
| Anthropic API | `AnthropicProvider` | `ANTHROPIC_API_KEY` |
| Ollama (local) | `OllamaProvider` | Local Ollama server, default address and a model name set through `AiRequest.Model` or the factory |
| Offline mock | `MockAiProvider` | None. Returns scripted or deterministic text |

`AiProviderFactory` picks the provider from the environment variable `DIALOGKIT_AI_PROVIDER`. Use `anthropic`, `ollama` or `mock`. If the variable is not set, the factory returns no provider and AI lines use their fallbacks.

`AiRequest.Model` overrides the provider's default model for one call. `MaxTokens` and `Temperature` are set per request.

## Safety and cost

- API keys come only from environment variables. DialogKit does not write them to content, logs or MCP results.
- Put content limits into `Persona.Boundaries`. The model can still stray, so do not rely on prompts for anything that must never happen. Keep consequences in authored options.
- AI text reaches players unreviewed. Decide whether that is acceptable for your game and rating.
- Every AI line and role-play turn costs a call. Limit `MaxTokens`, keep personas short, and use AI lines on a few key nodes. Cache nothing by default: the same node can yield different text each time.
- Local models (Ollama) cost no API fees but are slower on weak hardware. Set `AiTimeout` to match.
- Player free text goes to the provider. Tell players if you send it to a cloud service.
- The `dialog_ai_generate_line` MCP tool spends tokens in the authoring session. Without `apply` it only returns the text.

## Offline and tests

`MockAiProvider` needs no network. Use it in unit tests, in CI and while developing the UI. Set `DIALOGKIT_AI_PROVIDER=mock` to run the whole game with it. Because the mock is deterministic, tests can assert on the generated line and on `IsAiGenerated`.

To test the fallback path, leave `ILineSynthesizer` unset or give a mock that throws.
