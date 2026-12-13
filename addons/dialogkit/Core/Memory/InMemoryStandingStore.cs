using System.Collections.Generic;

namespace DialogKit.Core;

/// <summary>Dictionary-backed <see cref="IStandingStore"/>. Unset values read as zero.</summary>
public sealed class InMemoryStandingStore : IStandingStore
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
}
