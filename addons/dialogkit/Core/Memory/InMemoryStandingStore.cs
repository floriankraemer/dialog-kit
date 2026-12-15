using System;
using System.Collections.Generic;
using System.Linq;

namespace DialogKit.Core;

/// <summary>Dictionary-backed <see cref="IStandingStore"/>. Unset values read as zero.</summary>
public sealed class InMemoryStandingStore : IStandingStore, IExportableState<StandingSaveData>
{
    private readonly Dictionary<(string Player, string Character), double> _characters = new();
    private readonly Dictionary<(string Player, string Faction), double> _factions = new();

    /// <inheritdoc />
    public double GetCharacter(string playerId, string characterId) =>
        _characters.GetValueOrDefault((playerId, characterId));

    /// <inheritdoc />
    public void SetCharacter(string playerId, string characterId, double value) =>
        _characters[(playerId, characterId)] = value;

    /// <inheritdoc />
    public double GetFaction(string playerId, string factionId) =>
        _factions.GetValueOrDefault((playerId, factionId));

    /// <inheritdoc />
    public void SetFaction(string playerId, string factionId, double value) =>
        _factions[(playerId, factionId)] = value;

    /// <inheritdoc />
    public StandingSaveData ExportState() => new(
        _characters.OrderBy(k => k.Key.Player, StringComparer.Ordinal).ThenBy(k => k.Key.Character, StringComparer.Ordinal)
            .Select(k => new StandingValue(k.Key.Player, k.Key.Character, k.Value)).ToList(),
        _factions.OrderBy(k => k.Key.Player, StringComparer.Ordinal).ThenBy(k => k.Key.Faction, StringComparer.Ordinal)
            .Select(k => new StandingValue(k.Key.Player, k.Key.Faction, k.Value)).ToList());

    /// <inheritdoc />
    public void ImportState(StandingSaveData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        _characters.Clear();
        _factions.Clear();
        foreach (var v in data.Characters) _characters[(v.PlayerId, v.Id)] = v.Value;
        foreach (var v in data.Factions) _factions[(v.PlayerId, v.Id)] = v.Value;
    }
}
